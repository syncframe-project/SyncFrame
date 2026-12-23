# Changelog

## v0.1.1 (2026-12-23) — Phase 4 Complete: SyncFrame Link Companion (Real Phone Widgets & 100% Exact Icons), Liquid Frosty Glass, Top/Bottom Dock, 120 DPI Flex Fullscreen & Resilient Audio
### Critical Fixes & Phase 4 Upgrades
- **Fixed AppWindow Resize, Blurriness & Telegram 5-Row Density (`ScrcpySessionManager.cs`, `EncoderProfiles.cs`):**
  - Root cause found in logs: `scrcpy 5.2` exited with code 1 because `--window-width`/`--window-height` cannot be combined with `--flex-display`, forcing fallback to blurry 720p Rescue mode!
  - Removed `--window-width`/`--window-height` when `--flex-display` is active, set sharp desktop density (**`120 DPI` default**, switchable between **`110 / 120 / 140 / 160 DPI`** in DeX Quick Settings so Telegram shows 12+ chat rows like desktop!), and boosted High desktop bitrate to **`16 Mbps`**.
- **Fixed Missing Audio on PC (`ScrcpySessionManager.cs`, `DexWorkspaceWindow.cs`, `AudioStudioWindow.cs`):**
  - Replaced brittle `--audio-source=output --audio-bit-rate=...` with unified 3-tier **`BuildAudioStreamPlan`** (`native default -> playback+dup -> raw PCM`), raised Wi-Fi probe to `1800ms`, and wired automatic audio Watchdog recovery in DeX!
- **Fixed Audio Studio Auto-Switching to PC Mode (`AudioStudioWindow.cs`):**
  - In `Phone Live` mode, clicking any track/Play NEVER silently switches to PC Mode — it prompts via themed dialog first and stays on Phone Live unless explicitly confirmed!
- **True Liquid Frosty Glass (`UiFactory.cs`, `ThemeTokens.cs`):**
  - Removed the diagonal gradient streak & dark band behind Frosty Glass windows, replacing it with a clean, uniform frost tint and delicate top-rim specular highlight.
- **Top / Bottom 3-Capsule Dock Position (`DexWorkspaceWindow.cs`):**
  - Switch all 3 floating DeX capsules between **Bottom** and **Top** in Quick Settings or Right-Click menu (morphing sheets & Lyrics Capsule adapt automatically!).
- **In-Place Morphing Active App Circle → Capsule (`DexDynamicCenter.cs`):**
  - Hovering over the Active App Circle beside the Dynamic Bar smoothly expands **the circle itself** horizontally into a unified glass capsule displaying all open app icons (left-click to focus, right-click to close) and contracts seamlessly back on leave!
- **Phase 4 — Optional Android Companion App (`companion/`) + GitHub Actions Auto-APK Workflow (`.github/workflows/build-companion-apk.yml`) + Windows Bridge (`CompanionBridgeService.cs`):**
  - Complete Kotlin Android project (`com.syncframe.link`) built automatically on GitHub Actions into `SyncFrameLink.apk` (zero Android Studio required!).
  - Delivers **100% exact native Android `PackageManager` app icons** + **Real Android Phone Widgets (`AppWidgetHost`)** rendered live on the DeX Desktop with click forwarding!
  - Tightened zero-APK fallback icon filter so random obfuscated drawables are never shown as wrong app icons.
- **130 Compiled C# Unit Tests Passing (`130 Passed, 0 Failed`).**
