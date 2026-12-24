# Changelog

## v0.2.0 (2026-12-24) — Lumina Frame Stable Release: True Contour Glass Lighting, Branded Lumina App Windows, 3-Feather Glass Wallpaper & Hybrid Next-Gen Architecture (195 Unit Tests)
### Major Highlights & Fixes in `v0.2.0`
- **True Optical Contour-Emission Glass Lighting (`LuminaGlassAtmosphere.cs`, `app/assets/dex_wp_*_mask.png`):**
  - Completely redesigned wallpaper lighting from the ground up — removed all rotated/fixed rectangles that caused diagonal edge cutoff artifacts.
  - Added exact **zero-border-bleed glass-line emission alpha masks** (`dex_wp_logo_mask.png`, `dex_wp_rose_mask.png`, `dex_wp_feather_mask.png`) so moving Primary + Complementary album-cover colors & a traveling specular catchlight **genuinely radiate out of the exact glass contours** of each wallpaper, fading seamlessly to pure obsidian at every border!
- **Minimalist 3-Feather Blown-Glass Wallpaper Redesign (`app/assets/dex_wp_feather.jpg`):**
  - Replaced with a studio-grade sculptural composition of 3 floating blown-glass feathers (foreground hero plume + 2 depth-of-field bokeh companion feathers) harmonizing with the SyncFrame Glass Logo and Crystal Rose wallpapers.
- **SyncFrame Icon & Lumina Dark Window Chrome on ALL Android App Windows (`Win32Native.cs`, `AppHandoffService.cs`, `ScrcpySessionManager.cs`):**
  - Every opened DeX app window and Mirror window now automatically replaces the generic green Android SDL icon with **`SyncFrame.ico`** and applies **Windows 11/10 Lumina Dark Obsidian Titlebar + Rounded Corners + Live Music-Synced Accent Border**!
- **Toggle-to-Close File Explorer & Audio Studio (`DexWorkspaceWindow.cs`):**
  - Clicking File Explorer or Audio Studio in DeX opens the floating window once and clicking again cleanly closes it (zero duplicate windows).
- **First-Click Cold-Start Play Fix in DeX (`DexWorkspaceWindow.cs`):**
  - Clicking Play in DeX when no media session is active yet now auto-wakes the user's preferred (or first installed) phone music app and starts playback on the very first click.
- **Lean, Themed Android AppWidget Bridge (`WidgetHostBridge.kt`):**
  - Removed redundant code, wrapped `AppWidgetHostView` inflation in a `ContextThemeWrapper` (prevents `InflateException` on Material3 widgets inside a Service), routed all outgoing frames via FIFO `sendExecutor`, and reports explicit bind/overlay diagnostics.
- **Stage 3 Core Protocol (`WorkspaceStateSnapshot.cs`, `SyncFrameCoreBridge.cs`) & Stage 4 Hybrid C# + WebView2 Pilot (`next-gen/lumina-webview/`):**
  - Clean UI-agnostic JSON protocol + 60 FPS GPU `backdrop-filter` WebView2 pilot ready alongside the production native WPF app.
- **195 Compiled C# Unit Tests Passing (`195 Passed, 0 Failed`).**

## v0.1.1 (2026-12-23) — Lumina Frame DeX, SyncFrame Link Companion & Chromatic Sync
- 3-Capsule Floating DeX Dock, 14 Built-in Widgets, Android-Style Grid App Drawer, Live Phone SeekBar & Direct Lyric-Tap Seek, WASAPI PC Volume Scroll, Safe Disconnect & 0% Idle Battery Auto-Sleep, Node 24 GitHub Actions APK builder.

## v0.1.0 (2026-12-23) — Initial Public Release
- Native C# WPF Zero-VS Core, Instant Zero-Battery Two-Way Clipboard Tunnel, Mirror, Webcam, Sync & Pro Audio Studio.
