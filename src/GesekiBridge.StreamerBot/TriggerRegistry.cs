using System;
using System.IO;
using Newtonsoft.Json.Linq;

namespace GesekiBridge.StreamerBot
{
    internal static class TriggerRegistry
    {
        private const string GesekiWsClientId = "9fecfcf4-094d-410e-8f42-5f604158e198";

        public static void RegisterAll(CphBridge cph)
        {
            // TikTok LIVE events (16)
            cph.RegisterCustomTrigger("Chat", "geseki.tiktok.chat", new[] { "Geseki Bridge", "TikTok" });
            cph.RegisterCustomTrigger("Gift (All Updates)", "geseki.tiktok.gift", new[] { "Geseki Bridge", "TikTok" });
            cph.RegisterCustomTrigger("Gift (Streak Ended)", "geseki.tiktok.giftEnd", new[] { "Geseki Bridge", "TikTok" });
            cph.RegisterCustomTrigger("Like", "geseki.tiktok.like", new[] { "Geseki Bridge", "TikTok" });
            cph.RegisterCustomTrigger("Follow", "geseki.tiktok.follow", new[] { "Geseki Bridge", "TikTok" });
            cph.RegisterCustomTrigger("Share", "geseki.tiktok.share", new[] { "Geseki Bridge", "TikTok" });
            cph.RegisterCustomTrigger("Join (Member)", "geseki.tiktok.member", new[] { "Geseki Bridge", "TikTok" });
            cph.RegisterCustomTrigger("Subscribe", "geseki.tiktok.subscribe", new[] { "Geseki Bridge", "TikTok" });
            cph.RegisterCustomTrigger("Super Fan", "geseki.tiktok.superFan", new[] { "Geseki Bridge", "TikTok" });
            cph.RegisterCustomTrigger("Super Fan Join", "geseki.tiktok.superFanJoin", new[] { "Geseki Bridge", "TikTok" });
            cph.RegisterCustomTrigger("Super Fan Box", "geseki.tiktok.superFanBox", new[] { "Geseki Bridge", "TikTok" });
            cph.RegisterCustomTrigger("Fan Club Upgrade", "geseki.tiktok.fanClubUpgrade", new[] { "Geseki Bridge", "TikTok" });
            cph.RegisterCustomTrigger("Treasure Box (Envelope)", "geseki.tiktok.envelope", new[] { "Geseki Bridge", "TikTok" });
            cph.RegisterCustomTrigger("Emote (Sticker)", "geseki.tiktok.emote", new[] { "Geseki Bridge", "TikTok" });
            cph.RegisterCustomTrigger("Room Viewers", "geseki.tiktok.roomUser", new[] { "Geseki Bridge", "TikTok" });
            cph.RegisterCustomTrigger("Room Event", "geseki.tiktok.roomEvent", new[] { "Geseki Bridge", "TikTok" });

            // Moderation events (2)
            cph.RegisterCustomTrigger("User Banned", "geseki.mod.ban", new[] { "Geseki Bridge", "Moderation" });
            cph.RegisterCustomTrigger("User Muted", "geseki.mod.mute", new[] { "Geseki Bridge", "Moderation" });

            // Indonesia Donation Relay events (8)
            cph.RegisterCustomTrigger("Donation (Any Platform)", "geseki.donation.any", new[] { "Geseki Bridge", "Donations" });
            cph.RegisterCustomTrigger("Donation - Saweria", "geseki.donation.saweria", new[] { "Geseki Bridge", "Donations" });
            cph.RegisterCustomTrigger("Donation - Trakteer", "geseki.donation.trakteer", new[] { "Geseki Bridge", "Donations" });
            cph.RegisterCustomTrigger("Donation - Sociabuzz", "geseki.donation.sociabuzz", new[] { "Geseki Bridge", "Donations" });
            cph.RegisterCustomTrigger("Donation - BagiBagi", "geseki.donation.bagibagi", new[] { "Geseki Bridge", "Donations" });
            cph.RegisterCustomTrigger("Donation - SiBagi", "geseki.donation.sibagi", new[] { "Geseki Bridge", "Donations" });
            cph.RegisterCustomTrigger("Donation - Tako", "geseki.donation.tako", new[] { "Geseki Bridge", "Donations" });
            cph.RegisterCustomTrigger("Donation - TipTap", "geseki.donation.tiptap", new[] { "Geseki Bridge", "Donations" });

            // Windows SMTC Media (1)
            cph.RegisterCustomTrigger("Now Playing Changed", "geseki.media.nowPlaying", new[] { "Geseki Bridge", "Media" });

            // Bridge & OBS State (5)
            cph.RegisterCustomTrigger("Bridge Connected", "geseki.bridge.connected", new[] { "Geseki Bridge", "Bridge & OBS" });
            cph.RegisterCustomTrigger("Bridge Disconnected", "geseki.bridge.disconnected", new[] { "Geseki Bridge", "Bridge & OBS" });
            cph.RegisterCustomTrigger("TikTok Connection Changed", "geseki.bridge.tiktokState", new[] { "Geseki Bridge", "Bridge & OBS" });
            cph.RegisterCustomTrigger("OBS Theme Changed", "geseki.bridge.theme", new[] { "Geseki Bridge", "Bridge & OBS" });
            cph.RegisterCustomTrigger("GTA VI Palette Changed", "geseki.bridge.gtaviPalette", new[] { "Geseki Bridge", "Bridge & OBS" });

            // Catch-all raw event (1)
            cph.RegisterCustomTrigger("Any Event (Raw JSON)", "geseki.raw.any", new[] { "Geseki Bridge", "Raw" });

            cph.SetGlobalVar("gesekiDllVersion", ExtensionEntry.Version, false);
            cph.LogInfo("[Geseki Bridge] Registered 33 custom triggers (gesekibridge.dll v" + ExtensionEntry.Version + ").");
        }

        public static void AutoConnectClient(CphBridge cph)
        {
            try
            {
                int foundIdx = -1;
                int existingCount = 0;

                string settingsPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "data", "settings.json");
                if (File.Exists(settingsPath))
                {
                    string json = File.ReadAllText(settingsPath);
                    JObject root = JObject.Parse(json);
                    JArray conns = root["websockets"]?["connections"] as JArray;
                    if (conns != null)
                    {
                        existingCount = conns.Count;
                        for (int i = 0; i < conns.Count; i++)
                        {
                            JObject c = conns[i] as JObject;
                            if (c == null) continue;
                            string id = c["id"]?.ToString() ?? "";
                            string name = c["name"]?.ToString() ?? "";
                            string endpoint = c["endpoint"]?.ToString() ?? "";
                            if (id.Equals(GesekiWsClientId, StringComparison.OrdinalIgnoreCase) ||
                                name.Equals("Geseki Bridge", StringComparison.OrdinalIgnoreCase) ||
                                endpoint.IndexOf(":47800", StringComparison.OrdinalIgnoreCase) >= 0)
                            {
                                foundIdx = i;
                                break;
                            }
                        }
                    }
                }

                // Right after a fresh Import, Streamer.bot appends the new WebSocket Client in memory
                // before its periodic auto-save flushes data\settings.json, so fallback to existingCount.
                int targetIdx = foundIdx >= 0 ? foundIdx : existingCount;

                if (!cph.WebsocketIsConnected(targetIdx))
                {
                    cph.WebsocketConnect(targetIdx);
                    cph.LogInfo("[Geseki Bridge] Auto-connected WebSocket Client (index " + targetIdx + ").");
                }
            }
            catch (Exception ex)
            {
                cph.LogWarn("[Geseki Bridge] Auto-connect check skipped: " + ex.Message);
            }
        }
    }
}
