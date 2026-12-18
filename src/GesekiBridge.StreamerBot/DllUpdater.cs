using System;
using System.IO;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using Newtonsoft.Json.Linq;

namespace GesekiBridge.StreamerBot
{
    internal static class DllUpdater
    {
        private const string ReleasesApiUrl = "https://api.github.com/repos/sekisungkarak/geseki-bridge-streamerbot/releases/latest";
        private const string DllAssetName = "gesekibridge.dll";
        private const string ShaAssetName = "gesekibridge.dll.sha256";
        private const int MaxDllBytes = 5 * 1024 * 1024;
        private const int MaxApiBytes = 256 * 1024;
        private const int MaxRedirects = 4;

        public sealed class UpdateOutcome
        {
            public bool Ok;
            public bool Updated;
            public string CurrentVersion = ExtensionEntry.Version;
            public string LatestVersion = ExtensionEntry.Version;
            public string Message = "";
        }

        public static string GetDllPath()
        {
            return Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "dlls", DllAssetName);
        }

        public static UpdateOutcome CheckAndUpdate(CphBridge cph, bool forceDownload)
        {
            var outcome = new UpdateOutcome();
            try
            {
                ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;

                byte[] apiBytes = DownloadBytesStrict(ReleasesApiUrl, MaxApiBytes, allowRedirect: false);
                if (apiBytes == null || apiBytes.Length == 0)
                {
                    outcome.Message = "Could not reach GitHub Releases API.";
                    cph.LogWarn("[Geseki Bridge] Update check failed: " + outcome.Message);
                    return outcome;
                }

                JObject release = JObject.Parse(Encoding.UTF8.GetString(apiBytes));
                string rawTag = release["tag_name"]?.ToString() ?? "";
                int[] latestVer;
                if (!TryParseStrictSemver(rawTag, out latestVer))
                {
                    outcome.Message = "Latest release tag is not valid semver.";
                    cph.LogWarn("[Geseki Bridge] Update check skipped: " + outcome.Message);
                    return outcome;
                }

                outcome.LatestVersion = latestVer[0] + "." + latestVer[1] + "." + latestVer[2];
                int[] curVer;
                if (!TryParseStrictSemver(ExtensionEntry.Version, out curVer))
                    curVer = new[] { 0, 0, 0 };

                cph.SetGlobalVar("gesekiDllVersion", ExtensionEntry.Version, false);
                cph.SetGlobalVar("gesekiDllLatestVersion", outcome.LatestVersion, false);

                bool isNewer = CompareSemver(latestVer, curVer) > 0;
                if (!isNewer && !forceDownload)
                {
                    outcome.Ok = true;
                    outcome.Updated = false;
                    outcome.Message = "gesekibridge.dll is already up to date (v" + ExtensionEntry.Version + ").";
                    cph.SetGlobalVar("gesekiDllUpdateStatus", "up-to-date", false);
                    cph.LogInfo("[Geseki Bridge] " + outcome.Message);
                    return outcome;
                }

                JArray assets = release["assets"] as JArray;
                string dllUrl = null;
                string shaUrl = null;
                if (assets != null)
                {
                    foreach (JToken tok in assets)
                    {
                        JObject a = tok as JObject;
                        if (a == null) continue;
                        string name = a["name"]?.ToString() ?? "";
                        string dl = a["browser_download_url"]?.ToString() ?? "";
                        if (name.Equals(DllAssetName, StringComparison.OrdinalIgnoreCase))
                            dllUrl = dl;
                        else if (name.Equals(ShaAssetName, StringComparison.OrdinalIgnoreCase))
                            shaUrl = dl;
                    }
                }

                if (!IsAllowedDownloadUrl(dllUrl) || !IsAllowedDownloadUrl(shaUrl))
                {
                    outcome.Message = "Release is missing gesekibridge.dll or gesekibridge.dll.sha256 from allowed GitHub host.";
                    cph.SetGlobalVar("gesekiDllUpdateStatus", "error", false);
                    cph.LogWarn("[Geseki Bridge] Update aborted: " + outcome.Message);
                    return outcome;
                }

                byte[] shaBytes = DownloadBytesStrict(shaUrl, 4096, allowRedirect: true);
                string expectedHash = ExtractSha256Hex(Encoding.UTF8.GetString(shaBytes));
                if (string.IsNullOrEmpty(expectedHash))
                {
                    outcome.Message = "Invalid SHA-256 checksum file format.";
                    cph.SetGlobalVar("gesekiDllUpdateStatus", "error", false);
                    cph.LogWarn("[Geseki Bridge] Update aborted: " + outcome.Message);
                    return outcome;
                }

                byte[] dllBytes = DownloadBytesStrict(dllUrl, MaxDllBytes, allowRedirect: true);
                if (dllBytes == null || dllBytes.Length < 4096)
                {
                    outcome.Message = "Downloaded DLL is empty or too small.";
                    cph.SetGlobalVar("gesekiDllUpdateStatus", "error", false);
                    cph.LogWarn("[Geseki Bridge] Update aborted: " + outcome.Message);
                    return outcome;
                }

                string actualHash = ComputeSha256Hex(dllBytes);
                if (!actualHash.Equals(expectedHash, StringComparison.OrdinalIgnoreCase))
                {
                    outcome.Message = "SHA-256 verification failed! Expected " + expectedHash + ", got " + actualHash + ".";
                    cph.SetGlobalVar("gesekiDllUpdateStatus", "checksum-mismatch", false);
                    cph.LogError("[Geseki Bridge] " + outcome.Message);
                    return outcome;
                }

                string targetPath = GetDllPath();
                string dir = Path.GetDirectoryName(targetPath);
                if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
                    Directory.CreateDirectory(dir);

                string tmpPath = targetPath + ".tmp";
                string bakPath = targetPath + ".bak";
                File.WriteAllBytes(tmpPath, dllBytes);
                if (File.Exists(targetPath))
                {
                    try
                    {
                        File.Replace(tmpPath, targetPath, bakPath, ignoreMetadataErrors: true);
                    }
                    catch
                    {
                        File.Delete(targetPath);
                        File.Move(tmpPath, targetPath);
                    }
                }
                else
                {
                    File.Move(tmpPath, targetPath);
                }

                // Invalidate AppDomain loader cache so the next action call hot-reloads the new DLL immediately.
                AppDomain.CurrentDomain.SetData("GesekiBridge.LoadedStamp", null);
                AppDomain.CurrentDomain.SetData("GesekiBridge.LoadedAsm", null);

                outcome.Ok = true;
                outcome.Updated = true;
                outcome.Message = "Updated gesekibridge.dll to v" + outcome.LatestVersion + " (SHA-256 verified).";
                cph.SetGlobalVar("gesekiDllVersion", outcome.LatestVersion, false);
                cph.SetGlobalVar("gesekiDllUpdateStatus", "updated", false);
                cph.LogInfo("[Geseki Bridge] " + outcome.Message);
                return outcome;
            }
            catch (Exception ex)
            {
                outcome.Message = ex.Message;
                cph.SetGlobalVar("gesekiDllUpdateStatus", "error", false);
                cph.LogWarn("[Geseki Bridge] Update check failed: " + ex.Message);
                return outcome;
            }
        }

        private static bool IsAllowedDownloadUrl(string raw)
        {
            if (string.IsNullOrWhiteSpace(raw)) return false;
            Uri u;
            if (!Uri.TryCreate(raw.Trim(), UriKind.Absolute, out u)) return false;
            if (!u.Scheme.Equals("https", StringComparison.OrdinalIgnoreCase)) return false;
            if (!string.IsNullOrEmpty(u.UserInfo)) return false;
            if (u.Port != 443) return false;

            string host = u.Host.ToLowerInvariant();
            if (host == "github.com")
            {
                return u.AbsolutePath.StartsWith("/sekisungkarak/geseki-bridge-streamerbot/releases/download/",
                    StringComparison.OrdinalIgnoreCase);
            }
            return host == "objects.githubusercontent.com" ||
                   host == "release-assets.githubusercontent.com" ||
                   host == "github-releases.githubusercontent.com";
        }

        private static bool IsAllowedApiUrl(string raw)
        {
            Uri u;
            if (!Uri.TryCreate(raw, UriKind.Absolute, out u)) return false;
            return u.Scheme.Equals("https", StringComparison.OrdinalIgnoreCase) &&
                   u.Host.Equals("api.github.com", StringComparison.OrdinalIgnoreCase) &&
                   u.Port == 443 &&
                   string.IsNullOrEmpty(u.UserInfo);
        }

        private static byte[] DownloadBytesStrict(string startUrl, int maxBytes, bool allowRedirect)
        {
            string currentUrl = startUrl;
            for (int hop = 0; hop <= MaxRedirects; hop++)
            {
                if (allowRedirect)
                {
                    if (!IsAllowedDownloadUrl(currentUrl))
                        throw new InvalidOperationException("Blocked download host: " + currentUrl);
                }
                else
                {
                    if (!IsAllowedApiUrl(currentUrl))
                        throw new InvalidOperationException("Blocked API host: " + currentUrl);
                }

                HttpWebRequest req = (HttpWebRequest)WebRequest.Create(currentUrl);
                req.Method = "GET";
                req.AllowAutoRedirect = false;
                req.UseDefaultCredentials = false;
                req.Credentials = null;
                req.Timeout = 10000;
                req.ReadWriteTimeout = 15000;
                req.UserAgent = "geseki-bridge-streamerbot/" + ExtensionEntry.Version;
                if (!allowRedirect)
                    req.Accept = "application/vnd.github+json";

                using (HttpWebResponse resp = (HttpWebResponse)req.GetResponse())
                {
                    int code = (int)resp.StatusCode;
                    if (allowRedirect && (code == 301 || code == 302 || code == 303 || code == 307 || code == 308))
                    {
                        string loc = resp.Headers["Location"];
                        if (string.IsNullOrWhiteSpace(loc))
                            throw new InvalidOperationException("Redirect without Location header.");
                        currentUrl = loc.Trim();
                        continue;
                    }
                    if (code < 200 || code >= 300)
                        throw new InvalidOperationException("HTTP " + code);

                    using (Stream s = resp.GetResponseStream())
                    using (MemoryStream ms = new MemoryStream())
                    {
                        byte[] buf = new byte[16384];
                        int total = 0;
                        int read;
                        while ((read = s.Read(buf, 0, buf.Length)) > 0)
                        {
                            total += read;
                            if (total > maxBytes)
                                throw new InvalidOperationException("Response exceeded size limit.");
                            ms.Write(buf, 0, read);
                        }
                        return ms.ToArray();
                    }
                }
            }
            throw new InvalidOperationException("Too many redirects.");
        }

        internal static bool TryParseStrictSemver(string raw, out int[] parts)
        {
            parts = new[] { 0, 0, 0 };
            if (string.IsNullOrWhiteSpace(raw)) return false;
            string s = raw.Trim();
            if (s.StartsWith("v", StringComparison.OrdinalIgnoreCase))
                s = s.Substring(1);
            int dash = s.IndexOfAny(new[] { '-', '+' });
            if (dash >= 0)
                s = s.Substring(0, dash);
            string[] segs = s.Split('.');
            if (segs.Length < 1 || segs.Length > 3) return false;
            for (int i = 0; i < segs.Length; i++)
            {
                if (segs[i].Length == 0 || segs[i].Length > 6) return false;
                int v = 0;
                for (int k = 0; k < segs[i].Length; k++)
                {
                    char ch = segs[i][k];
                    if (ch < '0' || ch > '9') return false;
                    v = v * 10 + (ch - '0');
                }
                parts[i] = v;
            }
            return true;
        }

        internal static int CompareSemver(int[] a, int[] b)
        {
            for (int i = 0; i < 3; i++)
            {
                if (a[i] != b[i]) return a[i] > b[i] ? 1 : -1;
            }
            return 0;
        }

        private static string ExtractSha256Hex(string text)
        {
            if (string.IsNullOrWhiteSpace(text)) return null;
            string[] tokens = text.Trim().Split(new[] { ' ', '\t', '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
            if (tokens.Length == 0) return null;
            string h = tokens[0].Trim();
            if (h.Length != 64) return null;
            for (int i = 0; i < 64; i++)
            {
                char c = h[i];
                bool hex = (c >= '0' && c <= '9') || (c >= 'a' && c <= 'f') || (c >= 'A' && c <= 'F');
                if (!hex) return null;
            }
            return h.ToLowerInvariant();
        }

        private static string ComputeSha256Hex(byte[] data)
        {
            using (SHA256 sha = SHA256.Create())
            {
                byte[] digest = sha.ComputeHash(data);
                StringBuilder sb = new StringBuilder(64);
                for (int i = 0; i < digest.Length; i++)
                    sb.Append(digest[i].ToString("x2"));
                return sb.ToString();
            }
        }
    }
}
