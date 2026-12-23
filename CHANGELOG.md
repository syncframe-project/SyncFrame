# Changelog

## v0.1.0 (2026-12-23) — Release Candidate: Zero-Battery Instant Clipboard Tunnel, DeX Auto-Hide & Notification Click-Launch, Audio 0dB Boost & Online Visualizer
### Release Highlights
- **Version Pinned to `v0.1.0`** across binaries, build scripts, and unit tests.
- **Zero-Battery, Instant (<10ms) Two-Way Clipboard Sync (`ClipboardSyncService.cs`, `Win32Native.cs`, `SyncHubWindow.cs`):**
  - Built a headless **control-only `scrcpy-server` clipboard tunnel** (`video=false audio=false control=true clipboard_autosync=true`) over Direct ADB TCP 5037 (`localabstract:scrcpy_<scid>`) paired with native Win32 **`AddClipboardFormatListener` (`WM_CLIPBOARDUPDATE`)**.
  - Works natively on Android 17 (POCO F5) with **0% polling, 0% video/audio battery drain**, instant PC → Phone & Phone → PC sync across ALL modes, and reliable manual Pull/Push buttons in Sync mode!
- **Eco Low-Battery Sync Mode + Full-Speed File Transfer (`SyncHubWindow.cs`, `AdbFileSyncService.cs`):**
  - Reduced idle Sync polling to `10s` and automatically pauses background polling during active file transfers (`IsAnyTransferActive` / `VirtualDragOutService.IsTransferActive`) so 100% of Wi-Fi throughput goes to transfers.
- **DeX Auto-Hide Dynamic Bar + Always-Visible Lyrics Capsule + Notification Click-Launch (`DesktopDynamicBar.cs`, `WindowsNotificationBridge.cs`):**
  - Dynamic Bar automatically hides when the mouse leaves and smoothly reveals when hovering toward the Top/Bottom DeX edge (with an optional Quick Settings toggle).
  - The floating **Lyrics Capsule (`_dexLyricWin`)** stays ALWAYS visible independently and glides smoothly below the bar on hover.
  - Clicking any phone notification in **Windows Notification Center** (`BalloonTipClicked`) immediately launches that app in a brand-new independent DeX window (`--no-audio`).
- **Audio Studio Polish (`AudioStudioWindow.cs`):**
  - **Heart (`♥`) Button** moved cleanly to the **top-left corner of the Cover**.
  - **First-Click Play Fixed in Phone Live Mode:** Automatically ensures/starts `scrcpy` audio stream on first Play click and uses explicit `cmd media_session dispatch play/pause` (`keyevent 126/127`) + wakes selected phone player if idle.
  - **Full-Loudness Streaming Volume (YouTube / Deezer / Spotify):** Automatically boosts phone media volume to 100% (`0dB`) while streaming exclusively to PC (phone speaker stays muted), upgrades opus bitrate to `256K`, lets Mouse-Wheel control phone volume in Phone Live mode, and restores original phone volume on exit!
  - **Simple Animated Equalizer Visualizer (Online Services Only):** Displays a sleek 9-bar animated theme-matched equalizer visualizer when an online streaming service has no cover art, keeping the standard fallback icon for local files.
- **90 Compiled C# Unit Tests Passing (`90 Passed, 0 Failed`).**
