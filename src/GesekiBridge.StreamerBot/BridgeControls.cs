using System;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace GesekiBridge.StreamerBot
{
    internal static class BridgeControls
    {
        public static bool SendVendorRequest(CphBridge cph)
        {
            string requestType;
            string payloadJson;
            cph.TryGetArg("vendorRequest", out requestType);
            cph.TryGetArg("vendorPayload", out payloadJson);

            int obsConn = 0;
            string connStr;
            if (cph.TryGetArg("obsConnection", out connStr))
            {
                int.TryParse(connStr, out obsConn);
            }

            if (string.IsNullOrWhiteSpace(requestType))
            {
                cph.LogWarn("[Geseki Bridge] Missing %vendorRequest% argument.");
                return false;
            }

            JObject reqData = new JObject();
            if (!string.IsNullOrWhiteSpace(payloadJson))
            {
                try
                {
                    reqData = JObject.Parse(payloadJson);
                }
                catch (Exception ex)
                {
                    cph.LogWarn("[Geseki Bridge] Invalid %vendorPayload% JSON: " + ex.Message);
                    return false;
                }
            }

            JObject wrapper = new JObject
            {
                ["vendorName"] = "geseki-bridge",
                ["requestType"] = requestType.Trim(),
                ["requestData"] = reqData
            };

            string response = cph.ObsSendRaw("CallVendorRequest", wrapper.ToString(Formatting.None), obsConn);
            cph.SetArgument("vendorResponse", response ?? "");
            cph.LogInfo("[Geseki Bridge] Vendor request '" + requestType.Trim() + "' sent.");
            return true;
        }
    }
}
