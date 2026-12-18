using System;

namespace GesekiBridge.StreamerBot
{
    /// <summary>
    /// Handles outbound YouTube LIVE chat and moderation requests invoked by Geseki Bridge
    /// via Streamer.bot's DoAction against "[Geseki] YouTube Bridge".
    /// </summary>
    internal static class YouTubeBridge
    {
        private const int MaxChatLength = 200;
        private const int DefaultTimeoutSec = 300;
        private const int MaxTimeoutSec = 86400;

        public static bool Execute(CphBridge cph)
        {
            if (cph == null) return false;

            string mode;
            if (!cph.TryGetArg("mode", out mode) || string.IsNullOrWhiteSpace(mode))
                mode = "chat";
            mode = mode.Trim().ToLowerInvariant();

            string broadcastId;
            cph.TryGetArg("broadcastId", out broadcastId);

            if (mode == "reset_first_words" || mode == "resetfirstwords")
            {
                bool ok = cph.ResetFirstWords();
                if (ok)
                    cph.LogInfo("[Geseki Bridge][YouTube] Reset Streamer.bot First Words cache.");
                else
                    cph.LogWarn("[Geseki Bridge][YouTube] ResetFirstWords method unavailable.");
                return ok;
            }

            if (mode == "chat")
            {
                string message;
                if (!cph.TryGetArg("message", out message) || string.IsNullOrWhiteSpace(message))
                {
                    cph.LogWarn("[Geseki Bridge][YouTube] Ignoring empty chat message.");
                    return false;
                }
                message = message.Trim();
                if (message.Length > MaxChatLength)
                    message = message.Substring(0, MaxChatLength);

                string useBotStr;
                bool useBot = true;
                if (cph.TryGetArg("useBot", out useBotStr) &&
                    string.Equals(useBotStr?.Trim(), "false", StringComparison.OrdinalIgnoreCase))
                {
                    useBot = false;
                }

                bool ok = cph.SendYouTubeMessage(message, useBot, broadcastId);
                if (!ok)
                    cph.LogWarn("[Geseki Bridge][YouTube] Failed to send YouTube chat message.");
                return ok;
            }

            string userId;
            string username;
            cph.TryGetArg("userId", out userId);
            cph.TryGetArg("username", out username);
            if (string.IsNullOrWhiteSpace(userId) && string.IsNullOrWhiteSpace(username))
            {
                cph.LogWarn("[Geseki Bridge][YouTube] Moderation called without userId or username.");
                return false;
            }

            if (mode == "mute" || mode == "timeout")
            {
                string durStr;
                int dur = DefaultTimeoutSec;
                int parsed;
                if (cph.TryGetArg("duration", out durStr) && int.TryParse(durStr, out parsed) && parsed > 0)
                    dur = Math.Min(parsed, MaxTimeoutSec);

                bool ok = cph.YouTubeTimeoutUser(userId, username, dur, broadcastId);
                if (!ok)
                    cph.LogWarn("[Geseki Bridge][YouTube] Failed to timeout user.");
                return ok;
            }

            if (mode == "ban")
            {
                bool ok = cph.YouTubeBanUser(userId, username, broadcastId);
                if (!ok)
                    cph.LogWarn("[Geseki Bridge][YouTube] Failed to ban user.");
                return ok;
            }

            cph.LogWarn("[Geseki Bridge][YouTube] Unsupported mode: " + mode);
            return false;
        }
    }
}
