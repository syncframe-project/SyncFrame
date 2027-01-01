# SyncFrame v1.0.0 — Native Android-to-Windows Continuity, DeX & Audiophile Suite

**SyncFrame v1.0.0** is a native **C++20 + Qt 6 (Direct3D 11 RHI) + FFmpeg + Kotlin/Compose** Android-to-Windows desktop integration suite built with **zero `adb.exe`**, **zero `scrcpy.exe`**, and **zero `vc_redist` dependencies**.

## Core Highlights

- **Native Async Multiplexed Transport (No `adb.exe`):** Direct **WinUSB**, Wi-Fi ADB, and **OpenSSL TLS 1.3** with a concurrent non-blocking packet demultiplexer — stream multi-window DeX video, live phone audio, shell actions, and file transfers simultaneously over one connection.
- **End-to-End Encrypted Companion Bridge (`E2E AES-256-GCM`):** Mutual **ECDH P-256 + HKDF-SHA256 + AES-256-GCM** with 6-digit SAS verification across Windows and **SyncFrame Link 1.0.0** (`port 53560`).
- **Phone-Safe Isolated Multi-Window DeX (No `scrcpy.exe`):** Launches up to 3 Android apps simultaneously on isolated virtual monitors (`displayId > 0`) with dynamic DPI resizing, 50/50 window snapping, and automatic Recent Apps cleanup — **never mutating `wm size`, `wm density`, or soft keyboard settings on the phone's physical Display 0**.
- **Lumina UI — Frosty Glass & Material 3 Expressive:** Unified optical Frosty Glass (`frosty_shell.frag` + dual-pass Gaussian blur) and opaque Material 3 Expressive across both Windows and Android, synchronized live with dynamic Monet album-cover colors and bundled **Vazirmatn** Persian typography.
- **Audiophile Bit-Perfect Audio Studio (`WASAPI Exclusive` — 0 MB PC Disk Cache):** Progressive in-RAM streaming directly from phone FLAC/WAV archives (starts in <200 ms with zero disk caching), local PC playback with embedded cover extraction, Playlists, Favorites, Live Phone System Audio (`48 kHz Stereo PCM`), Global Windows Media Hotkeys, and simultaneous dual-language English + Persian synced `.lrc` lyrics.
- **4K 60fps Raw Camera2 Webcam & Real MP4 Recording:** Direct Camera2 sensor streaming (`4K UHD / 1080p / 720p` at `60 / 30 / 24 FPS`), OBS Auto-Wake/Standby, real `libavformat` `.mp4` recording in both Mirror and Webcam modes, and native Win32 OLE 0 ms virtual file drag-out.
- **Complete Continuity Ecosystem:** Live Android desktop widgets (`WidgetHostBridge`), JSON Widget Plugins (`assets/plugins/widgets/`), Magic Mouse & Laser (`UDP 53555`), Quick Document Scan, native Android Share-to-PC, 2-way Windows Notification Center forwarding with inline quick reply, 60 s OTP auto-clear, 3-step First-Run Onboarding Wizard, and 1-tap in-place APK & Windows updates (`SHA-256` verified).

## Building from Source

### Windows Core (CMake + Qt 6.8+ + MSVC 2022 + FFmpeg LGPL + OpenSSL 3)
```powershell
cmake -B build -G Ninja -DCMAKE_BUILD_TYPE=Release -DFFMPEG_ROOT=third_party/ffmpeg
cmake --build build --parallel
ctest --test-dir build --output-on-failure
```

### Android Companion (`SyncFrame Link 1.0.0`)
```powershell
cd companion
.\gradlew.bat :app:assembleRelease
```

### Local Pre-Push Health Check
Double-click `Check-SyncFrame-Health.bat` (or run `powershell -File scripts/Check-Health.ps1`) before committing.

## Licensing & Trademark
SyncFrame is dual-licensed under **GNU AGPLv3 / Commercial License**. See `LICENSE`, `NOTICE`, and `TRADEMARK.md` for details.
