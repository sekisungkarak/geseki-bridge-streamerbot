# Geseki Bridge for Streamer.bot

Full **Streamer.bot** extension for [Geseki Bridge](https://github.com/sekisungkarak/geseki-bridge-plugin/releases), powered by a single compiled **`gesekibridge.dll`** library with **SHA-256 verified auto-update**.

Connects directly to the local Geseki Bridge WebSocket (`ws://127.0.0.1:47800/ws`) and exposes **33 native Custom Triggers** using the **exact sidecar variable names** (`%uniqueId%`, `%nickname%`, `%comment%`, `%giftName%`, `%diamondCount%`, `%provider%`, `%donator_name%`, etc.), **ready-to-use 2-way OBS control actions**, and the **`[Geseki] YouTube Bridge`** action for outbound YouTube LIVE chat, moderation, and First Chatter resets via Streamer.bot's official YouTube OAuth.

## Requirements

- **OBS Studio 31+** (Windows) with **Geseki Bridge** ([download](https://github.com/sekisungkarak/geseki-bridge-plugin/releases))
- **Streamer.bot (v1.0.x+)** ([download](https://streamer.bot/))
- **OBS WebSocket** connected in Streamer.bot (**Stream Apps -> OBS Studio**) for 2-way OBS control actions
- **YouTube Platform** linked + **WebSocket Server** enabled (`127.0.0.1:8080`) in Streamer.bot for YouTube LIVE integration (`[Geseki] YouTube Bridge`)

## Why DLL-Backed?

- **Import `.sb` once**: `geseki-bridge-streamerbot.sb` contains only lightweight portable C# loaders (no absolute DLL paths, no *Find Refs* required).
- **Zero-lock hot-reload**: loads `dlls\gesekibridge.dll` from memory (`Assembly.Load(byte[])`) so Windows never locks the file while Streamer.bot is running.
- **Easy updates**: run **`[Setup] Check & Update DLL`** (or let startup auto-update handle it) so new triggers, donation platforms, and fixes take effect immediately without re-importing `.sb`.
- **Cross-version safe**: no compile-time dependency on `Streamer.bot.Plugin.Interface.dll`, compatible across Streamer.bot v1.0.x+.

## Features

- **16 TikTok LIVE triggers**: Chat, Gift (All Updates), Gift (Streak Ended), Like, Follow, Share, Join (Member), Subscribe, Super Fan, Super Fan Join, Super Fan Box, Fan Club Upgrade, Treasure Box (Envelope), Emote (Sticker), Room Viewers, Room Event
- **2 Moderation triggers**: User Banned, User Muted (works with live TikTok moderation and Meme Ban Animation)
- **8 Indonesia Donation triggers**: Any Platform, Saweria, Trakteer, Sociabuzz, BagiBagi, SiBagi, Tako, TipTap
- **1 Media trigger**: Now Playing Changed (Windows SMTC, deduplicated)
- **5 Bridge & OBS triggers**: Bridge Connected, Bridge Disconnected, TikTok Connection Changed, OBS Theme Changed, GTA VI Palette Changed
- **1 Raw catch-all trigger**: Any Event (Raw JSON)
- **2-Way OBS Controls**: Trigger Meme Ban, Trigger Polaroid Snapshot, Paste Screenshot Clipboard, Switch GTA VI Scene, Reprint Last Receipt, Connect/Disconnect TikTok, and generic `CallVendorRequest`
- **YouTube Bridge Action (`[Geseki] YouTube Bridge`)**: Outbound YouTube LIVE chatbot messages (up to 200 chars), custom-duration timeout (`1-86400`s, default `300`s) and ban moderation, plus `reset_first_words` (First Chatter reset) using Streamer.bot's official YouTube OAuth (no Google cookies or manual API key required)
- **Built-in DLL Auto-Updater**: downloads `gesekibridge.dll` + `gesekibridge.dll.sha256` from GitHub Releases over strict HTTPS, verifies SHA-256, replaces atomically, and hot-reloads

## Quick Install

1. Install and run **OBS Studio 31+** with **Geseki Bridge** (`ws://127.0.0.1:47800/ws`).
2. *(Optional for offline/manual install)* Download [`gesekibridge.dll`](https://github.com/sekisungkarak/geseki-bridge-streamerbot/releases/latest/download/gesekibridge.dll) (or copy `dist/gesekibridge.dll`) into your Streamer.bot **`dlls\`** folder (`<Streamer.bot>\dlls\gesekibridge.dll`). If skipped, the `[Setup]` action automatically downloads and SHA-256 verifies `gesekibridge.dll` from GitHub Releases.
3. Copy the contents of [`geseki-bridge-streamerbot.sb`](./geseki-bridge-streamerbot.sb).
4. In **Streamer.bot**, click **Import**, paste the code, keep **Actions** and **Websocket Clients** included, and click **Import**.
5. Open **Servers/Clients -> Custom WebSocket Clients**, confirm **`Geseki Bridge`** (`ws://127.0.0.1:47800/ws`) has **Auto Connect on Startup** and **Reconnect on Disconnect** enabled and status **Open**.
6. *(For YouTube LIVE / `[Geseki] YouTube Bridge`)* Link **Platforms -> YouTube** and enable **Servers/Clients -> WebSocket Server** (default `127.0.0.1:8080`) in Streamer.bot.
7. Open **Actions**, search `Geseki` under **Triggers** (or right-click **Custom -> Geseki Bridge**), and pick any trigger.

## Updating the Extension

- **Automatic**: On Streamer.bot startup, `[Setup] Register Custom Triggers` checks GitHub Releases in the background and updates `dlls\gesekibridge.dll` automatically (set argument `%gesekiAutoUpdate% = "false"` to opt out).
- **Manual 1-Click**: Run the **`[Setup] Check & Update DLL`** action in Streamer.bot (set `%forceUpdate% = "true"` to force reinstall).
- **Offline Manual**: Download the latest [`gesekibridge.dll`](https://github.com/sekisungkarak/geseki-bridge-streamerbot/releases/latest/download/gesekibridge.dll) and drop it into `<Streamer.bot>\dlls\gesekibridge.dll` (active immediately on next event, no restart needed).
- **Upgrading from v0.1.x to v0.2.0**: Re-import `geseki-bridge-streamerbot.sb` once so the new **`[Geseki] YouTube Bridge`** action is added to your Streamer.bot actions list.

## Custom Triggers (33 Total)

Available under **Triggers -> Custom -> Geseki Bridge**:

| Category | Triggers | Key Variables |
| --- | --- | --- |
| **TikTok LIVE (16)** | Chat, Gift (All Updates), Gift (Streak Ended), Like, Follow, Share, Join (Member), Subscribe, Super Fan, Super Fan Join, Super Fan Box, Fan Club Upgrade, Treasure Box (Envelope), Emote (Sticker), Room Viewers, Room Event | `%uniqueId%`, `%nickname%`, `%comment%`, `%giftName%`, `%repeatCount%`, `%totalDiamonds%`, `%likeCount%`, `%viewerCount%`, `%profilePictureUrl%` |
| **Moderation (2)** | User Banned, User Muted | `%uniqueId%`, `%nickname%`, `%moderator%`, `%reason%`, `%duration%` |
| **Indonesia Donations (8)** | Any Platform, Saweria, Trakteer, Sociabuzz, BagiBagi, SiBagi, Tako, TipTap | `%provider%`, `%donator_name%`, `%amount%`, `%formatted_amount%`, `%message%` |
| **Media & OBS (7)** | Now Playing Changed, Bridge Connected, Bridge Disconnected, TikTok Connection Changed, OBS Theme Changed, GTA VI Palette Changed, Any Event (Raw JSON) | `%Title%`, `%Artist%`, `%isPlaying%`, `%connected%`, `%state%`, `%name%`, `%accent%`, `%rawJson%` |

## Global Variables

Updated automatically in real time for any Streamer.bot action or Stream Deck button:

- **Bridge & Extension**: `bridgeConnected`, `bridgeVersion`, `licensed`, `gesekiDllVersion`, `gesekiDllLatestVersion`, `gesekiDllUpdateStatus`
- **TikTok & OBS**: `tiktokState`, `tiktokUsername`, `obsStreaming`, `viewerCount`, `totalLikes`
- **Media & Theme**: `songTitle`, `songArtist`, `songState`, `themeSlug`, `themeName`, `themeAccent`

## OBS Control Actions

Included under the **Geseki Bridge - Controls** group (requires OBS WebSocket connected under **Stream Apps -> OBS Studio**):

- **`[Control] Trigger Meme Ban`** - Plays a Meme Ban or Mute overlay in OBS (`action`, `preset`, `username`).
- **`[Control] Trigger Polaroid Snapshot`** - Starts the Polaroid Snapshot countdown and photo overlay in OBS (`user`, `username`, `gift`).
- **`[Control] Paste Screenshot Clipboard`** - Pastes the latest clipboard screenshot into the active OBS scene (**Free**).
- **`[Control] Switch GTA VI Scene`** - Switches between `starting`, `brb`, `ending`, or `gameplay`.
- **`[Control] Reprint Last Receipt`** - Reprints the last Printer Job Done receipt.
- **`[Control] Connect TikTok`** / **`[Control] Disconnect TikTok`** - Connects or disconnects the TikTok LIVE room.
- **`[Control] Send Vendor Request`** - Calls any Geseki Bridge vendor request using `%vendorRequest%` and optional `%vendorPayload%` (stores reply in `%vendorResponse%`).

## YouTube Bridge (v0.2.0)

The **`[Geseki] YouTube Bridge`** action under the **Geseki Bridge** group is called automatically by Geseki Bridge over Streamer.bot's **WebSocket Server** (`DoAction`), using Streamer.bot's official YouTube OAuth:

| `mode` | Arguments | Behavior |
| --- | --- | --- |
| `chat` *(default)* | `message`, optional `useBot` (`true`/`false`), `broadcastId` | Sends a YouTube LIVE chat message (trimmed to max 200 chars). |
| `mute` / `timeout` | `userId` or `username`, optional `duration` (`1-86400`s, default `300`s), `broadcastId` | Times out a YouTube viewer (used by Meme Ban Quick Moderation, Thanos Snap, and chat commands). |
| `ban` | `userId` or `username`, optional `broadcastId` | Permanently hides a viewer on your YouTube channel. |
| `reset_first_words` | *(none)* | Calls `CPH.ResetFirstWords()` to clear Streamer.bot's First Words cache (used by Dynamic Island Alert's **Reset First Chatter** button; resets across all platforms). |

> **Note:** **Unmute** and **Unban** remain TikTok-only because Streamer.bot v1.0.x does not expose YouTube untimeout/unban APIs.

## Repository Structure

```text
src/
  GesekiBridge.StreamerBot/
    gesekibridge.csproj       .NET Framework 4.7.2 library project -> gesekibridge.dll
    ExtensionEntry.cs         Stable static entry points called by the .sb loader
    CphBridge.cs              Version-independent cached-delegate bridge to CPH
    TriggerRegistry.cs        Registers 33 Custom Triggers & auto-connects WS client
    EventRouter.cs            Forwards exact sidecar JSON fields to Custom Triggers
    BridgeControls.cs         Generic obs-websocket v5 CallVendorRequest helper
    YouTubeBridge.cs          Outbound YouTube chat, timeout/ban, and First Words reset
    DllUpdater.cs             Strict-HTTPS + SHA-256 verified auto-updater
  Loader/
    BootstrapLoader.cs        Thin loader with first-install DLL bootstrapper
    RuntimeLoader.cs          Ultra-light cached hot-reload loader for events/controls
tools/
  build-dll.mjs               Builds dist/gesekibridge.dll + dist/gesekibridge.dll.sha256
  build-sb.mjs                Deterministic generator for geseki-bridge-streamerbot.sb
dist/
  gesekibridge.dll            Compiled Streamer.bot extension DLL
  gesekibridge.dll.sha256     SHA-256 checksum for verified auto-updates
geseki-bridge-streamerbot.sb  One-time Streamer.bot import package
```

## Building Locally

Requires Node.js 18+ and either **.NET SDK 8+** or **Windows VS 2022 BuildTools / .NET Framework `csc.exe`**:

```bash
node tools/build-dll.mjs
node tools/build-sb.mjs
```

## Full Documentation

See the full trigger, variable, and 2-way action reference at:
`https://sekisungkarak.web.id/geseki-bridge-streamerbot/docs/`
