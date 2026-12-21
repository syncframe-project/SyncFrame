<p align="center">
  <img src="app/assets/logo.png" width="132" alt="SyncFrame Logo" />
</p>

<h1 align="center">SyncFrame v1.0.0</h1>

<p align="center">
  <strong>Zero-Install, Zero-Footprint Android ↔ Windows Companion Suite</strong><br/>
  Desktop Mode (DeX-style) • Dynamic Bar • 3-Mode Pro Audio Hub • Async Two-Way File Explorer • Mirror & Sync
</p>

<p align="center">
  <img src="https://img.shields.io/badge/Release-v1.0.0-2563EB" alt="Release v1.0.0" />
  <img src="https://img.shields.io/badge/Windows-10%20%2F%2011-0078D6?logo=windows" alt="Windows 10/11" />
  <img src="https://img.shields.io/badge/PowerShell-5.1%20WPF-5391FE" alt="PowerShell 5.1 WPF" />
  <img src="https://img.shields.io/badge/Android-10%20to%2017%20(ADB%20%2B%20scrcpy)-3DDC84?logo=android" alt="Android" />
  <img src="https://img.shields.io/badge/License-MIT-blue.svg" alt="MIT License" />
</p>

---

## 📁 Clean Single-Entry Folder Structure

```text
SyncFrame/
├── SyncFrame.vbs              # Silent launcher (or run Build-SyncFrame-EXE.bat to build SyncFrame.exe!)
├── Build-SyncFrame-EXE.bat    # Optional 1-click native SyncFrame.exe builder with embedded icon
├── README.md
├── LICENSE
└── app/                       # All internal scripts, assets, config, logs & dev tools stay cleanly tucked here
    ├── SyncFrame.bat
    ├── bin/                   # Drop official adb.exe & scrcpy.exe here (or in root / Windows PATH)
    ├── assets/                # logo.png & SyncFrame.ico
    └── dev/                   # Build.ps1, Build-Exe.ps1, Split-Modules.ps1, Run-SyncFrameTests.ps1, Verify-Release.ps1
```

---

## ✨ Highlights

* **Zero-Footprint & Phone Safety Guarantee:** Never mutates global Android system settings (`enable_freeform_support`, `lineagesettings`, `wm density`, `show_ime_with_hard_keyboard`, or your phone's wallpaper/lock screen). Everything cleans up automatically on exit.
* **Silent Zero-CMD Architecture:** Launches silently via `SyncFrame.vbs` (or native `SyncFrame.exe`) + `DetachConsole()` with zero CMD window flashes.
* **1-Click Automatic USB Setup Wizard:** Plug in your USB cable, pick your preferred TCP port (default `5555`), click **Auto-Setup Over USB Cable**, and SyncFrame detects your device, reads its Wi-Fi IP, enables wireless ADB on your custom port, connects wirelessly, and verifies compatibility automatically.
* **4 Integrated Modes:**
  1. **Desktop Mode (scrcpy Virtual Display):** DeX-style desktop with a floating **Dynamic Bar** (live mini music player, synced bilingual lyrics pill, notification morphing, scroll-wheel volume HUD, direct resolution/DPI selector, 1-click screenshot-to-clipboard, MKV screen recording, and Windows-only glass aura frame).
  2. **Pro Audio Hub (3 Harmonic Views):** Seamlessly switch between **Compact Capsule** (Dynamic-Bar mini pill with scroll-wheel Volume HUD & thin progress bar), **Cover Card** (minimal square artwork with hover controls, floating Volume HUD & thin progress bar), and **Pro Player** (always-visible codec/bitrate/sample-rate/bit-depth specs, interactive seek bar + `±10s`, `Up Next` up to 10 tracks with async album covers, persistent Session Playlist, **Phone Stream** vs **PC Direct Cache**, and **External DAC Player Picker** with Always/Once selection).
  3. **Sync Mode & Async Two-Way File Explorer:** Real-time byte-level progress (`0–100%` + `MB/s`), cancellable queues, and zero-lag Phone → PC drag-and-drop powered by `IDataObjectAsyncCapability` + direct ADB TCP `sync:RECV` with an 8 MB ring buffer.
  4. **Mirror Mode:** Full screen + audio + quick Persian/Unicode typer + side dock + MKV screen recorder.
* **Two Native Themes:** **Frosty Glass** (DWM BlurBehind preserved during 60 FPS hardware drag) and **Material 3 Expressive** (supports syncing your phone's Monet seed color).
* **Bilingual UI:** Defaults to **English (LTR)** on first launch, with instant 1-click **Persian / فارسی (RTL)** switching.

---

## 📦 Prerequisites (Not Bundled)

SyncFrame does **not** redistribute third-party binaries. Download the official **[scrcpy](https://github.com/Genymobile/scrcpy/releases)** release (which includes `adb.exe` and `scrcpy.exe`) and place its files in **`app\bin\`** (or the root folder / system `PATH`).

---

## 🚀 Quick Start

1. Extract `SyncFrame_v1.0.0.zip` anywhere on Windows 10/11.
2. Put `adb.exe` & `scrcpy.exe` (and their DLL/server files) inside **`app\bin\`**.
3. *(Optional)* Double-click **`Build-SyncFrame-EXE.bat`** once to compile a native **`SyncFrame.exe`** with the SyncFrame icon right in the root folder (uses Windows' built-in `.NET csc.exe`, zero external tools).
4. Double-click **`SyncFrame.exe`** (or **`SyncFrame.vbs`**) to launch silently!

### Verify Integrity & Run Automated Tests (30 Unit Tests)
```powershell
powershell -ExecutionPolicy Bypass -File .\app\dev\Verify-Release.ps1
```

---

## 🎧 Technical Notes on Audio & DAC Playback

* **Phone Stream Mode:** Streams device audio via `scrcpy` (Opus 48 kHz) with real-time metadata, cover art, and bilingual `.lrc` lyrics. Note that on Android 12–17, exact millisecond seeking over ADB is restricted by the OS (`cmd media_session` only dispatches skip/fast-forward steps on most ROMs), whereas **PC Direct Cache** gives exact millisecond seek and instant track switching.
* **PC Direct Cache Mode:** Pulls the untouched source file (FLAC, WAV, MP3, M4A, etc.) into `app\audio_cache\` and plays it locally on Windows with zero Opus re-encoding.
* **External DAC / WASAPI Exclusive:** Click **DAC Player** (right-click anytime to change) to open the untouched cached audio file in **foobar2000**, **MusicBee**, **AIMP**, **VLC**, **PotPlayer**, **MediaMonkey**, **Audacious**, or any custom `.exe` configured for WASAPI Exclusive / ASIO output.

---

## 🔒 Privacy & Transparency

* **100% Local & Offline:** Zero telemetry, zero analytics, zero internet requests.
* **Safe Masked Diagnostics:** Built-in `Export Safe Report` automatically masks IP addresses, MAC addresses, device serials, Windows usernames, and PC names.

## 📄 License

Released under the **MIT License** — see [`LICENSE`](LICENSE).
