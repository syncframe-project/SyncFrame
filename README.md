<p align="center">
  <img src="app/assets/logo.png" width="132" alt="SyncFrame Logo" />
</p>

<h1 align="center">SyncFrame v1.0.4</h1>

<p align="center">
  <strong>Zero-Install, Zero-Footprint Android ↔ Windows Companion Suite</strong><br/>
  Desktop Mode (DeX-style) • Dynamic Bar • 3-Column Pro Audio Studio • Multi-Playlist & Dynamic Cover Theme • Mirror & Sync
</p>

<p align="center">
  <img src="https://img.shields.io/badge/Release-v1.0.4-2563EB" alt="Release v1.0.4" />
  <img src="https://img.shields.io/badge/Windows-10%20%2F%2011-0078D6?logo=windows" alt="Windows 10/11" />
  <img src="https://img.shields.io/badge/PowerShell-5.1%20WPF-5391FE" alt="PowerShell 5.1 WPF" />
  <img src="https://img.shields.io/badge/Android-10%20to%2017%20(ADB%20%2B%20scrcpy)-3DDC84?logo=android" alt="Android" />
  <img src="https://img.shields.io/badge/License-MIT-blue.svg" alt="MIT License" />
</p>

---

## 📁 Clean Single-Entry Folder Structure

```text
SyncFrame/
├── SyncFrame.exe              # Silent native launcher (or SyncFrame.vbs / Build-SyncFrame-EXE.bat)
├── README.md
├── LICENSE
└── app/                       # All internal scripts, assets, config, logs & dev tools
    ├── SyncFrame.bat
    ├── bin/                   # Official adb.exe & scrcpy.exe (or in root / Windows PATH)
    ├── assets/                # logo.png & SyncFrame.ico
    └── dev/                   # Build.ps1, Build-Exe.ps1, Split-Modules.ps1, Run-SyncFrameTests.ps1, Verify-Release.ps1
```

---

## ⚠️ Important Notice for HyperOS / MIUI Users (Xiaomi / Redmi / POCO)

If **touch/keyboard input does not work in Mirror Mode** or **Desktop Mode stays blank**:

1. Open **Settings → Additional Settings → Developer Options** on your phone.
2. Enable **both** toggles:
   * ✅ **USB debugging**
   * ✅ **USB debugging (Security settings)** *(required by HyperOS/MIUI to allow mouse & keyboard control over ADB)*
3. If your ROM rejects H.265 on Virtual Displays, SyncFrame `v1.0.4` automatically falls back to **Safe H.264 / 720p** (or disable **H.265** in **⚙ Settings**).

---

## ✨ What's New in v1.0.4

* **3-Column Pro Audio Studio (Both Side Panels Collapsible):**
  * **Edge-to-Edge Faded Hero Cover:** Full-bleed artwork with smooth gradient fade, overlaid title/artist/bitrate badge, and **scroll-over-cover floating Volume HUD**.
  * **Auto-Centered Interactive Synced Lyrics:** Active bilingual line stays dead-center; scroll manually anytime and it smoothly recenters after 4.5 seconds. Click any line to jump straight to it (with explicit confirmation before switching from Phone Remote to PC Engine).
  * **Collapsible Left Library + Multi-Playlist + Fixed Folders:** Toggle Left Library (`📁`) and Right Lyrics independently, browse **All Music**, **Folders** (with direct filesystem fallback + **▶ Play Folder** & **+♥ Add Folder to Playlist**), and manage **multiple named Windows Playlists**.
  * **Dynamic Album-Cover Theme Sync:** Optional toggle in **⚙ Settings** adapts Audio Studio colors live to the current album cover.
  * **Ultra-Slim Capsule Compact Player:** True pill profile with a 2.5px glowing rim progress bar along the bottom edge.
* **Dedicated Settings Window & Clean Mode Switcher Menus:** Settings now opens in a centered scrollable window (zero off-screen clipping), and Sync/Audio headers use a compact **`☰` Mode Switcher dropdown** so controls never collide with window titles.
* **Multi-Category Quick Bug Reporter (`🐞`):** Available in **Desktop**, **Mirror**, **Audio Studio**, and **Sync** — pick multiple categories and copy your report with fully masked live diagnostics in 1 click.
* **HyperOS / MIUI Protection & 3x–5x Faster Startup:** Smart ADB caching, non-blocking startup, read-only HyperOS `persist.security.adbinput` detection, and 3-stage Desktop H.264/720p rescue.

---

## 🚀 Quick Start

1. Download **`SyncFrame_v1.0.4`** from [Releases](../../releases) and extract it anywhere on Windows 10/11.
2. Place official `adb.exe` & `scrcpy.exe` from [Genymobile/scrcpy](https://github.com/Genymobile/scrcpy/releases) inside **`app\bin\`** *(if using the Source-Only zip)*.
3. *(Optional)* Run **`Build-SyncFrame-EXE.bat`** once to compile **`SyncFrame.exe`** with the embedded SyncFrame icon.
4. Launch **`SyncFrame.exe`** (or **`SyncFrame.vbs`**).

### Verify Integrity & Run Automated Tests (48 Unit Tests)
```powershell
powershell -ExecutionPolicy Bypass -File .\app\dev\Verify-Release.ps1
```

## 📄 License

Released under the **MIT License** — see [`LICENSE`](LICENSE).
