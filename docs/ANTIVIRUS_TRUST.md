# SyncFrame Antivirus & SmartScreen Trust Engineering (v0.5.1+)

## Why Legacy v0.4 / v0.5.0 Triggered Antivirus Heuristics
1. **Self-Copy & Execution from `%TEMP%`:** Legacy `SelfUpdateService` copied `SyncFrame.exe` into `%TEMP%\SyncFrameLocalUpd_*\SyncFrame_Updater.exe` and executed it from `%TEMP%` (classic dropper heuristic).
2. **Hidden PowerShell + Compile-After-Delivery (`csc.exe`):** The unsigned temp binary spawned `powershell.exe -ExecutionPolicy Bypass -File Build.ps1` which invoked `csc.exe` to generate a new unsigned `.exe` (MITRE ATT&CK T1059.001 + T1027.004).
3. **Missing Application Manifest & Unsigned PE:** Legacy `csc.exe` output lacked an `asInvoker` UAC manifest, Windows 10/11 compatibility GUIDs, and deterministic PE metadata.
4. **Single-File Temp Extraction:** `.NET` `PublishSingleFile=true` with `IncludeNativeLibrariesForSelfExtract=true` extracts native DLLs into `%TEMP%\.net\`, which frequently triggers ML false positives on unsigned binaries.

## Permanent Fixes Engineered in v0.5.1+
- **Clean `.NET 10 LTS + Avalonia` Deterministic Builds:** Full assembly metadata (`Company`, `Product`, `Copyright`, `Version`), `<Deterministic>true</Deterministic>`, and embedded `app.manifest` (`asInvoker`, Win10/11 GUIDs, PerMonitorV2 DPI).
- **Zero `%TEMP%` Self-Copying & Zero Hidden PowerShell:** `SafeUpdateVerifier` stages packages strictly inside `%LocalAppData%\SyncFrame\updates\`, verifies `SHA256SUMS.txt`, and performs pure managed C# file updates.
- **Non-Extracting Portable Layout (`PublishSingleFile=false`, `PublishReadyToRun=true`):** Zero runtime DLL extraction into `%TEMP%`.
- **Built-in CI Authenticode Signing Hook:** Add `WINDOWS_SIGN_PFX_BASE64` and `WINDOWS_SIGN_PFX_PASSWORD` in GitHub Secrets (or enroll the open-source AGPLv3 repository in **SignPath.io Open Source** / **Azure Trusted Signing**) to eliminate Windows SmartScreen warnings completely.
- **Microsoft Defender False-Positive Submission:** Before public GitHub Releases, submit the final `SyncFrame.exe` ZIP at `https://www.microsoft.com/en-us/wdsi/filesubmission` as a "Software Developer" so Microsoft Defender cloud intelligence permanently whitelists the release hash.
