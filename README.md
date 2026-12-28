# SyncFrame v0.5.1 — Local-First Android ↔ Windows/Linux Continuity Suite

[![.NET 10 LTS](https://img.shields.io/badge/.NET-10%20LTS-512BD4)](#)
[![Avalonia 12.2](https://img.shields.io/badge/Avalonia%20UI-12.2.2-0D6EFD)](#)
[![Jetpack Compose](https://img.shields.io/badge/Android-Jetpack%20Compose%202026.12-3DDC84)](#)
[![Security](https://img.shields.io/badge/E2E-AES--256--GCM%20%2B%20SAS-10B981)](#)
[![License](https://img.shields.io/badge/License-GNU%20AGPLv3%20%2F%20Commercial-F59E0B)](LICENSE)

**SyncFrame v0.5.1** is a zero-cloud, local-first Android ↔ Desktop continuity ecosystem rebuilt from the ground up on **`.NET 10 LTS` + `Avalonia UI 12.2`** for desktop and **`Jetpack Compose (BOM 2026.12.00) + Material 3`** for Android (`compileSdk 37`).

## Key Highlights in v0.5.1
- **Unified Modern Stack:** Pure `.NET 10 LTS` + `Avalonia 12.2.2` + `CommunityToolkit.Mvvm` (Windows & Linux-ready) paired with `Jetpack Compose` + R8 Full Mode (`SyncFrame Link v0.5.1`, `versionCode = 39`).
- **Zero-Friction First-Run:** Direct Companion QR Pairing (`QrMatrixControl`), mDNS (`_syncframe._tcp`), and **Live Health Doctor** for Android 17 (`ACCESS_LOCAL_NETWORK`) & HyperOS.
- **Resumable Multi-GB File Transfer (`STP/2`):** Dedicated binary data plane (Port `27190`), 512KB `AES-256-GCM` chunks, `.sfpart` Byte-Range Resume across Wi-Fi drops, and full-file `SHA-256` verification.
- **SyncFrame Secure v2:** Hardware `AES-256-GCM` + AAD + **6-Digit SAS Trust Pinning** against MITM + Sensitive Clipboard Guard & OTP Auto-Clear.
- **Audiophile 2.0:** Binary FLAC/MP3 tag reader, **10-Band Parametric EQ** with Headphone/IEM presets (Harman IEM, Persian Vocal, Sub-Bass, Late Night), WASAPI Exclusive Bit-Perfect flag, Enhanced LRC karaoke + bilingual EN/FA lyrics & offline cache.
- **5-Point Gravity-Leveled Air-Mouse & Presenter Director:** `+Y` gravity-locked basis (immune to wrist roll), per-monitor calibration persistence, **30ms Click-Freeze**, Pre-Tap Ring Buffer averaging, Live Screen Ink & Spotlight Dimmer.
- **Dual-Skin + Pure Black AMOLED (`#000000`):** Frosty Liquid Glass (`AcrylicBlur / Mica` & animated GPU orbs), Material 3 Expressive, and Smart Auto-AMOLED (night / ≤20% battery).
- **Antivirus-Safe Architecture:** Deterministic builds, `asInvoker` `app.manifest`, zero `%TEMP%` self-copying, zero hidden PowerShell, and `SafeUpdateVerifier` (`%LocalAppData%\SyncFrame\updates` + `SHA256SUMS.txt`).

## Building Locally
- **Desktop (Windows / .NET 10 SDK):** Run `Build-SyncFrame.bat` (runs all `xUnit v3` & `Avalonia.Headless` tests and outputs `src\SyncFrame.Desktop\bin\Release\net10.0-windows\SyncFrame.exe`).
- **Android Companion APK:** Push to GitHub to trigger `.github/workflows/build-companion-apk.yml` (Gradle `9.9.4` + AGP `9.5.3` + Kotlin `2.5.0` Compose + R8 Full Mode).

## Licensing
SyncFrame is dual-licensed under the **GNU AGPLv3** and a **Commercial License**. See [LICENSE](LICENSE), [NOTICE](NOTICE), and [TRADEMARK.md](TRADEMARK.md).
