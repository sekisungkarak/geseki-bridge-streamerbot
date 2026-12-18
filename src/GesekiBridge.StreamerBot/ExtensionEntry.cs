using System;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Threading.Tasks;

namespace GesekiBridge.StreamerBot
{
    /// <summary>
    /// Public static entry points invoked by the thin C# loader inside geseki-bridge-streamerbot.sb.
    /// Keeping these signatures stable guarantees users never need to re-import the .sb file when updating gesekibridge.dll.
    /// </summary>
    public static class ExtensionEntry
    {
        public const string Version = "0.2.0";

        private static readonly ConditionalWeakTable<object, CphBridge> BridgeCache =
            new ConditionalWeakTable<object, CphBridge>();

        private static CphBridge GetBridge(object cphObj)
        {
            if (cphObj == null)
                throw new ArgumentNullException(nameof(cphObj));
            return BridgeCache.GetValue(cphObj, key => new CphBridge(key));
        }

        public static string GetVersion()
        {
            return Version;
        }

        public static void InitTriggers(object cphObj)
        {
            TriggerRegistry.RegisterAll(GetBridge(cphObj));
        }

        public static bool RegisterAndConnect(object cphObj)
        {
            var cph = GetBridge(cphObj);
            TriggerRegistry.RegisterAll(cph);
            TriggerRegistry.AutoConnectClient(cph);

            // Non-blocking background auto-update check on startup (unless disabled via %gesekiAutoUpdate% = "false").
            string autoFlag;
            bool allowAuto = true;
            if (cph.TryGetArg("gesekiAutoUpdate", out autoFlag) &&
                string.Equals(autoFlag?.Trim(), "false", StringComparison.OrdinalIgnoreCase))
            {
                allowAuto = false;
            }

            if (allowAuto)
            {
                Task.Run(() =>
                {
                    var res = DllUpdater.CheckAndUpdate(cph, forceDownload: false);
                    if (res.Updated)
                    {
                        ReloadAndRegisterNewDll(cphObj, cph);
                    }
                });
            }

            return true;
        }

        public static bool RouteEvent(object cphObj)
        {
            return EventRouter.Route(GetBridge(cphObj));
        }

        public static bool SendVendorRequest(object cphObj)
        {
            return BridgeControls.SendVendorRequest(GetBridge(cphObj));
        }

        public static bool HandleYouTubeBridge(object cphObj)
        {
            return YouTubeBridge.Execute(GetBridge(cphObj));
        }

        public static bool CheckAndUpdate(object cphObj)
        {
            var cph = GetBridge(cphObj);
            string forceStr;
            bool force = cph.TryGetArg("forceUpdate", out forceStr) &&
                         string.Equals(forceStr?.Trim(), "true", StringComparison.OrdinalIgnoreCase);

            var res = DllUpdater.CheckAndUpdate(cph, force);
            cph.SetArgument("gesekiUpdateMessage", res.Message);
            cph.SetArgument("gesekiUpdated", res.Updated);
            cph.SetArgument("gesekiLatestVersion", res.LatestVersion);

            if (res.Updated)
            {
                ReloadAndRegisterNewDll(cphObj, cph);
            }
            return res.Ok;
        }

        private static void ReloadAndRegisterNewDll(object cphObj, CphBridge cph)
        {
            try
            {
                string dllPath = DllUpdater.GetDllPath();
                if (!System.IO.File.Exists(dllPath)) return;
                byte[] bytes = System.IO.File.ReadAllBytes(dllPath);
                Assembly newAsm = Assembly.Load(bytes);
                var fi = new System.IO.FileInfo(dllPath);
                string stamp = fi.LastWriteTimeUtc.Ticks + ":" + fi.Length;
                AppDomain.CurrentDomain.SetData("GesekiBridge.LoadedStamp", stamp);
                AppDomain.CurrentDomain.SetData("GesekiBridge.LoadedAsm", newAsm);

                Type entry = newAsm.GetType("GesekiBridge.StreamerBot.ExtensionEntry");
                MethodInfo init = entry?.GetMethod("InitTriggers", BindingFlags.Public | BindingFlags.Static);
                init?.Invoke(null, new object[] { cphObj });
            }
            catch (Exception ex)
            {
                cph.LogWarn("[Geseki Bridge] Updated DLL saved; restart Streamer.bot to finish reload: " + ex.Message);
            }
        }
    }
}
