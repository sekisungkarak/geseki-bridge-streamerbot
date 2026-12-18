#!/usr/bin/env node
import fs from 'node:fs';
import path from 'node:path';
import zlib from 'node:zlib';
import crypto from 'node:crypto';
import { fileURLToPath } from 'node:url';

const __dirname = path.dirname(fileURLToPath(import.meta.url));
const ROOT = path.resolve(__dirname, '..');
const LOADER_DIR = path.join(ROOT, 'src', 'Loader');
const OUT = path.join(ROOT, 'geseki-bridge-streamerbot.sb');
const CSPROJ = path.join(ROOT, 'src', 'GesekiBridge.StreamerBot', 'gesekibridge.csproj');

function readExtensionVersion() {
  const txt = fs.readFileSync(CSPROJ, 'utf8');
  const m = txt.match(/<Version>([^<]+)<\/Version>/);
  return m ? m[1].trim() : '0.1.0';
}

// Deterministic RFC-4122 v4-formatted UUIDs derived from a stable key so
// re-importing updates the same actions and WebSocket client cleanly.
function stableUuid(key) {
  const h = crypto.createHash('sha256').update('geseki-bridge-streamerbot:' + key).digest();
  h[6] = (h[6] & 0x0f) | 0x40;
  h[8] = (h[8] & 0x3f) | 0x80;
  const hex = h.subarray(0, 16).toString('hex');
  return `${hex.slice(0, 8)}-${hex.slice(8, 12)}-${hex.slice(12, 16)}-${hex.slice(16, 20)}-${hex.slice(20, 32)}`;
}

function renderLoader(templateFile, replacements) {
  let code = fs.readFileSync(path.join(LOADER_DIR, templateFile), 'utf8');
  for (const [k, v] of Object.entries(replacements)) {
    code = code.split(k).join(v);
  }
  return code.replace(/\r?\n/g, '\r\n');
}

function commentSubAction(key, index, text) {
  return {
    value: text,
    color: '',
    id: stableUuid(key),
    weight: 0.0,
    type: 1009,
    parentId: null,
    enabled: true,
    index,
  };
}

function setArgSubAction(key, index, variableName, value) {
  return {
    variableName,
    value,
    autoType: false,
    id: stableUuid(key),
    weight: 0.0,
    type: 123,
    parentId: null,
    enabled: true,
    index,
  };
}

function csharpSubAction(key, index, name, code, precompile = false) {
  return {
    name,
    description: null,
    references: [
      'C:\\Windows\\Microsoft.NET\\Framework64\\v4.0.30319\\mscorlib.dll',
    ],
    byteCode: Buffer.from(code, 'utf8').toString('base64'),
    precompile,
    delayStart: false,
    saveResultToVariable: false,
    saveToVariable: null,
    id: stableUuid(key),
    weight: 0.0,
    type: 99999,
    parentId: null,
    enabled: true,
    index,
  };
}

function makeAction({
  key,
  name,
  group,
  excludeFromHistory = false,
  concurrent = false,
  triggers = [],
  subActions = [],
}) {
  return {
    id: stableUuid('action:' + key),
    queue: '00000000-0000-0000-0000-000000000000',
    enabled: true,
    excludeFromHistory,
    excludeFromPending: false,
    name,
    group,
    alwaysRun: false,
    randomAction: false,
    concurrent,
    triggers,
    subActions,
    collapsedGroups: [],
  };
}

const extVersion = readExtensionVersion();

const registerLoaderCs = renderLoader('BootstrapLoader.cs', {
  __ENTRY_METHOD__: 'RegisterAndConnect',
  __RUN_INIT__: 'true',
});

const updateLoaderCs = renderLoader('BootstrapLoader.cs', {
  __ENTRY_METHOD__: 'CheckAndUpdate',
  __RUN_INIT__: 'false',
});

const eventRouterLoaderCs = renderLoader('RuntimeLoader.cs', {
  __ENTRY_METHOD__: 'RouteEvent',
});

const bridgeControlsLoaderCs = renderLoader('RuntimeLoader.cs', {
  __ENTRY_METHOD__: 'SendVendorRequest',
});

const youtubeBridgeLoaderCs = renderLoader('RuntimeLoader.cs', {
  __ENTRY_METHOD__: 'HandleYouTubeBridge',
});

const wsClientId = stableUuid('wsclient:geseki-bridge');
const registerActionId = stableUuid('action:register-triggers');

const controlPresets = [
  {
    key: 'ctrl-meme-ban',
    name: '[Control] Trigger Meme Ban',
    note: 'Triggers Meme Ban Animation in OBS (Pro). Change "action" to "ban" or "mute", "preset" to sparta/gatsby/fountain/etc., and replace "Viewer" with %uniqueId% when called from a TikTok trigger.',
    request: 'TriggerMemeBan',
    payload: '{"action":"ban","preset":"sparta","username":"Viewer"}',
  },
  {
    key: 'ctrl-polaroid',
    name: '[Control] Trigger Polaroid Snapshot',
    note: 'Triggers Polaroid Snapshot camera overlay in OBS (Pro). Replace "Viewer" / "Rose" with %nickname% / %giftName% when called from a TikTok trigger.',
    request: 'TriggerPolaroid',
    payload: '{"user":"Viewer","username":"viewer","gift":"Rose"}',
  },
  {
    key: 'ctrl-screenshot-paste',
    name: '[Control] Paste Screenshot Clipboard',
    note: 'Pastes the latest clipboard image straight into your active OBS scene via Screenshot to OBS (Free).',
    request: 'PasteScreenshotClipboard',
    payload: '{}',
  },
  {
    key: 'ctrl-gtavi-scene',
    name: '[Control] Switch GTA VI Scene',
    note: 'Switches GTA VI Scene Collection scene in OBS (Pro). Set "scene" to "starting", "brb", "ending", or "gameplay".',
    request: 'SwitchGtaViScene',
    payload: '{"scene":"starting"}',
  },
  {
    key: 'ctrl-printer-reprint',
    name: '[Control] Reprint Last Receipt',
    note: 'Reprints the last Printer Job Done receipt (Pro).',
    request: 'ReprintLastJob',
    payload: '{}',
  },
  {
    key: 'ctrl-tiktok-connect',
    name: '[Control] Connect TikTok',
    note: 'Connects Geseki Bridge to your configured TikTok LIVE room. Optionally pass {"username":"your_handle"} in payload.',
    request: 'ConnectTikTok',
    payload: '{}',
  },
  {
    key: 'ctrl-tiktok-disconnect',
    name: '[Control] Disconnect TikTok',
    note: 'Disconnects Geseki Bridge from TikTok LIVE.',
    request: 'DisconnectTikTok',
    payload: '{}',
  },
];

const actions = [
  makeAction({
    key: 'register-triggers',
    name: '[Setup] Register Custom Triggers',
    group: 'Geseki Bridge',
    excludeFromHistory: false,
    concurrent: false,
    triggers: [
      {
        id: stableUuid('trigger:register:app-started'),
        type: 706, // Core -> Application Started
        enabled: true,
        exclusions: [],
      },
    ],
    subActions: [
      commentSubAction(
        'sa:register:comment',
        0,
        'Loads dlls\\gesekibridge.dll (auto-downloads & SHA-256 verifies if missing), registers all 33 Geseki Bridge custom triggers, auto-connects the WebSocket Client, and checks for DLL updates in the background.'
      ),
      csharpSubAction('sa:register:code', 1, 'Load & Register Geseki Bridge DLL', registerLoaderCs, true),
    ],
  }),

  makeAction({
    key: 'update-dll',
    name: '[Setup] Check & Update DLL',
    group: 'Geseki Bridge',
    excludeFromHistory: false,
    concurrent: false,
    triggers: [],
    subActions: [
      commentSubAction(
        'sa:update-dll:comment',
        0,
        'Checks GitHub Releases for a newer gesekibridge.dll, verifies its SHA-256 checksum, replaces dlls\\gesekibridge.dll without restarting Streamer.bot, and hot-reloads triggers. Set %forceUpdate% = "true" to reinstall.'
      ),
      csharpSubAction('sa:update-dll:code', 1, 'Check & Update gesekibridge.dll', updateLoaderCs, false),
    ],
  }),

  makeAction({
    key: 'event-router',
    name: '[Core] Event Router',
    group: 'Geseki Bridge',
    excludeFromHistory: true,
    concurrent: true,
    triggers: [
      {
        clientId: wsClientId,
        id: stableUuid('trigger:router:ws-message'),
        type: 805, // WebSocket Client Message
        enabled: true,
        exclusions: [],
      },
      {
        clientId: wsClientId,
        id: stableUuid('trigger:router:ws-closed'),
        type: 804, // WebSocket Client Closed
        enabled: true,
        exclusions: [],
      },
    ],
    subActions: [
      commentSubAction(
        'sa:router:comment',
        0,
        'Delegates every JSON event from ws://127.0.0.1:47800/ws to dlls\\gesekibridge.dll (automatically hot-reloads when the DLL is updated).'
      ),
      csharpSubAction('sa:router:code', 1, 'Geseki Bridge Event Router (DLL)', eventRouterLoaderCs, true),
    ],
  }),

  makeAction({
    key: 'youtube-bridge',
    name: '[Geseki] YouTube Bridge',
    group: 'Geseki Bridge',
    excludeFromHistory: true,
    concurrent: true,
    triggers: [],
    subActions: [
      commentSubAction(
        'sa:youtube-bridge:comment',
        0,
        'Invoked by Geseki Bridge over Streamer.bot WebSocket Server (DoAction) to send YouTube LIVE chat messages and run timeout/ban moderation via Streamer.bot official OAuth.'
      ),
      csharpSubAction('sa:youtube-bridge:code', 1, 'Geseki YouTube Bridge (DLL)', youtubeBridgeLoaderCs, true),
    ],
  }),

  makeAction({
    key: 'ctrl-generic',
    name: '[Control] Send Vendor Request',
    group: 'Geseki Bridge - Controls',
    excludeFromHistory: false,
    concurrent: true,
    triggers: [],
    subActions: [
      commentSubAction(
        'sa:ctrl-generic:comment',
        0,
        'Generic 2-way helper for any Geseki Bridge obs-websocket vendor request via dlls\\gesekibridge.dll. Set %vendorRequest% and optional %vendorPayload% before running.'
      ),
      csharpSubAction('sa:ctrl-generic:code', 1, 'Call Geseki Bridge Vendor API (DLL)', bridgeControlsLoaderCs, false),
    ],
  }),

  ...controlPresets.map((p) =>
    makeAction({
      key: p.key,
      name: p.name,
      group: 'Geseki Bridge - Controls',
      excludeFromHistory: false,
      concurrent: true,
      triggers: [],
      subActions: [
        commentSubAction(`sa:${p.key}:comment`, 0, p.note),
        setArgSubAction(`sa:${p.key}:req`, 1, 'vendorRequest', p.request),
        setArgSubAction(`sa:${p.key}:payload`, 2, 'vendorPayload', p.payload),
        csharpSubAction(`sa:${p.key}:code`, 3, `Call ${p.request} (DLL)`, bridgeControlsLoaderCs, false),
      ],
    })
  ),
];

const exportPayload = {
  meta: {
    name: 'Geseki Bridge Extension',
    author: 'Sekisungkarak',
    version: extVersion,
    description:
      'DLL-backed Geseki Bridge extension (dlls\\gesekibridge.dll) with 33 custom triggers, 2-way OBS controls, YouTube Bridge outbound chat/moderation, and SHA-256 verified auto-update for Streamer.bot.',
    autoRunAction: registerActionId,
    minimumVersion: null,
  },
  data: {
    actions,
    queues: [],
    commands: [],
    websocketServers: [],
    websocketClients: [
      {
        id: wsClientId,
        name: 'Geseki Bridge',
        endpoint: 'ws://127.0.0.1:47800/ws',
        tlsProtocols: 0,
        autoConnect: true,
        reconnectOnDisconnect: true,
        retryInterval: 5,
        enableCompression: false,
        messageQueue: false,
      },
    ],
    timers: [],
  },
  version: 24,
  exportedFrom: '1.0.7',
  minimumVersion: '1.0.0-alpha.1',
};

const jsonStr = JSON.stringify(exportPayload);
const gz = zlib.gzipSync(Buffer.from(jsonStr, 'utf8'), { level: 9 });
const sbBuf = Buffer.concat([Buffer.from('SBAE', 'ascii'), gz]);
const sbBase64 = sbBuf.toString('base64');

fs.writeFileSync(OUT, sbBase64, 'utf8');
console.log(
  `Built ${path.basename(OUT)} (v${extVersion}): ${sbBase64.length} chars (${actions.length} actions, ${exportPayload.data.websocketClients.length} WebSocket client, JSON ${jsonStr.length} bytes)`
);
