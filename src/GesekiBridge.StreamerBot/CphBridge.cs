using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;

namespace GesekiBridge.StreamerBot
{
    /// <summary>
    /// Version-independent cached-delegate bridge to Streamer.bot's CPH (IInlineInvokeProxy).
    /// Avoids compile-time coupling to Streamer.bot.Plugin.Interface.dll so gesekibridge.dll
    /// works across Streamer.bot v0.2.x, v1.0.x, and future releases without recompilation.
    /// </summary>
    internal sealed class CphBridge
    {
        private delegate bool TryGetArgObjDelegate(string argName, out object value);

        private readonly object _cph;
        private readonly Func<string, string, string[], bool> _registerCustomTrigger;
        private readonly Action<string, Dictionary<string, object>> _triggerCodeEvent;
        private readonly Action<string, object, bool> _setGlobalVar;
        private readonly Action<string, object> _setArgument;
        private readonly Func<string, string, int, string> _obsSendRaw;
        private readonly Func<int, bool> _websocketIsConnected;
        private readonly Action<int> _websocketConnect;
        private readonly Action<string> _logInfo;
        private readonly Action<string> _logWarn;
        private readonly Action<string> _logError;
        private readonly TryGetArgObjDelegate _tryGetArgObj;
        private readonly MethodInfo _tryGetArgFallback;
        private readonly MethodInfo _ytSendMsg;
        private readonly MethodInfo _ytSendLatest;
        private readonly MethodInfo _ytTimeoutById;
        private readonly MethodInfo _ytTimeoutByName;
        private readonly MethodInfo _ytBanById;
        private readonly MethodInfo _ytBanByName;
        private readonly MethodInfo _resetFirstWords;

        public CphBridge(object cph)
        {
            if (cph == null)
                throw new ArgumentNullException(nameof(cph));

            _cph = cph;
            Type t = cph.GetType();

            _registerCustomTrigger = BindFunc<Func<string, string, string[], bool>>(
                t, cph, "RegisterCustomTrigger",
                new[] { typeof(string), typeof(string), typeof(string[]) });

            _triggerCodeEvent = BindAction<Action<string, Dictionary<string, object>>>(
                t, cph, "TriggerCodeEvent",
                new[] { typeof(string), typeof(Dictionary<string, object>) });

            _setGlobalVar = BindAction<Action<string, object, bool>>(
                t, cph, "SetGlobalVar",
                new[] { typeof(string), typeof(object), typeof(bool) });

            _setArgument = BindAction<Action<string, object>>(
                t, cph, "SetArgument",
                new[] { typeof(string), typeof(object) });

            _obsSendRaw = BindFunc<Func<string, string, int, string>>(
                t, cph, "ObsSendRaw",
                new[] { typeof(string), typeof(string), typeof(int) });

            _websocketIsConnected = BindFunc<Func<int, bool>>(
                t, cph, "WebsocketIsConnected",
                new[] { typeof(int) });

            _websocketConnect = BindAction<Action<int>>(
                t, cph, "WebsocketConnect",
                new[] { typeof(int) });

            _logInfo = BindAction<Action<string>>(t, cph, "LogInfo", new[] { typeof(string) });
            _logWarn = BindAction<Action<string>>(t, cph, "LogWarn", new[] { typeof(string) });
            _logError = BindAction<Action<string>>(t, cph, "LogError", new[] { typeof(string) });

            _ytSendMsg = FindMethod(t, "SendYouTubeMessage", new[] { typeof(string), typeof(bool), typeof(bool), typeof(string) }, false)
                ?? FindMethod(t, "SendYouTubeMessage", new[] { typeof(string), typeof(bool), typeof(bool) }, false)
                ?? FindMethod(t, "SendYouTubeMessage", new[] { typeof(string), typeof(bool) }, false)
                ?? FindMethod(t, "SendYouTubeMessage", new[] { typeof(string) }, false);

            _ytSendLatest = FindMethod(t, "SendYouTubeMessageToLatestMonitored", new[] { typeof(string), typeof(bool), typeof(bool) }, false)
                ?? FindMethod(t, "SendYouTubeMessageToLatestMonitored", new[] { typeof(string), typeof(bool) }, false)
                ?? FindMethod(t, "SendYouTubeMessageToLatestMonitored", new[] { typeof(string) }, false);

            _ytTimeoutById = FindMethod(t, "YouTubeTimeoutUserById", new[] { typeof(string), typeof(int), typeof(string) }, false)
                ?? FindMethod(t, "YouTubeTimeoutUserById", new[] { typeof(string), typeof(int) }, false);

            _ytTimeoutByName = FindMethod(t, "YouTubeTimeoutUserByName", new[] { typeof(string), typeof(int), typeof(string) }, false)
                ?? FindMethod(t, "YouTubeTimeoutUserByName", new[] { typeof(string), typeof(int) }, false);

            _ytBanById = FindMethod(t, "YouTubeBanUserById", new[] { typeof(string), typeof(string) }, false)
                ?? FindMethod(t, "YouTubeBanUserById", new[] { typeof(string) }, false);

            _ytBanByName = FindMethod(t, "YouTubeBanUserByName", new[] { typeof(string), typeof(string) }, false)
                ?? FindMethod(t, "YouTubeBanUserByName", new[] { typeof(string) }, false);

            _resetFirstWords = FindMethod(t, "ResetFirstWords", Type.EmptyTypes, false);

            MethodInfo tryGetObj = FindMethod(t, "TryGetArg", new[] { typeof(string), typeof(object).MakeByRefType() }, false);
            if (tryGetObj != null)
            {
                _tryGetArgObj = (TryGetArgObjDelegate)Delegate.CreateDelegate(typeof(TryGetArgObjDelegate), cph, tryGetObj);
            }
            else
            {
                MethodInfo genericTryGet = t.GetMethods(BindingFlags.Public | BindingFlags.Instance)
                    .FirstOrDefault(m => m.Name == "TryGetArg" && m.IsGenericMethodDefinition && m.GetParameters().Length == 2);
                if (genericTryGet != null)
                {
                    _tryGetArgFallback = genericTryGet.MakeGenericMethod(typeof(string));
                }
            }
        }

        private static MethodInfo FindMethod(Type t, string name, Type[] paramTypes, bool allowGeneric)
        {
            const BindingFlags flags = BindingFlags.Public | BindingFlags.Instance;
            MethodInfo direct = t.GetMethod(name, flags, null, paramTypes, null);
            if (direct != null && (allowGeneric || !direct.IsGenericMethod))
                return direct;

            foreach (Type iface in t.GetInterfaces())
            {
                MethodInfo im = iface.GetMethod(name, flags, null, paramTypes, null);
                if (im != null && (allowGeneric || !im.IsGenericMethod))
                    return im;
            }
            return null;
        }

        private static TDelegate BindFunc<TDelegate>(Type t, object target, string name, Type[] paramTypes)
            where TDelegate : class
        {
            MethodInfo m = FindMethod(t, name, paramTypes, false);
            return m != null ? Delegate.CreateDelegate(typeof(TDelegate), target, m) as TDelegate : null;
        }

        private static TDelegate BindAction<TDelegate>(Type t, object target, string name, Type[] paramTypes)
            where TDelegate : class
        {
            MethodInfo m = FindMethod(t, name, paramTypes, false);
            return m != null ? Delegate.CreateDelegate(typeof(TDelegate), target, m) as TDelegate : null;
        }

        public bool RegisterCustomTrigger(string triggerName, string eventName, string[] categories)
        {
            if (_registerCustomTrigger == null) return false;
            return _registerCustomTrigger(triggerName, eventName, categories);
        }

        public void TriggerCodeEvent(string eventName, Dictionary<string, object> args)
        {
            _triggerCodeEvent?.Invoke(eventName, args);
        }

        public void SetGlobalVar(string varName, object value, bool persisted)
        {
            _setGlobalVar?.Invoke(varName, value, persisted);
        }

        public void SetArgument(string variableName, object value)
        {
            _setArgument?.Invoke(variableName, value);
        }

        public string ObsSendRaw(string requestType, string data, int connection)
        {
            if (_obsSendRaw == null) return "";
            return _obsSendRaw(requestType, data, connection) ?? "";
        }

        public bool WebsocketIsConnected(int connection)
        {
            if (_websocketIsConnected == null) return false;
            return _websocketIsConnected(connection);
        }

        public void WebsocketConnect(int connection)
        {
            _websocketConnect?.Invoke(connection);
        }

        public bool TryGetArg(string argName, out string value)
        {
            value = null;
            if (_tryGetArgObj != null)
            {
                object raw;
                if (_tryGetArgObj(argName, out raw))
                {
                    value = raw?.ToString();
                    return true;
                }
                return false;
            }
            if (_tryGetArgFallback != null)
            {
                object[] invokeArgs = new object[] { argName, null };
                object ok = _tryGetArgFallback.Invoke(_cph, invokeArgs);
                if (ok is bool && (bool)ok)
                {
                    value = invokeArgs[1]?.ToString();
                    return true;
                }
            }
            return false;
        }

        public void LogInfo(string msg) => _logInfo?.Invoke(msg);
        public void LogWarn(string msg) => _logWarn?.Invoke(msg);
        public void LogError(string msg) => _logError?.Invoke(msg);

        private bool InvokeBoolOrVoid(MethodInfo m, params object[] fullArgs)
        {
            if (m == null) return false;
            int n = m.GetParameters().Length;
            object[] args = fullArgs;
            if (n < fullArgs.Length)
            {
                args = new object[n];
                Array.Copy(fullArgs, args, n);
            }
            object res = m.Invoke(_cph, args);
            if (m.ReturnType == typeof(bool) && res is bool)
                return (bool)res;
            return true;
        }

        public bool SendYouTubeMessage(string message, bool useBot, string broadcastId)
        {
            string bc = string.IsNullOrWhiteSpace(broadcastId) ? null : broadcastId.Trim();
            if (bc != null && _ytSendMsg != null)
                return InvokeBoolOrVoid(_ytSendMsg, message, useBot, true, bc);
            if (_ytSendLatest != null)
                return InvokeBoolOrVoid(_ytSendLatest, message, useBot, true);
            if (_ytSendMsg != null)
                return InvokeBoolOrVoid(_ytSendMsg, message, useBot, true, bc);
            return false;
        }

        public bool YouTubeTimeoutUser(string userId, string username, int durationSec, string broadcastId)
        {
            string bc = string.IsNullOrWhiteSpace(broadcastId) ? null : broadcastId.Trim();
            if (!string.IsNullOrWhiteSpace(userId) && _ytTimeoutById != null)
                return InvokeBoolOrVoid(_ytTimeoutById, userId.Trim(), durationSec, bc);
            if (!string.IsNullOrWhiteSpace(username) && _ytTimeoutByName != null)
                return InvokeBoolOrVoid(_ytTimeoutByName, username.Trim(), durationSec, bc);
            return false;
        }

        public bool YouTubeBanUser(string userId, string username, string broadcastId)
        {
            string bc = string.IsNullOrWhiteSpace(broadcastId) ? null : broadcastId.Trim();
            if (!string.IsNullOrWhiteSpace(userId) && _ytBanById != null)
                return InvokeBoolOrVoid(_ytBanById, userId.Trim(), bc);
            if (!string.IsNullOrWhiteSpace(username) && _ytBanByName != null)
                return InvokeBoolOrVoid(_ytBanByName, username.Trim(), bc);
            return false;
        }

        public bool ResetFirstWords()
        {
            if (_resetFirstWords == null)
                return false;
            return InvokeBoolOrVoid(_resetFirstWords);
        }
    }
}
