using System;
using System.IO;
using System.Net;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using Newtonsoft.Json.Linq;

public class CPHInline
{
    private const string EntryMethod = "__ENTRY_METHOD__";
    private static readonly bool RunInitTriggers = __RUN_INIT__;
    private const string DllFileName = "gesekibridge.dll";
    private const string ShaFileName = "gesekibridge.dll.sha256";
    private const string ReleasesApiUrl = "https://api.github.com/repos/sekisungkarak/geseki-bridge-streamerbot/releases/latest";

    private static readonly object LoadLock = new object();

    public void Init()
    {
        if (!RunInitTriggers) return;
        try
        {
            Assembly asm = LoadDll(allowBootstrapDownload: false);
            if (asm == null) return;
            Type t = asm.GetType("GesekiBridge.StreamerBot.ExtensionEntry");
            MethodInfo m = t?.GetMethod("InitTriggers", BindingFlags.Public | BindingFlags.Static);
            m?.Invoke(null, new object[] { CPH });
        }
        catch (Exception ex)
        {
            CPH.LogWarn("[Geseki Bridge] Init skipped: " + ex.Message);
        }
    }

    public bool Execute()
    {
        try
        {
            Assembly asm = LoadDll(allowBootstrapDownload: true);
            if (asm == null)
            {
                CPH.LogError("[Geseki Bridge] Missing dlls\\gesekibridge.dll. Download it from GitHub Releases and place it inside Streamer.bot\\dlls\\.");
                return false;
            }
            Type t = asm.GetType("GesekiBridge.StreamerBot.ExtensionEntry");
            MethodInfo m = t?.GetMethod(EntryMethod, BindingFlags.Public | BindingFlags.Static);
            if (m == null)
            {
                CPH.LogError("[Geseki Bridge] Method '" + EntryMethod + "' not found in gesekibridge.dll.");
                return false;
            }
            object res = m.Invoke(null, new object[] { CPH });
            return res is bool ? (bool)res : true;
        }
        catch (TargetInvocationException tie)
        {
            Exception inner = tie.InnerException ?? tie;
            CPH.LogError("[Geseki Bridge] " + EntryMethod + " error: " + inner.Message);
            return false;
        }
        catch (Exception ex)
        {
            CPH.LogError("[Geseki Bridge] Loader error: " + ex.Message);
            return false;
        }
    }

    private static string GetDllPath()
    {
        return Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "dlls", DllFileName);
    }

    private static void EnsureResolver()
    {
        if (AppDomain.CurrentDomain.GetData("GesekiBridge.ResolverInstalled") != null) return;
        AppDomain.CurrentDomain.SetData("GesekiBridge.ResolverInstalled", true);
        AppDomain.CurrentDomain.AssemblyResolve += (sender, args) =>
        {
            string reqName = new AssemblyName(args.Name).Name;
            foreach (Assembly loaded in AppDomain.CurrentDomain.GetAssemblies())
            {
                if (string.Equals(loaded.GetName().Name, reqName, StringComparison.OrdinalIgnoreCase))
                    return loaded;
            }
            return null;
        };
    }

    private Assembly LoadDll(bool allowBootstrapDownload)
    {
        EnsureResolver();
        string dllPath = GetDllPath();

        if (!File.Exists(dllPath) && allowBootstrapDownload)
        {
            TryBootstrapDownload(dllPath);
        }
        if (!File.Exists(dllPath)) return null;

        lock (LoadLock)
        {
            FileInfo fi = new FileInfo(dllPath);
            string stamp = fi.LastWriteTimeUtc.Ticks + ":" + fi.Length;
            string cachedStamp = AppDomain.CurrentDomain.GetData("GesekiBridge.LoadedStamp") as string;
            Assembly cachedAsm = AppDomain.CurrentDomain.GetData("GesekiBridge.LoadedAsm") as Assembly;
            if (cachedAsm != null && cachedStamp == stamp)
                return cachedAsm;

            byte[] bytes = File.ReadAllBytes(dllPath);
            Assembly asm = Assembly.Load(bytes);
            AppDomain.CurrentDomain.SetData("GesekiBridge.LoadedStamp", stamp);
            AppDomain.CurrentDomain.SetData("GesekiBridge.LoadedAsm", asm);
            return asm;
        }
    }

    private void TryBootstrapDownload(string targetPath)
    {
        try
        {
            CPH.LogInfo("[Geseki Bridge] dlls\\gesekibridge.dll not found — downloading latest verified release...");
            ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;

            byte[] apiBytes = DownloadStrict(ReleasesApiUrl, 256 * 1024, false);
            JObject rel = JObject.Parse(Encoding.UTF8.GetString(apiBytes));
            JArray assets = rel["assets"] as JArray;
            string dllUrl = null, shaUrl = null;
            if (assets != null)
            {
                foreach (JToken tok in assets)
                {
                    JObject a = tok as JObject;
                    if (a == null) continue;
                    string name = a["name"]?.ToString() ?? "";
                    string dl = a["browser_download_url"]?.ToString() ?? "";
                    if (name.Equals(DllFileName, StringComparison.OrdinalIgnoreCase)) dllUrl = dl;
                    else if (name.Equals(ShaFileName, StringComparison.OrdinalIgnoreCase)) shaUrl = dl;
                }
            }
            if (!IsAllowedDownload(dllUrl) || !IsAllowedDownload(shaUrl))
            {
                CPH.LogWarn("[Geseki Bridge] Bootstrap skipped: release assets not published yet.");
                return;
            }

            string shaText = Encoding.UTF8.GetString(DownloadStrict(shaUrl, 4096, true)).Trim();
            string expected = shaText.Split(new[] { ' ', '\t', '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries)[0];
            if (expected.Length != 64)
            {
                CPH.LogError("[Geseki Bridge] Invalid checksum file.");
                return;
            }

            byte[] dllBytes = DownloadStrict(dllUrl, 5 * 1024 * 1024, true);
            string actual = Sha256Hex(dllBytes);
            if (!actual.Equals(expected, StringComparison.OrdinalIgnoreCase))
            {
                CPH.LogError("[Geseki Bridge] SHA-256 verification failed during bootstrap.");
                return;
            }

            string dir = Path.GetDirectoryName(targetPath);
            if (!Directory.Exists(dir)) Directory.CreateDirectory(dir);
            string tmp = targetPath + ".tmp";
            File.WriteAllBytes(tmp, dllBytes);
            if (File.Exists(targetPath)) File.Delete(targetPath);
            File.Move(tmp, targetPath);
            CPH.LogInfo("[Geseki Bridge] Downloaded and verified dlls\\gesekibridge.dll (" + dllBytes.Length + " bytes).");
        }
        catch (Exception ex)
        {
            CPH.LogWarn("[Geseki Bridge] Auto-download failed: " + ex.Message);
        }
    }

    private static bool IsAllowedDownload(string raw)
    {
        Uri u;
        if (string.IsNullOrWhiteSpace(raw) || !Uri.TryCreate(raw.Trim(), UriKind.Absolute, out u)) return false;
        if (!u.Scheme.Equals("https", StringComparison.OrdinalIgnoreCase) || u.Port != 443 || !string.IsNullOrEmpty(u.UserInfo)) return false;
        string h = u.Host.ToLowerInvariant();
        if (h == "github.com") return u.AbsolutePath.StartsWith("/sekisungkarak/geseki-bridge-streamerbot/releases/download/", StringComparison.OrdinalIgnoreCase);
        return h == "objects.githubusercontent.com" || h == "release-assets.githubusercontent.com" || h == "github-releases.githubusercontent.com";
    }

    private static byte[] DownloadStrict(string startUrl, int maxBytes, bool allowRedirect)
    {
        string url = startUrl;
        for (int hop = 0; hop <= 4; hop++)
        {
            if (allowRedirect)
            {
                if (!IsAllowedDownload(url)) throw new InvalidOperationException("Blocked download URL.");
            }
            else
            {
                Uri u = new Uri(url);
                if (!u.Scheme.Equals("https", StringComparison.OrdinalIgnoreCase) || !u.Host.Equals("api.github.com", StringComparison.OrdinalIgnoreCase) || u.Port != 443)
                    throw new InvalidOperationException("Blocked API URL.");
            }
            HttpWebRequest req = (HttpWebRequest)WebRequest.Create(url);
            req.Method = "GET";
            req.AllowAutoRedirect = false;
            req.UseDefaultCredentials = false;
            req.Credentials = null;
            req.Timeout = 10000;
            req.ReadWriteTimeout = 15000;
            req.UserAgent = "geseki-bridge-streamerbot-loader/0.1.0";
            if (!allowRedirect) req.Accept = "application/vnd.github+json";
            using (HttpWebResponse resp = (HttpWebResponse)req.GetResponse())
            {
                int code = (int)resp.StatusCode;
                if (allowRedirect && (code == 301 || code == 302 || code == 303 || code == 307 || code == 308))
                {
                    url = (resp.Headers["Location"] ?? "").Trim();
                    continue;
                }
                if (code < 200 || code >= 300) throw new InvalidOperationException("HTTP " + code);
                using (Stream s = resp.GetResponseStream())
                using (MemoryStream ms = new MemoryStream())
                {
                    byte[] buf = new byte[16384];
                    int total = 0, n;
                    while ((n = s.Read(buf, 0, buf.Length)) > 0)
                    {
                        total += n;
                        if (total > maxBytes) throw new InvalidOperationException("Response too large.");
                        ms.Write(buf, 0, n);
                    }
                    return ms.ToArray();
                }
            }
        }
        throw new InvalidOperationException("Too many redirects.");
    }

    private static string Sha256Hex(byte[] data)
    {
        using (SHA256 sha = SHA256.Create())
        {
            byte[] d = sha.ComputeHash(data);
            StringBuilder sb = new StringBuilder(64);
            for (int i = 0; i < d.Length; i++) sb.Append(d[i].ToString("x2"));
            return sb.ToString();
        }
    }
}
