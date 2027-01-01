# SyncFrame 2.0 — Master Roadmap (C++20 + Qt 6 QML/RHI + FFmpeg + Kotlin/Compose)

This document is the permanent architectural contract for **SyncFrame 2.0**.
**Core Engineering Rule:** Every phase is independent, tested on real hardware, and verified against strict exit criteria before advancing to the next phase.

---

## Core Architecture & Design Pillars
- **Windows Desktop Core:** `C++20` + `Qt 6 (Qt Quick / QML + RHI on Direct3D 11/12)` + `FFmpeg (D3D11VA Zero-Copy)` + `WASAPI` + Native **WinUSB / OpenSSL TLS 1.3** (Clean root `SyncFrame.exe` + `runtime/` isolated DLLs, zero `vc_redist.x64.exe`, zero `adb.exe`, zero `scrcpy.exe`).
- **Entry UX (Launcher Home -> Workspace):** Launching `SyncFrame.exe` opens the redesigned **Lumina Frame 2.0 Launcher Home** (mode selector, connection hub, theme/language/graphics controls). Entering **DeX Workspace** transitions into the full desktop canvas with a dedicated **Settings Desktop App Icon** and floating Dynamic Bar.
- **3 Graphics Profiles:** `High` (Max native Hz e.g. 144Hz), `Balanced` (Adaptive variable FPS with ALL Lumina Motion 2.0 animations preserved), and `Low` (Reduce Motion / power-save).
- **Android Companion & Daemon:** Custom `syncframe-daemon.dex` (`UID 2000`, Shizuku support) + completely redesigned **`SyncFrame Link 2.0`** (`Kotlin + Jetpack Compose`) featuring identical Frosty Glass blur, Material 3 Expressive, `SharedTransitionLayout` Anchor Morphing, and Lumina Motion 2.0 dual-spring physics.
- **Motion Language (`Lumina Motion 2.0 — Fluid Crystal Physics`):** Zero Pop-In, Anchor Container Morph, Dual-Spring Physics (Spatial Jelly + Optical Smooth), GPU SDF Capsule Hover & Liquid Ripple, Staggered Cascade, 100% Interruptible.

---

## Phase Breakdown (Phases 0 – 7)

### Phase 0 — `Lumina Frame 2.0`, `Lumina Motion 2.0`, Build Pipeline & GPU Shader Engine *(COMPLETED)*
- CMake + Qt 6 (Direct3D 11 RHI) + Dual-Pass Gaussian Frosty Glass + GPU 4K Crystal `.sfwall` Shader + GPU SDF Capsule Hover (`lumina_pill.frag`) + 3 Graphics Profiles + Launcher Home & DeX entry architecture.

### Phase 1 — Native Connectivity Core, WinUSB, E2E Security & Removal of `adb.exe` *(COMPLETED & UPGRADED IN P2)*
- Native C++ ADB transport: Direct **WinUSB (`winusb.dll`)** USB bulk transport + 1-click USB-to-Wireless (`tcpip:5555`) + OpenSSL TLS 1.3 Wireless Debugging + deduplicated mDNS discovery + QR pairing.
- E2E Security (`ECDH-P256 + HKDF-SHA256 + AES-256-GCM` + 6-digit SAS), `STP/3`, `SessionFSM`, `DeviceProfiler`, `PrivacyMasker`, `ConfigSyncManifest`.

### Phase 2 — Custom Android Daemon (`syncframe-daemon.dex`) & Shizuku Support *(ACTIVE)*
- Standalone Android DEX daemon compiled cleanly in CI (`javac` + `d8`) and bundled inside `assets/daemon/syncframe-daemon.dex`.
- Deployed & launched directly over native WinUSB / Wi-Fi ADB (`UID 2000`) or via **Shizuku** with **zero `adb.exe`**.
- **Native Persian Unicode & Input Engine (`PersianInputInjector`):** Injects `گ`، `پ`، `ژ`، `چ`، `U+200C` (ZWNJ) directly without switching phone physical keyboard layouts + touch/keycode injection.
- **Safe `DisplayPowerService`:** Panel-off while device stays awake (Android 12–17 reflection) + atomic snapshot/restore of rotation, timeout & stay-on with guaranteed JVM shutdown hook.
- **`VirtualDisplayManager` & `EncoderProfiles`:** Dynamic `--flex-display` virtual displays + H.265/AV1 hardware codec capability detection + MediaTek 16px alignment.
- **Unified `localabstract:syncframe_daemon_v2` Control Channel (`STP/3`):** Live battery %, temperature °C, capabilities, Persian injection test, and screen-off toggle.
- **Exit Criteria:** 1-click native USB/Wi-Fi deploy of `syncframe-daemon.dex`, live telemetry on Android 14–17, flawless Persian Unicode injection, and 100% phone display state restoration.

### Phase 3 — GPU Video Decoder (Removal of `scrcpy.exe`), Mirror Mode & Exclusive Features
- Zero-copy `FFmpeg (D3D11VA)` -> `QQuickRhiItem` GPU texture rendering inside native QML windows.
- Full **Mirror Mode** + magnetic `MirrorDockWindow` + UHID input + **Magic Input / Magic Mouse** (`MagicHomographySolver` + `MagicUDP`) + 120Hz **Laser Pointer Overlay**.

### Phase 4 — Virtual Webcam & Sync Hub (Continuity Suite)
- Native Windows Virtual Camera + `WebcamControlBar`.
- **Sync Hub:** Native `FileExplorer` + `ThumbnailCache` + direct `VirtualDragOut` over `STP/3`, `SuperHub`, `ClipboardSync` + `SensitiveClipboardGuard` + `OtpDetector`, `QuickScan`, `WindowsNotificationBridge`, `CallRouting`, `BatteryThermal`, `PhoneQuickControl`.

### Phase 5 — Unified DeX Workspace, Dynamic Center & Widget Ecosystem
- Multi-window native DeX workspace hosting live Android app streams inside QML windows with rounded corners, shadows, and spring animations.
- `DexDynamicCenter` (Dynamic Island + expandable 2x2 Quick Settings Command Hub + vector context menus).
- 20+ Lumina Widgets (Frosty Glass & M3), real Android phone widgets (`WidgetHostBridge`), custom `WidgetPluginService`, dual Jalali/Gregorian calendar, and desktop app icons (including Settings).

### Phase 6 — Audiophile Audio Engine (WASAPI) & Audio Studio
- Native C++ `WASAPI` engine with **Exclusive / Direct Output** for bit-perfect Hi-Res FLAC on DACs & IEMs + low-latency Opus phone audio.
- Full `AudioStudio` (local library, metadata, `PlayerPicker` memory, synced bilingual Persian lyrics) + floating `AudioCapsule` & `AudioCover` driving global Monet colors.

### Phase 7 — Complete Visual & Motion Redesign of `SyncFrame Link 2.0` (Android) & Public Release
- **Full Redesign of `SyncFrame Link 2.0` (`Kotlin + Jetpack Compose`):** Rebuild the Android app UI from the ground up to mirror Windows `Lumina Frame 2.0` & `Lumina Motion 2.0` — Frosty/Liquid Glass surfaces (`RenderEffect` blur), Material 3 Expressive switcher, `SharedTransitionLayout` Anchor Container Morphing, jelly spring buttons (`spring(dampingRatio, stiffness)`), global Monet chromatic sync, Shizuku 1-tap daemon bootstrap, `STP/3` transport, widgets, Magic Input, QuickScan, ShareToPC, and 1-tap in-app APK updater.
- Windows `CacheCleaner`, Portable/Standard modes, `BugReporter`, SHA-256 `SelfUpdater`, soak tests, SignPath signing, and GitHub Releases / WinGet / Scoop launch.
