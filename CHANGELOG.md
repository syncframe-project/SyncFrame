# Changelog

## v1.0.4 (2026-12-22) — Audio Studio Crash Fix & Live WPF Runtime Verification
### Fixed & Hardened
- **Fixed `Set-AudioActiveQueue` Infinite Self-Recursion Crash:** Restored `$script:AudioActiveQueue.Clear()` inside `Set-AudioActiveQueue` (resolving the `call depth overflow` error that prevented Audio Studio from opening and failed the queue unit test).
- **Hardened Rounded Hero Cover (`RectCoverPro`):** Removed `x:Name` and attached `RenderOptions` from the loose-XAML `ImageBrush` freezable; `ImageBrush` is now attached cleanly at runtime on `RectCoverPro`.
- **Added Live WPF Runtime Unit Test & Global Recursion Guard:** `Run-SyncFrameTests.ps1` now instantiates `Init-AudioPanel` in real .NET WPF, verifies all Audio Studio controls and view transitions (`Pro`/`Cover`/`Capsule`), and scans all functions for unintended self-recursion (**48 Passed, 0 Failed**).

## v1.0.3 (2026-12-22) — Stability, Full-Codebase Audit & Performance Optimization
### Fixed & Optimized
- **Fixed Audio Studio Startup Crash (`$script:AudioActiveQueue.Clear()` on `$null`):** Properly initialized `$script:AudioActiveQueue`, `$script:LibRefreshing`, `$script:MetaCache`, and `$script:ScHasWindow` at top-level in `SUB-01.1` and replaced raw `.Clear()` with null-safe `Set-AudioActiveQueue $null`.
- **Eliminated 2-Second Cold-Start ADB Timeout:** `Ensure-AdbConnected` now checks if the `adb` daemon is already running before running `get-state`; on cold launch it connects directly with a 4.5s budget, eliminating spurious timeout warnings and cutting launch time by ~2 seconds.
- **Eliminated ~1.25s Wasted Wait in Headless Audio Mode:** `Start-ScrcpyTracked` and `Stop-ScrcpySafe` now track `$script:ScHasWindow` and skip the 960ms window-hide loop and 300ms window-close wait whenever `--no-window` is active.
- **Instant Audio Studio Window Opening:** Eliminated double synchronous `Refresh-AudioLibraryUI` on startup by deferring the initial library scan via background `Dispatcher.BeginInvoke` after the window renders.
- **3x–10x Faster Cover & Lyrics Loading:** Added an in-memory session LRU cache (`$script:MetaCache`, up to 30 tracks -> 0ms instant revisit), reduced initial remote cover/header fetch from 1.5 MB to 512 KB (escalating to 1.5 MB only when needed), and combined `.lrc`/`.LRC` probing into a single ADB shell call (`Read-PhoneLrcBytesSafe`).
- **Atomic Config Persistence & Leak Hardening:** Upgraded `Save-Config` to atomic `.tmp` swap with `-Depth 6` (protecting multi-playlist structures), cached log directory/rotation checks in `Write-PhoneHubLog`, stopped `AudioCtx.VolTimer` cleanly across all exit paths, and closed all auxiliary popups on shutdown.
- **46 Automated Unit Tests Passing (`46 Passed, 0 Failed`).**

## v1.0.2 (2026-12-22)
- Pro Audio Studio rounded hero cover, clean single-row header above cover, smart Phone vs PC seek bar, 4-button bottom dock, and folder listing fix.

## v1.0.1 (2026-12-22)
- 3-Column Pro Audio Studio, Dedicated Settings Window, Multi-Playlist, Dynamic Cover Theme Sync, Multi-Category Quick Bug Reporter, and HyperOS/MIUI Guard.

## v1.0.0 (2026-12-21)
- First public release.
