using System;
using System.IO;
using System.Reflection;

public class CPHInline
{
    private const string EntryMethod = "__ENTRY_METHOD__";
    private static readonly object LoadLock = new object();
    private static string _boundStamp = "";
    private static Func<object, bool> _boundFn = null;

    public bool Execute()
    {
        try
        {
            Func<object, bool> fn = ResolveEntry();
            if (fn == null)
            {
                CPH.LogError("[Geseki Bridge] Missing dlls\\gesekibridge.dll. Run '[Setup] Check & Update DLL' or place gesekibridge.dll in Streamer.bot\\dlls\\.");
                return false;
            }
            return fn(CPH);
        }
        catch (Exception ex)
        {
            CPH.LogError("[Geseki Bridge] " + EntryMethod + " error: " + ex.Message);
            return false;
        }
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

    private static Func<object, bool> ResolveEntry()
    {
        string dllPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "dlls", "gesekibridge.dll");
        if (!File.Exists(dllPath)) return null;

        FileInfo fi = new FileInfo(dllPath);
        string stamp = fi.LastWriteTimeUtc.Ticks + ":" + fi.Length;

        Func<object, bool> curFn = _boundFn;
        if (curFn != null && _boundStamp == stamp)
            return curFn;

        lock (LoadLock)
        {
            if (_boundFn != null && _boundStamp == stamp)
                return _boundFn;

            EnsureResolver();
            string cachedStamp = AppDomain.CurrentDomain.GetData("GesekiBridge.LoadedStamp") as string;
            Assembly asm = AppDomain.CurrentDomain.GetData("GesekiBridge.LoadedAsm") as Assembly;
            if (asm == null || cachedStamp != stamp)
            {
                byte[] bytes = File.ReadAllBytes(dllPath);
                asm = Assembly.Load(bytes);
                AppDomain.CurrentDomain.SetData("GesekiBridge.LoadedStamp", stamp);
                AppDomain.CurrentDomain.SetData("GesekiBridge.LoadedAsm", asm);
            }

            Type t = asm.GetType("GesekiBridge.StreamerBot.ExtensionEntry");
            MethodInfo m = t?.GetMethod(EntryMethod, BindingFlags.Public | BindingFlags.Static);
            if (m == null) return null;

            _boundFn = (Func<object, bool>)Delegate.CreateDelegate(typeof(Func<object, bool>), m);
            _boundStamp = stamp;
            return _boundFn;
        }
    }
}
