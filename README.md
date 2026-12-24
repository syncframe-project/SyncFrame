<p align="center">
  <img src="app/assets/logo.png" width="132" alt="SyncFrame Logo" />
</p>

<h1 align="center">SyncFrame v0.2.0 — Lumina Frame Stable Release</h1>

<p align="center">
  <strong>Android ↔ Windows Companion Suite — Lumina DeX Workspace with Optical Glass-Line Music Lighting, Branded Flex App Windows, Live Phone SeekBar & Pro Audio Studio</strong>
</p>

<p align="center">
  <img src="https://img.shields.io/badge/Version-v0.2.0-10B981" alt="v0.2.0" />
  <img src="https://img.shields.io/badge/Design-Lumina%20Frame-06B6D4" alt="Lumina Frame" />
  <img src="https://img.shields.io/badge/Core-Native%20C%23%20WPF%20%2B%20Kotlin%20Companion-512BD4" alt="C# WPF + Kotlin" />
  <img src="https://img.shields.io/badge/Tests-195%20Compiled%20Unit%20Tests-2563EB" alt="195 Tests" />
  <img src="https://img.shields.io/badge/License-MIT-blue.svg" alt="MIT" />
</p>

---

## ✨ What's Inside `v0.2.0`

* **True Optical Contour Glass Lighting + 3 Bespoke Dark-Glass Wallpapers:** Sculpted smoked-crystal **SyncFrame Logo** (default), **Crystal Rose Petals**, and **3-Feather Glass Plume** paired with exact contour emission masks — live album-cover colors flow directly inside and radiate out of the glass lines, fading cleanly to pure obsidian at every border.
* **Global Music-to-UI Chromatic Sync:** Extracts contrast-clamped Primary + Complementary colors from any playing track (FLAC/MP3, YouTube, Deezer, Spotify) and live-tints DeX capsules, Dynamic Island 7-bar spectrum, desktop widgets, open Android app window borders, and Pro Audio Studio simultaneously.
* **Lumina Branded Android App Windows (`--flex-display`):** Automatically replaces the generic Android icon with `SyncFrame.ico`, applies Lumina dark obsidian titlebars + live accent borders, auto-detects portrait-only mobile apps (`544px / 240 DPI`), and preserves crisp desktop density (`160 DPI` default, `120–240 DPI` selectable).
* **3-Capsule Morphing DeX Dock (Top or Bottom Auto-Reflow):** Left Apps/Tools capsule (toggle-to-close File Explorer & Audio Studio), Center Omnipotent Dynamic Island (Left water-droplet cover on notifications, mouse-wheel WASAPI PC volume, cold-start Play auto-wake, right in-place morphing active-app bubble), and Right System Tray.
* **`SyncFrame Link` Optional Android Companion (`companion/`):** Automated Node 24 GitHub Actions APK build — delivers 100% exact native app icons, live Phone SeekBar & Direct Lyric-Tap jump, YouTube/Deezer cover art, physical volume key PC-sync, Safe Disconnect & 0% idle battery Auto-Sleep.
* **Next-Gen Architecture Ready:** Stage 3 UI-agnostic JSON protocol (`SyncFrameCoreBridge`) + Stage 4 60 FPS GPU `backdrop-filter` WebView2 pilot in `next-gen/lumina-webview/`.

## 🚀 Build & Run (Zero Visual Studio Required)

1. **Windows App (`SyncFrame.exe`):** Double-click **`Build-SyncFrame.bat`** (compiles `SyncFrame.exe` + runs all **195 unit tests**).
2. **Release Checksums:** Run `dev\Verify-Release.ps1` to generate `SHA256SUMS.txt`.
3. **Optional Android Companion APK (via GitHub Actions):** Push to GitHub → **Actions** tab → **Build SyncFrame Link Companion APK** → download **`SyncFrameLink-APK`** → drop `SyncFrameLink.apk` into `app/bin/`.
