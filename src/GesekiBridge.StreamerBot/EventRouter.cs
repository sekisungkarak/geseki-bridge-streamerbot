using System;
using System.Collections.Generic;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace GesekiBridge.StreamerBot
{
    internal static class EventRouter
    {
        private static readonly object StateLock = new object();
        private static string _lastStatusSig = "";
        private static string _lastNowPlayingSig = "";

        public static bool Route(CphBridge cph)
        {
            // Trigger 804 (WebSocket Client Closed) arrives without a "message" argument
            string raw;
            if (!cph.TryGetArg("message", out raw) || string.IsNullOrWhiteSpace(raw))
            {
                string trigName;
                cph.TryGetArg("triggerName", out trigName);
                if (!string.IsNullOrEmpty(trigName) && trigName.IndexOf("Close", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    lock (StateLock)
                    {
                        _lastStatusSig = "";
                    }
                    cph.SetGlobalVar("bridgeConnected", false, false);
                    var discArgs = new Dictionary<string, object>
                    {
                        { "type", "bridge" },
                        { "event", "disconnected" },
                        { "connected", false }
                    };
                    cph.TriggerCodeEvent("geseki.bridge.disconnected", discArgs);
                }
                return true;
            }

            JObject msg;
            try
            {
                msg = JObject.Parse(raw);
            }
            catch (Exception ex)
            {
                cph.LogWarn("[Geseki Bridge] Failed to parse JSON message: " + ex.Message);
                return true;
            }

            string msgType = Str(msg, "type");
            if (string.IsNullOrEmpty(msgType) || msgType == "pong")
            {
                return true;
            }

            if (msgType == "hello")
            {
                HandleHello(cph, msg, raw);
                return true;
            }
            if (msgType == "status")
            {
                HandleStatus(cph, msg, raw);
                return true;
            }
            if (msgType == "nowplaying")
            {
                HandleNowPlaying(cph, msg, raw);
                return true;
            }
            if (msgType == "theme")
            {
                HandleTheme(cph, msg, raw);
                return true;
            }
            if (msgType == "gtavi.palette")
            {
                HandleGtaViPalette(cph, msg, raw);
                return true;
            }
            if (msgType == "tiktok")
            {
                HandleTikTok(cph, msg, raw);
                return true;
            }

            var extra = new Dictionary<string, object>();
            CopyObjectProps(msg, extra);
            FireRaw(cph, msgType, "", raw, extra);
            return true;
        }

        private static void HandleHello(CphBridge cph, JObject msg, string raw)
        {
            var a = new Dictionary<string, object>();
            CopyObjectProps(msg, a);

            JObject theme = msg["theme"] as JObject;
            if (theme != null)
            {
                CopyObjectProps(theme, a);
                cph.SetGlobalVar("themeSlug", Str(theme, "slug"), false);
                cph.SetGlobalVar("themeName", Str(theme, "name"), false);
                cph.SetGlobalVar("themeAccent", Str(theme, "accent"), false);
            }

            string bridge = Str(msg, "bridge");
            bool licensed = Bool(msg, "licensed");

            cph.SetGlobalVar("bridgeConnected", true, false);
            cph.SetGlobalVar("bridgeVersion", bridge, false);
            cph.SetGlobalVar("licensed", licensed, false);

            a["type"] = "hello";
            a["event"] = "connected";
            a["connected"] = true;
            a["rawJson"] = raw;

            cph.TriggerCodeEvent("geseki.bridge.connected", a);
            FireRaw(cph, "hello", "connected", raw, a);
        }

        private static void HandleStatus(CphBridge cph, JObject msg, string raw)
        {
            JObject tt = msg["tiktok"] as JObject;
            JObject obs = msg["obs"] as JObject;

            string ttState = tt != null ? Str(tt, "state") : "";
            string ttUser = tt != null ? Str(tt, "username") : "";
            bool obsStreaming = obs != null && Bool(obs, "streaming");
            bool licensed = Bool(msg, "licensed");

            string sig = ttState + "|" + ttUser + "|" + obsStreaming;
            bool changed;
            lock (StateLock)
            {
                changed = sig != _lastStatusSig;
                if (changed) _lastStatusSig = sig;
            }

            cph.SetGlobalVar("tiktokState", ttState, false);
            cph.SetGlobalVar("tiktokUsername", ttUser, false);
            cph.SetGlobalVar("obsStreaming", obsStreaming, false);
            cph.SetGlobalVar("licensed", licensed, false);

            if (!changed)
                return;

            var a = new Dictionary<string, object>();
            if (obs != null) CopyObjectProps(obs, a);
            if (tt != null) CopyObjectProps(tt, a);
            a["licensed"] = licensed;
            a["streaming"] = obsStreaming;
            a["type"] = "status";
            a["event"] = "tiktokState";
            a["rawJson"] = raw;

            cph.TriggerCodeEvent("geseki.bridge.tiktokState", a);
            FireRaw(cph, "status", ttState, raw, a);
        }

        private static void HandleNowPlaying(CphBridge cph, JObject msg, string raw)
        {
            JObject data = msg["data"] as JObject;
            if (data == null) return;

            string curId = Str(data, "current_session_id");
            JArray sessions = data["sessions"] as JArray;
            JObject active = null;

            if (sessions != null)
            {
                foreach (JToken tok in sessions)
                {
                    JObject s = tok as JObject;
                    if (s == null) continue;
                    string appId = Str(s, "source_app_id");
                    JObject pb = s["playback_info"] as JObject;
                    int st = pb != null ? Int(pb, "PlaybackStatus") : 0;
                    if (!string.IsNullOrEmpty(curId) && appId == curId)
                    {
                        active = s;
                        break;
                    }
                    if (active == null && st == 4)
                    {
                        active = s;
                    }
                }
                if (active == null && sessions.Count > 0)
                {
                    active = sessions[0] as JObject;
                }
            }

            string app = active != null ? Str(active, "source_app_id") : "";
            JObject mp = active != null ? active["media_properties"] as JObject : null;
            JObject pbi = active != null ? active["playback_info"] as JObject : null;

            string title = mp != null ? Str(mp, "Title") : "";
            string artist = mp != null ? Str(mp, "Artist") : "";
            string cover = mp != null ? Str(mp, "Thumbnail") : "";
            int statusCode = pbi != null ? Int(pbi, "PlaybackStatus") : 0;
            string statusText = PlaybackStatusName(statusCode);

            string sig = app + "|" + title + "|" + artist + "|" + statusCode + "|" + cover;
            bool changed;
            bool wasEmpty;
            lock (StateLock)
            {
                wasEmpty = string.IsNullOrEmpty(_lastNowPlayingSig);
                changed = sig != _lastNowPlayingSig;
                if (changed) _lastNowPlayingSig = sig;
            }
            if (!changed)
                return;

            cph.SetGlobalVar("songTitle", title, false);
            cph.SetGlobalVar("songArtist", artist, false);
            cph.SetGlobalVar("songState", statusText, false);

            if (wasEmpty && string.IsNullOrEmpty(title) && statusCode == 0)
                return;

            var a = new Dictionary<string, object>();
            a["current_session_id"] = curId;
            a["source_app_id"] = app;
            if (mp != null) CopyObjectProps(mp, a);
            if (pbi != null) CopyObjectProps(pbi, a);
            a["playbackState"] = statusText;
            a["isPlaying"] = statusCode == 4;
            a["type"] = "nowplaying";
            a["event"] = "nowPlaying";
            a["eventData"] = data.ToString(Formatting.None);
            a["rawJson"] = raw;

            cph.TriggerCodeEvent("geseki.media.nowPlaying", a);
            FireRaw(cph, "nowplaying", statusText, raw, a);
        }

        private static void HandleTheme(CphBridge cph, JObject msg, string raw)
        {
            JObject theme = msg["theme"] as JObject;
            if (theme == null) return;

            string slug = Str(theme, "slug");
            string name = Str(theme, "name");
            string accent = Str(theme, "accent");

            cph.SetGlobalVar("themeSlug", slug, false);
            cph.SetGlobalVar("themeName", name, false);
            cph.SetGlobalVar("themeAccent", accent, false);

            var a = new Dictionary<string, object>();
            CopyObjectProps(theme, a);
            a["type"] = "theme";
            a["event"] = "theme";
            a["eventData"] = theme.ToString(Formatting.None);
            a["rawJson"] = raw;

            cph.TriggerCodeEvent("geseki.bridge.theme", a);
            FireRaw(cph, "theme", slug, raw, a);
        }

        private static void HandleGtaViPalette(CphBridge cph, JObject msg, string raw)
        {
            JObject pal = msg["gtaviPalette"] as JObject;
            if (pal == null) return;

            var a = new Dictionary<string, object>();
            CopyObjectProps(pal, a);
            a["type"] = "gtavi.palette";
            a["event"] = "gtaviPalette";
            a["eventData"] = pal.ToString(Formatting.None);
            a["rawJson"] = raw;

            cph.TriggerCodeEvent("geseki.bridge.gtaviPalette", a);
            FireRaw(cph, "gtavi.palette", Str(pal, "id"), raw, a);
        }

        private static void HandleTikTok(CphBridge cph, JObject msg, string raw)
        {
            string ev = Str(msg, "event");
            bool simulated = Bool(msg, "simulated");
            JObject data = msg["data"] as JObject ?? new JObject();

            if (string.IsNullOrEmpty(ev) || ev == "social" || ev == "roomOwner")
                return;

            var a = new Dictionary<string, object>();
            CopyObjectProps(data, a);
            a["type"] = "tiktok";
            a["event"] = ev;
            a["simulated"] = simulated;
            a["eventData"] = data.ToString(Formatting.None);
            a["rawJson"] = raw;

            switch (ev)
            {
                case "chat":
                    cph.TriggerCodeEvent("geseki.tiktok.chat", a);
                    break;
                case "emote":
                    cph.TriggerCodeEvent("geseki.tiktok.emote", a);
                    break;
                case "gift":
                {
                    int repeatCount = Math.Max(1, Int(data, "repeatCount"));
                    bool repeatEnd = Bool(data, "repeatEnd");
                    int giftType = Int(data, "giftType");
                    int diamondCount = Int(data, "diamondCount");
                    if (diamondCount <= 0) diamondCount = Int(data, "giftCost");
                    a["totalDiamonds"] = diamondCount * repeatCount;

                    cph.TriggerCodeEvent("geseki.tiktok.gift", a);
                    if (giftType != 1 || repeatEnd)
                    {
                        cph.TriggerCodeEvent("geseki.tiktok.giftEnd", a);
                    }
                    break;
                }
                case "like":
                {
                    long totalLikes = Long(data, "totalLikeCount");
                    if (totalLikes <= 0) totalLikes = Long(data, "totalLikes");
                    cph.SetGlobalVar("totalLikes", totalLikes, false);
                    cph.TriggerCodeEvent("geseki.tiktok.like", a);
                    break;
                }
                case "follow":
                    cph.TriggerCodeEvent("geseki.tiktok.follow", a);
                    break;
                case "share":
                    cph.TriggerCodeEvent("geseki.tiktok.share", a);
                    break;
                case "member":
                    cph.TriggerCodeEvent("geseki.tiktok.member", a);
                    break;
                case "subscribe":
                    cph.TriggerCodeEvent("geseki.tiktok.subscribe", a);
                    break;
                case "superFan":
                    cph.TriggerCodeEvent("geseki.tiktok.superFan", a);
                    break;
                case "superFanJoin":
                    cph.TriggerCodeEvent("geseki.tiktok.superFanJoin", a);
                    break;
                case "superFanBox":
                    cph.TriggerCodeEvent("geseki.tiktok.superFanBox", a);
                    break;
                case "fanClubUpgrade":
                    cph.TriggerCodeEvent("geseki.tiktok.fanClubUpgrade", a);
                    break;
                case "envelope":
                    cph.TriggerCodeEvent("geseki.tiktok.envelope", a);
                    break;
                case "roomUser":
                {
                    int viewers = Int(data, "viewerCount");
                    cph.SetGlobalVar("viewerCount", viewers, false);
                    cph.TriggerCodeEvent("geseki.tiktok.roomUser", a);
                    break;
                }
                case "roomEvent":
                    cph.TriggerCodeEvent("geseki.tiktok.roomEvent", a);
                    break;
                case "moderation":
                {
                    string modAction = Str(data, "action").ToLowerInvariant();
                    if (modAction == "ban")
                        cph.TriggerCodeEvent("geseki.mod.ban", a);
                    else if (modAction == "mute")
                        cph.TriggerCodeEvent("geseki.mod.mute", a);
                    break;
                }
                case "donation":
                {
                    string provider = Str(data, "provider").ToLowerInvariant();
                    cph.TriggerCodeEvent("geseki.donation.any", a);

                    if (provider == "saweria" || provider == "trakteer" || provider == "sociabuzz" ||
                        provider == "bagibagi" || provider == "sibagi" || provider == "tako" || provider == "tiptap")
                    {
                        cph.TriggerCodeEvent("geseki.donation." + provider, a);
                    }
                    break;
                }
            }

            FireRaw(cph, "tiktok", ev, raw, a);
        }

        private static void FireRaw(CphBridge cph, string msgType, string subEvent, string raw, Dictionary<string, object> baseArgs)
        {
            var rawArgs = new Dictionary<string, object>(baseArgs);
            rawArgs["type"] = msgType;
            if (!string.IsNullOrEmpty(subEvent)) rawArgs["event"] = subEvent;
            rawArgs["rawJson"] = raw;
            cph.TriggerCodeEvent("geseki.raw.any", rawArgs);
        }

        private static void CopyObjectProps(JObject src, Dictionary<string, object> dst)
        {
            if (src == null || dst == null) return;
            foreach (JProperty prop in src.Properties())
            {
                JToken v = prop.Value;
                if (v == null || v.Type == JTokenType.Null || v.Type == JTokenType.Undefined)
                    dst[prop.Name] = "";
                else if (v.Type == JTokenType.Boolean)
                    dst[prop.Name] = v.Value<bool>();
                else if (v.Type == JTokenType.Integer)
                    dst[prop.Name] = v.Value<long>();
                else if (v.Type == JTokenType.Float)
                    dst[prop.Name] = v.Value<double>();
                else if (v.Type == JTokenType.String)
                    dst[prop.Name] = v.Value<string>();
                else
                    dst[prop.Name] = v.ToString(Formatting.None);
            }
        }

        private static string PlaybackStatusName(int code)
        {
            switch (code)
            {
                case 0: return "closed";
                case 1: return "opened";
                case 2: return "changing";
                case 3: return "stopped";
                case 4: return "playing";
                case 5: return "paused";
                default: return "unknown";
            }
        }

        private static string Str(JObject o, string key)
        {
            if (o == null || o[key] == null || o[key].Type == JTokenType.Null) return "";
            return o[key].ToString();
        }

        private static bool Bool(JObject o, string key)
        {
            if (o == null || o[key] == null) return false;
            if (o[key].Type == JTokenType.Boolean) return o[key].Value<bool>();
            string s = o[key].ToString().Trim().ToLowerInvariant();
            return s == "true" || s == "1";
        }

        private static int Int(JObject o, string key)
        {
            if (o == null || o[key] == null) return 0;
            int v;
            return int.TryParse(o[key].ToString(), out v) ? v : 0;
        }

        private static long Long(JObject o, string key)
        {
            if (o == null || o[key] == null) return 0;
            long v;
            return long.TryParse(o[key].ToString(), out v) ? v : 0;
        }
    }
}
