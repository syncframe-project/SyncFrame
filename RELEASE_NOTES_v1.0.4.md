# SyncFrame v1.0.4 — Audio Studio Launch Fix & Live WPF Test Suite

### What's Fixed in v1.0.4
- **Fixed Audio Studio Call Depth Overflow:** Fixed the accidental self-recursive call inside `Set-AudioActiveQueue` so Audio Studio launches cleanly and folder/playlist queues update instantaneously.
- **Hardened Rounded Cover Rendering:** Switched `RectCoverPro` to assign its `ImageBrush` cleanly in code without relying on loose-XAML Freezable `x:Name` registration.
- **Live WPF Runtime Verification:** Added a real WPF instantiation test for `Init-AudioPanel` (plus view-switching across `Pro`/`Cover`/`Capsule`) and an automated recursion guard to `Verify-Release.ps1`.

### Verification
48 automated unit tests (`powershell -ExecutionPolicy Bypass -File .\app\dev\Verify-Release.ps1`).
