<p align="center">
  <img src="app/assets/logo.png" width="132" alt="SyncFrame Logo" />
</p>

<h1 align="center">SyncFrame v0.3.0 — Lumina Frame Polish &amp; Companion Redesign</h1>

<p align="center">
  <strong>Zero-Install Android ↔ Windows Companion Suite — Glassmorphic &amp; Material 3 DeX Workspace, Real Phone Widgets, Optical Contour Music Lighting, Pro Audio Studio &amp; Adaptive SyncFrame Link Companion</strong>
</p>

<p align="center">
  <a href="https://github.com/syncframe-project/SyncFrame/releases"><img src="https://img.shields.io/badge/Version-v0.3.0-10B981" alt="v0.3.0" /></a>
  <img src="https://img.shields.io/badge/Design-Lumina%20Frame%20v0.3.0-06B6D4" alt="Lumina Frame" />
  <img src="https://img.shields.io/badge/Core-Native%20C%23%20WPF%20%2B%20Kotlin-512BD4" alt="C# WPF + Kotlin" />
  <img src="https://img.shields.io/badge/Tests-348%20Compiled%20Unit%20Tests-2563EB" alt="348 Tests" />
  <img src="https://img.shields.io/badge/License-Dual%3A%20AGPLv3%20%2F%20Commercial-0EA5E9.svg" alt="Dual License" />
</p>

---

## 📸 Screenshots

<table>
  <tr>
    <td colspan="2" align="center">
      <img src="docs/screenshots/1.png" width="100%" alt="SyncFrame Workspace Overview" />
    </td>
  </tr>
  <tr>
    <td width="50%" align="center">
      <img src="docs/screenshots/2.png" width="100%" alt="SyncFrame Screenshot 2" />
    </td>
    <td width="50%" align="center">
      <img src="docs/screenshots/3.png" width="100%" alt="SyncFrame Screenshot 3" />
    </td>
  </tr>
  <tr>
    <td width="50%" align="center">
      <img src="docs/screenshots/4.png" width="100%" alt="SyncFrame Screenshot 4" />
    </td>
    <td width="50%" align="center">
      <img src="docs/screenshots/5.png" width="100%" alt="SyncFrame Screenshot 5" />
    </td>
  </tr>
</table>

---

## ✨ Highlights (`v0.3.0`)

* **4 Bespoke Crystal Dark-Glass Wallpapers + Exact Optical Contour Lighting:** Upgraded **Full-Wave SyncFrame Crystal Logo**, **Full-Bloom Crystal Rose**, **Peacock &amp; Swan Feathers**, and **Crystal Owl &amp; Feather** — each paired with a zero-border-bleed contour mask so live music colors flow natively through the glass lines.
* **True Frosty Glass vs. Material 3 Expressive DeX Separation:** Taskbar capsules, Dynamic Island, Expanded Command Hub, App Drawer, Quick Settings, Right-Click Context Menus, and all 20 Lumina Widgets now render with distinct Frosty Glass vs. Material 3 geometry, surfaces, borders, and icon weights — switchable live right inside DeX Quick Settings or Launcher.
* **Unified Lumina Redesign &amp; Kinetic Motion:** Redesigned Launcher Command Deck, DeX App Menu, 2×2 Quick Settings Tiles, Expanded Dynamic Hub, and Lumina Vector Right-Click Menus with unified spring/lift/stagger animations across the entire suite. Retired the legacy Classic DeX Bar cleanly.
* **Redesigned `SyncFrame Link` Android Companion (`versionCode = 23`):**
  * Fixed Android Adaptive Icons (`mipmap-anydpi-v26` + `#0A0E1E` background, zero white border) and pure transparent Notification Center silhouette icon (`ic_stat_syncframe.xml`, zero white square).
  * Built-in **FA / EN language switcher** (with RTL), **1-Tap Push Phone Clipboard to PC**, **Live Media Remote**, configurable **Auto-Sleep &amp; Widget Refresh Rate**, and hardened bitmap recycling.
* **1-Click In-Place Updating (Zero Uninstall on Windows &amp; Android):**
  * **Windows 1-Click Self-Updater:** Clicking the update pill in Launcher downloads the latest GitHub Release ZIP, verifies `SHA256SUMS.txt`, swaps only core files (Unicode-safe with retry lock handling), preserves settings &amp; `adb`/`scrcpy`, and relaunches automatically.
  * **Safe Persistent Settings Migration:** Automatically migrates `syncframe_config.json` to `%LocalAppData%\SyncFrame` (keeping `portable.flag` support for portable drives) so replacing folders never loses widgets or device history.
  * **Android 1-Tap In-Place Update Installer:** Fixed Release signing + Scoped-Storage-safe app external updates + `FileProvider` + `REQUEST_INSTALL_PACKAGES` + instant phone notification &amp; top banner update `SyncFrame Link` directly over the existing version while keeping all granted permissions.
* **Rock-Solid Core &amp; CI:** Fixed GitHub Actions `secrets` workflow syntax, added Windows Sleep/Wake auto-reconnection in `CompanionBridgeService`, cleaner HyperOS install diagnostics, BOM/zero-width-safe bilingual LRC parsing, and expanded Stage 3/4 `SyncFrameCoreBridge` contract.

* **DeX Experience &amp; 60fps Polish:**
  * **Redesigned 3-Tab Dynamic Bar Flyout:** Clicking the center Dynamic Bar morphs the pill itself directly into the redesigned Lumina Dynamic Hub (Hero Music Card with live cover/seekbar, Spotlight search, and 2×3 tactile control grid).
  * **Interactive Clock &amp; Dual Persian/Gregorian Calendar:** Clicking the taskbar clock opens a live ticking clock + full calendar with 1-click **Jalali ↔ Gregorian** switching, official Solar/Lunar/International holidays, and dynamic first-day-of-week alignment (Saturday / Monday).
  * **Unified App Menu, Instant Cover Sync &amp; Clean Disconnect:** Single-piece App Drawer without filter tabs, instant 25ms chromatic sync across all taskbar icons/widgets, gentler wallpaper music lighting, Companion install reminder in DeX, automatic phone Recents cleanup on DeX disconnect, and GPU `BitmapCache` + coalesced icon rendering for smooth 60fps animations.

## 🚀 Build &amp; Release (Zero Visual Studio Required)

1. **Compile `SyncFrame.exe` + Run All 348 Unit Tests:** Double-click **`Build-SyncFrame.bat`**.
2. **Build Portable GitHub Release ZIP + `SHA256SUMS.txt`:** Run `dev\Build-PortableZip.ps1` (upload both files to GitHub Releases to power the 1-Click Self-Updater).
3. **Build Android Companion APK (`SyncFrameLink.apk`):** Push to GitHub → **Actions** → **Build SyncFrame Link Companion APK** → download **`SyncFrameLink-APK`** → place `SyncFrameLink.apk` inside `app\bin\`.
