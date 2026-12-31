# SyncFrame 2.0 — Master Roadmap (C++20 + Qt 6 QML/RHI + FFmpeg + Kotlin/Compose)

This document is the permanent architectural contract for **SyncFrame 2.0**.
**Core Engineering Rule:** Every phase is independent, tested on real hardware, and verified against strict exit criteria before advancing to the next phase.

---

## Core Architecture & Design Pillars
- **Windows Desktop Core:** `C++20` + `Qt 6 (Qt Quick / QML + RHI on Direct3D 11/12)` + `FFmpeg (D3D11VA Zero-Copy)` + `WASAPI` (Clean root `SyncFrame.exe` launcher + `runtime/` isolated DLLs, zero `vc_redist.x64.exe` bloat, zero `.NET` / `WebView2` / `Electron`).
- **Android Companion & Daemon:** `Kotlin + Jetpack Compose` (`SyncFrame Link 2.0`) + Custom `syncframe-daemon.dex` (`UID 2000`, Apache-2.0 lineage, Shizuku support).
- **Design Language (`Lumina Frame 2.0`):** Dual live-switchable visual modes — **Liquid / Frosty Glass** (GPU optical refraction & blur) and **Material 3 Expressive**, driven globally by **Monet Dual-Tone Chromatic Sync** (65°–115° harmonic separation).
- **Motion Language (`Lumina Motion 2.0 — Fluid Crystal Physics`):**
  1. **Zero Pop-In:** No sheet, menu, tooltip, or window ever appears abruptly — every surface emerges smoothly with spring scale, opacity, and dynamic blur.
  2. **Anchor Container Morph:** Menus and sheets grow organically out of their taskbar / Dynamic Bar anchor capsule and retract seamlessly back into it.
  3. **Dual-Spring Physics:** *Spatial Jelly Spring* (controlled elastic overshoot for buttons, sheets, and sliding pills) + *Optical Smooth Spring* (zero-bounce easing for colors, opacity, and blur).
  4. **Tactile Jelly Micro-Interactions:** Squash-and-stretch button press, corner-radius morph, cursor-tracking Reveal Highlight, elastic Sliding Pill toggles, and 18ms Staggered Cascade entry.
  5. **100% Interruptible + Reduce Motion Toggle:** Clicking mid-animation reverses smoothly with preserved momentum; instant accessibility toggle in Settings.

---

## Phase Breakdown (Phases 0 – 7)

### Phase 0 — `Lumina Frame 2.0`, `Lumina Motion 2.0`, Build Pipeline & GPU Shader Engine *(ACTIVE)*
- CMake + Qt 6 (Direct3D 11/12 RHI) + GitHub Actions CI with automated QML Smoke Test + clean `SyncFrame.exe` + `runtime/` portable layout (no `vc_redist.x64.exe`).
- Live switchable **Liquid Glass** (`liquid_glass.frag`) vs **Material 3 Expressive** tokens + full **`Lumina Motion 2.0`** library (`LuminaMotion.qml`, `LuminaMorphSheet.qml`, `SlidingPillToggle.qml`, `StaggeredReveal.qml`, Jelly `LuminaButton.qml`).
- Real-time GPU 4K Crystal Shader (`crystal_monet.frag`) loading `.sfwall` v2 packages (albedo + 3D normal map + 4-channel mask + real-time mirrored floor reflection + Monet dual-tone 360° orbit).
- Bilingual **Persian (RTL) / English (LTR)** switcher, native Win11 DWM rounded frameless window, Wallpaper Studio, Launcher Command Deck preview, Settings sheet (with Reduce Motion), and live **FPS / RAM / RHI** telemetry.
- **Exit Criteria:** Clean single-process execution (~25–45 MB RAM), locked 120fps GPU shaders (<2% GPU), silky Anchor Morph & Jelly animations, seamless RTL/LTR and Liquid Glass / Material 3 switching.

### Phase 1 — Native Connectivity Core, E2E Security & Removal of `adb.exe`
- Native C++ ADB transport (`libusb` USB + OpenSSL TLS 1.3 Wireless Debugging + mDNS discovery + QR / 6-digit pairing).
- End-to-End encryption (`ECDH-P256 / AES-256-HMAC` + 6-digit SAS verification).
- Next-gen binary framing protocol (`STP/3`) + SessionFSM + ConnectionSupervisor + DeviceProfiler (SoC quirks) + PrivacyMasker + ConfigSyncManifest.
- *Motion:* Radar pulse during mDNS scan, QR-to-checkmark E2E verification morph, and smooth connection status transitions.
- **Exit Criteria:** Discover, wirelessly pair, encrypt, and transfer files with zero `adb.exe` binary.

### Phase 2 — Custom Android Daemon (`syncframe-daemon.dex`) & Shizuku Support
- Multi-display manager (`VirtualDisplay` / `--flex-display`) with instant dynamic resize & DPI scaling.
- Adaptive H.265 / AV1 `EncoderProfiles`.
- Native Persian Unicode injection (`گ`، `پ`، `ژ`، `چ`، ZWNJ) directly inside daemon + ISIRI-9147 physical layout fallback.
- Safe `DisplayPowerService` (panel-off while awake + atomic snapshot/restore of rotation, timeout, and Recents cleanup) + 1-tap Shizuku bootstrap.
- *Motion:* Seamless virtual-display resize crossfade without black-frame flashes.
- **Exit Criteria:** Stable streaming on Android 14–17 with flawless Persian typing and 100% phone state restoration.

### Phase 3 — GPU Video Decoder (Removal of `scrcpy.exe`), Mirror Mode & Exclusive Features
- Zero-copy `FFmpeg (D3D11VA)` -> `QQuickRhiItem` GPU texture rendering inside native QML windows.
- Full **Mirror Mode** + floating magnetic `MirrorDockWindow` + UHID mouse/keyboard/gamepad input.
- Exclusive **Magic Input / Magic Mouse** (`MagicHomographySolver` + `CalibrationOverlayWindow` + `MagicUDP` low-latency injector).
- 120Hz **Laser Pointer Overlay** (`LaserOverlayWindow`) with fluid trail for presentations & teaching.
- *Motion:* Spring Mirror window opening, fluid landscape/portrait Orientation Morph, and magnetic screen-edge dock snapping.
- **Exit Criteria:** Sub-20ms Mirror streaming, working Mirror Dock, Magic Input calibration, and Laser Overlay.

### Phase 4 — Virtual Webcam & Sync Hub (Continuity Suite)
- Native Windows Virtual Camera driver/filter + floating `WebcamControlBar` (lens switch, zoom, torch, focus/exposure, mic).
- **Sync Hub:** Native `FileExplorer` + `ThumbnailCache` + direct Windows `VirtualDragOut` over `STP/3`, `SuperHub` transfer tray, `ClipboardSync` + `SensitiveClipboardGuard` + 1-click `OtpDetector`, `QuickScan` toast, `WindowsNotificationBridge`, `CallRouting`, `BatteryThermal` telemetry, and `PhoneQuickControl`.
- *Motion:* Magnetic suction animation when dropping files into SuperHub, elastic OTP & notification toast entrances, liquid transfer progress bars, and morphing Webcam Control pill.
- **Exit Criteria:** Verified virtual webcam in Meet/OBS/Discord, drag-and-drop files, OTP detection, and live notifications.

### Phase 5 — Unified DeX Workspace, Dynamic Center & Widget Ecosystem
- Multi-window native DeX workspace hosting live Android app streams inside QML windows with rounded corners, shadows, and spring animations.
- `DexDynamicCenter` (Dynamic Island + expandable 2x2 Quick Settings Command Hub + vector context menus).
- 20+ Lumina Widgets (Liquid Glass & M3), real Android phone widgets (`WidgetHostBridge`), custom `WidgetPluginService`, and dual Jalali/Gregorian calendar.
- Full Wallpaper Studio (`.sfwall` v2 + auto-normal PNG/JPG importer + AI prompt generator).
- *Motion:* Anchor Container Morph for Start/Apps, Quick Settings, Calendar & Volume directly from Taskbar; Liquid Split & Merge capsules in Dynamic Bar; Scale-to-Taskbar app minimize/maximize; spring grid reflow when dragging widgets.
- **Exit Criteria:** 3 concurrent Android app windows in DeX + live phone widgets + 4K GPU crystal wallpaper at 120Hz.

### Phase 6 — Audiophile Audio Engine (WASAPI) & Audio Studio
- Native C++ `WASAPI` engine with **Exclusive / Direct Output** for bit-perfect Hi-Res FLAC on DACs & IEMs + `UnifiedVolumeService`.
- Low-latency Opus phone audio streaming.
- Full `AudioStudio` (local library, metadata reader, `PlayerPicker` memory, synchronized bilingual lyrics with Persian translation) + floating `AudioCapsule` & `AudioCover` windows driving global Monet shader colors.
- *Motion:* Apple-Music-style spring-scrolled active lyric magnification, 120Hz fluid equalizer spectrum, smooth cover transitions, and zero-jump global Monet color morphing.
- **Exit Criteria:** Bit-perfect FLAC & phone audio playback with synced dual-language lyrics and instant Monet color transitions.

### Phase 7 — `SyncFrame Link 2.0` Android App, Maintenance & Public Release
- Full `Kotlin + Jetpack Compose` upgrade wired to `STP/3`, Shizuku, widgets, Magic Input, QuickScan, ShareToPC, and in-app 1-tap APK updater.
- `CacheCleaner`, Portable/Standard modes, `BugReporter`, SHA-256 verified 1-click `SelfUpdater`.
- *Motion:* Unified Compose `spring(dampingRatio, stiffness)` & `SharedTransitionLayout` matching Windows Lumina Motion 2.0 physics.
- Long-run memory/thermal soak tests, SignPath code signing, Portable/Installer packaging, and GitHub Releases / WinGet / Scoop launch.
