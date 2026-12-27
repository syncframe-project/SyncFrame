# Changelog

## [v0.4.0] — Stable Release (Dual License, Lumina Updater, True Glass Engine, Magic Mouse, Unlimited Share & Companion Parity)
### Highlights
- **Dual License & Brand Protection:** Adopted Dual License (**GNU AGPLv3 / Commercial License**) alongside `NOTICE` and `TRADEMARK.md` (auto-preserved in updates and WinGet/Scoop manifests).
- **Lumina Graphical Local ZIP Updater (`UpdaterProgressWindow`):** Replaced the black CMD update window with a native 4-stage Lumina glass progress window (`--updater-ui`) with expandable live build/test logs.
- **True Windows Glass Engine & Zero-Flicker DeX:** Added genuine Windows DWM **Acrylic / Blur / Crystal / Mica** material selector, dynamic Frosty Glass Opacity slider, safe sheet-only DeX backdrop blur (zero D3D9 render-target aliasing or GPU spikes), and smooth 60fps window dragging.
- **Universal Phone ↔ PC File Sharing & Previews:** Fixed multi-file Drag & Drop out to Windows, added **Unlimited-Size Phone Share-to-PC** (`Send to SyncFrame PC` from Gallery/Telegram/Apps → saves to configurable **Windows Downloads** folder with instant thumbnail toast), added Virtual Display direct share (`--display` + `scrcpy --push-target`), Lumina Share popup menu, `READ_MEDIA_IMAGES` + `ContentResolver.loadThumbnail` previews + Eye/Enter Quick Look.
- **Opt-In Magic Mouse, Pro Presenter & Virtual Keyboard:** Added Trackpad + Always-On Air Mouse Gyroscope toggle + 2-Step Zero-Bias Calibration + **One-Euro Filter** + Volume-Key Slides + Click-Through Laser Overlay + direct FA/EN Unicode typing.
- **Android Companion PC Parity (`versionCode = 33`, Gradle `9.9.4` + AGP `9.5.3` Built-in Kotlin, `compileSdk = 36`):** Live album cover art, interactive `SeekBar`, Chromatic Sync accent aura, Glass/Material skin sync, 6/6 permissions checklist, live PC RAM/Battery telemetry, Remote **Lock PC**, **Privacy Shield (`Ctrl+Alt+P`)**, **Local Quick Dialer**, **Quick Document Scan** (to `Pictures\SyncFrame Scans` with EXIF rotation & reliable queue), and 2-way `ConfigSyncManifest`.
- **Security, Stability & Audio Polish:** End-to-End Encrypted Companion Bridge (**ECDH P-256 + HKDF-SHA256 + AES-256-HMAC** with FIFO lock & Strict Vault), **Sensitive Clipboard Guard** + 60s OTP Auto-Clear, `scrcpy v5.2 --vd-desktop-mode` + AboveNormal audio priority (`200ms/30ms` Wi-Fi buffer), Poco X6 Pro / Android 16 lockscreen fix, explicit conflict-free `Space` hotkeys with repeat guard, and `.NET 10 LTS + WebView2 1.0.4443.33` Post-Quantum core foundation (**350 Compiled Unit Tests**).

## [v0.3.0] — Stable Release (Lumina v2, Full Ecosystem & Permanent `.NET 10` Core Foundation)
### Highlights
- **Dynamic Tinted Obsidian Glass (Zero Hardcoded Navy):** All DeX taskbar capsules, Dynamic Bar, right-click context menus, widgets, and audio windows now tint dynamically from live album cover / theme Hue.
- **Crystal Wings Wallpaper, Full HD Zero-Speckle Masks & Floor Reflection:** Replaced Peacock & Swan with **Crystal Wings** (`1920x1080`), upgraded all 4 contour emission masks to zero-noise `1920x1080` PNGs with `BitmapScalingMode.Fant`, added **Floor Shadow & Ground Light Reflection** toggle, 1-click **Copy AI Wallpaper Prompt**, and automatic in-memory contour masking for custom AI dark-glass wallpapers.
- **Compact 2-Tab Quick Settings & App Drawer Click Fix:** Organized DeX Quick Settings into a height-capped (`MaxHeight = 415`) 2-tab Control Center (**Controls & Audio** | **Workspace & Input**) and fixed direct app launching in the virtualized App Drawer (`PreviewMouseLeftButtonUp`).
- **Full Ecosystem Integration:** Incoming call routing (**Answer on Phone** vs **Answer on PC via Bluetooth HFP**), 2-way notifications (**Inline Quick Reply** + **2-Way Dismiss** + **Live Activities**), **Lumina SuperHub** shelf, Android native **Share-to-PC** with automatic JPEG EXIF/GPS stripping, **Find My Phone (Ring)**, **Window Snap 50/50**, **Gaming Gamepad UHID (`--gamepad=uhid`)**, right-click management on all 21 built-in widgets, and **Smart Widget Stack (#21)** + **Desktop Layout Lock**.
- **Phone-Safe State Integrity & Audio Stability:** Added `PhoneOriginalSettingsSnapshot` to capture & restore drifted Android settings (including Auto-Rotate, Rotation, Timeout, Stay-On & Brightness) on disconnect, Windows Job Object (`KILL_ON_JOB_CLOSE`) for zero orphan `scrcpy` processes, `ConnectionSupervisor`, resilient Wi-Fi audio buffering (`150ms/20ms`), and play-aware keep-awake heartbeat.
- **Redesigned `SyncFrame Link` Android Companion (`versionCode = 28`, SDK 35, Gradle 8.14.2 / AGP 8.10.1 / Kotlin 2.1.20):** Complete Lumina Obsidian Glass UI with 3-tab navigation (**Home | Permissions | Settings**), custom Canvas-drawn `VectorTransportButton` music player, 5-permission readiness counter, and SDK 35 `onNewIntent(intent: Intent)` fix.
- **Community Distribution & Extensibility:** Added declarative JSON **Widget Plugin API** (`WidgetPluginService` + Gallery `Plugins` tab), 3-step Onboarding & Health Wizard, **WinGet** & **Scoop** manifests, and modular **`.NET 10 LTS` (C# 14) + WebView2** foundation in `next-gen/SyncFrame.Net10/` (**304 Compiled Unit Tests**).

## v0.2.1 (2026-12-25) — Lumina Frame Unified Redesign, Distinct Skins & Companion Polish (304 Compiled Unit Tests)
### Major Highlights & Fixes
- **Upgraded Crystal Glass Wallpapers + Exact Contour Masks (`app/assets/`):**
  - Replaced **SyncFrame Glass Logo** (`dex_wp_logo.png`) with the complete multi-wave crystal sculpture and **Crystal Rose** (`dex_wp_rose.jpg`) with a full-bloom open crystal rose (petals only, no stem/leaves), both paired with zero-border contour emission masks matching the Peacock & Swan Feathers and Crystal Owl aesthetic.
- **Distinct Frosty Glass vs. Material 3 Expressive in DeX (`DexWorkspaceWindow.cs`, `DexDynamicCenter.cs`, `DexWidgets.cs`, `UiFactory.cs`):**
  - Eliminated hardcoded identical dark glass surfaces in Material 3 mode; DeX Taskbar Capsules, Dynamic Bar, Expanded Hub, App Drawer, Quick Settings, Context Menus, and Widgets now dynamically adapt surfaces, radii, borders, and icon strokes to the active skin — with 1-click live switching inside DeX Quick Settings and Launcher.
- **Retired Legacy Classic DeX Bar (`DesktopDynamicBar.cs` removed):**
  - Removed `DesktopDynamicBar.cs` and its legacy toggle in `SettingsWindow.cs` while keeping `AppConfig.DeskModeStyle` safely normalized to `"Workspace"` for 100% backward compatibility with existing configs.
- **Unified Lumina Menu, Context Menu, Launcher & Motion Redesign (`LuminaMotion.cs`, `UiFactory.cs`, `VectorIcons.cs`, `LauncherWindow.cs`):**
  - Added `AnimateMenuOpen`, `AnimateSheetContentSwap`, `AttachCardHoverLift`, `AnimateToggleBounce`, `CreateMenuHeader`, `CreateMenuItemButton`, and `CreateMenuDivider`.
  - Redesigned Launcher into the **Lumina Command Deck** (unified connection card, 1-click skin switcher, Hero DeX card with feature pills, vector footer) and rebuilt DeX App Menu, 2×2 Quick Settings tiles, Expanded Dynamic Hub, and Desktop/Icon/Widget Right-Click Menus using crisp Lumina vector icons.
- **Android Companion Redesign & Icon Fixes (`companion/`, `versionCode = 23`):**
  - Fixed white launcher icon border via full Android Adaptive Icons (`mipmap-anydpi-v26/ic_launcher*.xml` + `#0A0E1E` background) and fixed the white square in the notification shade via a pure transparent monochrome vector silhouette (`drawable/ic_stat_syncframe.xml`).
  - Redesigned `MainActivity.kt` in Lumina Frame style with **FA / EN language toggle (RTL)**, **1-Tap Push Phone Clipboard to PC**, **Live Media Remote**, configurable **Auto-Sleep (12s/30s/60s)** & **Widget Refresh Rate**, and hardened bitmap recycling in `SyncFrameLinkService.kt` & `WidgetHostBridge.kt`.
- **Stability, Audio LRC & CI Fixes:**
  - Fixed `.github/workflows/build-companion-apk.yml` (`secrets` check moved from step `if:` into `env`/`run` bash).
  - Added Windows Sleep/Wake auto-recovery (`SystemEvents.PowerModeChanged`), readable HyperOS install diagnostics, and `phone_clipboard` handling in `CompanionBridgeService.cs`.
  - Hardened `LrcParser.cs` against BOM & zero-width bidi characters, added offline cache lookup in `OnlineMediaMetaService.cs`, and extended `SyncFrameCoreBridge.cs` + `next-gen/lumina-webview` with `ThemeSkin` / `set_skin` / `dismiss_notification`.
- **1-Click In-Place Self-Updater &amp; Safe Settings Migration (`SelfUpdateService.cs`, `UserDataPaths.cs`, `UpdateCheckService.cs`, `LauncherWindow.cs`):**
  - Added direct GitHub Release ZIP asset + `SHA256SUMS.txt` parser and 1-click self-updater dialog in Launcher that downloads, verifies SHA-256, updates only core files (preserving user config, ADB &amp; Scrcpy), and relaunches automatically.
  - Added `UserDataPaths` to store user settings safely in `%LocalAppData%\SyncFrame` with atomic one-time migration from `app\syncframe_config.json` (plus `portable.flag` override for 100% portable mode).
  - Added `dev/Build-PortableZip.ps1` release packager and updated `Build-SyncFrame.bat` to `v0.2.1`.
- **Android 1-Tap In-Place Update Installer (`ApkUpdateHelper.kt`, `FileProvider`, `MainActivity.kt`, `CompanionBridgeService.cs`):**
  - Added `REQUEST_INSTALL_PACKAGES` + `FileProvider` + `ApkUpdateHelper` so staged updates install directly over the existing app without uninstalling or losing Overlay/Widget/Notification permissions.
  - Added glowing 1-Tap Update Banner in `MainActivity` + automatic HyperOS notification trigger (`ACTION_INSTALL_STAGED_UPDATE` &amp; `prompt_apk_update`) when silent ADB install is blocked.
- **DeX Polish, In-Place Dynamic Hub, Dual Calendar &amp; 60fps Engine (`DexDynamicCenter.cs`, `DexCalendarHelper.cs`, `DexWorkspaceWindow.cs`, `LuminaGlassAtmosphere.cs`, `AppHandoffService.cs`):**
  - Added automatic `SyncFrame Link` install reminder overlay on every DeX entry whenever the companion is not yet installed on the phone.
  - Simplified DeX App Drawer into a single unified list (removed `User Apps`, `Pinned`, and `All (+System)` tabs).
  - Reduced `GlobalChromaticSyncService` latency from `180ms` to `25ms` (instant for cached tracks) and wired live cover-color sync across Dynamic Bar, Screen-Off button (both states), all taskbar icons, and widget headers/controls.
  - Separated taskbar Clock click from Bell Notifications and added a dedicated **Live Clock + Dual Persian/Gregorian Calendar** sheet (`DexCalendarHelper.cs`) with official holidays and dynamic first-day-of-week alignment (Saturday for Jalali, Monday for Gregorian).
  - Upgraded the center Dynamic Bar to **morph in-place** directly into the redesigned Lumina Dynamic Hub with a Chromatic Hero Music Card.
  - Softened `LuminaGlassAtmosphere` music emission levels (`0.46` / `0.28`) so wallpaper crystal details remain razor-sharp during playback.
  - Added session app tracking in `AppHandoffService` to cleanly remove DeX-launched apps from phone Recents upon disconnect (keeping them untouched while connected).
  - Eliminated UI lag bottlenecks via GPU `BitmapCache`, `RenderingBias.Performance` shadows, interaction-busy atmosphere pausing, shadow-free App Drawer tiles, and coalesced icon-batch refreshes.
- **250 Compiled C# Unit Tests Passing (`303 Passed, 0 Failed`).**

## v0.2.0 (2026-12-24) — Lumina Frame Final Release (Stage 5 Complete — 222 Compiled Unit Tests)
### Major Highlights & Fixes
- **4 Bespoke 1920×1080 Dark-Glass Wallpapers + Exact Optical Contour Lighting (`LuminaGlassAtmosphere.cs`, `app/assets/`):**
  - **SyncFrame Glass Logo** (`dex_wp_logo.png`), **Crystal Rose Petals** (`dex_wp_rose.jpg`), **Peacock & Swan Feathers** (`dex_wp_feather.jpg`), and **Crystal Owl & Peacock Feather** (`dex_wp_owl.jpg`) — each paired with an exact zero-border-bleed glass-line emission alpha mask (`dex_wp_*_mask.png`) so album-cover colors flow natively out of the glass contours!
- **Stage 5 Complete — App-Wide Album-Art Chromatic Sync (`GlobalChromaticSyncService.cs`):**
  - Live album-cover colors now automatically sync across **ALL SyncFrame modes & windows**: DeX Workspace, Dynamic Island, Widgets, Branded Android App Window Borders, Audio Studio, Launcher, Mirror Dock, Webcam Control Bar, Sync Hub, File Explorer, Classic DeX Bar & App Drawer!
- **Exact Native-Density Real Phone Widgets + Live Widget Search (`WidgetHostBridge.kt`, `DexWidgets.cs`, `DexWorkspaceWindow.cs`):**
  - Fixed zoomed/cropped Android widgets by converting `minWidth`/`minHeight` pixels to true DP and rendering at exact native phone density with smooth HiDPI scaling.
  - Added a real-time search box in Widget Gallery filtering both the 14 Lumina widgets and installed Phone Widgets by app or widget name.
- **Dual-Line Bilingual Lyrics in DeX Music Widget & Complete Translation Alignment (`LrcParser.cs`, `DexWidgets.cs`):**
  - Wide Music Widget now displays **Persian Translation (Top)** + **Original Lyrics (Bottom)** simultaneously.
  - Fixed dropped translation lines by disabling false word-by-word merging on Persian streams, attaching un-timestamped translations to all chorus repeats, and using Global Mutual-Nearest bilingual pairing.
- **Unified Playback Volume System (`UnifiedVolumeService.cs`):**
  - Single synchronized volume engine shared across DeX Dynamic Bar scroll, Audio Studio scroll, Audio Capsule/Cover Card, and Phone Physical Volume Keys.
- **Universal Signed Release Companion APK + 4-Stage HyperOS Installer (`build.gradle.kts`, `build-companion-apk.yml`, `CompanionBridgeService.cs`, `versionCode = 22`):**
  - Switched GitHub Actions from ephemeral `assembleDebug` to a **persistent V1+V2+V3 Release-signed non-debuggable APK (`assembleRelease`, `minSdk = 24`, Android 7–17)** with CI signature verification so Xiaomi HyperOS (POCO X6 Pro), Samsung One UI, Pixel & Play Protect install it cleanly with zero signature-conflict errors.
  - Added **4-stage universal ADB installer**: tries `install -r -g`, falls back without `-g`, auto-cleans old debug signature conflicts (`INSTALL_FAILED_UPDATE_INCOMPATIBLE`), and on HyperOS `INSTALL_FAILED_USER_RESTRICTED` automatically copies the signed APK into `/sdcard/Download/SyncFrameLink.apk` for 1-tap phone install.
- **Automatic Companion APK Update (`CompanionBridgeService.cs`, `SyncFrameLinkService.kt`, `versionCode = 22`):**
  - Automatically upgrades outdated `SyncFrame Link` APK installations on the phone when a newer `app/bin/SyncFrameLink.apk` is present.
- **Flagship 3-Row Launcher Redesign + GitHub Update Checker (`LauncherWindow.cs`, `UpdateCheckService.cs`):**
  - Row 1: Full-width prominent **DeX** Hero Card; Row 2: **Mirror + Audio**; Row 3: **Sync + Webcam**; Footer: direct link to `https://github.com/syncframe-project/SyncFrame` + automatic GitHub Releases update notification pill.
- **Branded Lumina Android App Windows (`Win32Native.cs`, `AppHandoffService.cs`):**
  - Replaces the generic Android SDL icon with `SyncFrame.ico`, applies dark obsidian titlebars, rounded corners, live chromatic borders, and auto-portrait sizing for portrait-only mobile apps.
- **Stage 3 Core JSON Bridge (`SyncFrameCoreBridge.cs`) & Stage 4 Hybrid WebView2 Pilot (`next-gen/lumina-webview/`):**
  - Ready alongside the production zero-VS native WPF application.
- **210 Compiled C# Unit Tests Passing (`222 Passed, 0 Failed`).**

## v0.1.1 (2026-12-23) — Lumina Frame DeX & SyncFrame Link Companion
- 3-Capsule Floating DeX Dock, 14 Built-in Widgets, Android-Style Grid App Drawer, Live Phone SeekBar & Direct Lyric-Tap Seek, Safe Disconnect & 0% Idle Battery Auto-Sleep.

## v0.1.0 (2026-12-23) — Initial Public Release
- Native C# WPF Zero-VS Core, Instant Zero-Battery Two-Way Clipboard Tunnel, Mirror, Webcam, Sync & Pro Audio Studio.
