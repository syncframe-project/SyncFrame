# SyncFrame 2.0 — Phase 0 (`Lumina Frame 2.0` + Qt 6 GPU Core)

Foundation milestone for **SyncFrame 2.0** built on **`C++20 + Qt 6 (Qt Quick / QML + RHI on Direct3D 11/12)`**.
See `docs/ROADMAP_v2.md` for the full 8-phase (Phases 0–7) architecture plan.

## What Is Included in Phase 0
- **Real-Time 4K GPU Crystal Shader (`shaders/crystal_monet.frag`):** Runs live at 60–120+ FPS directly on GPU with `.sfwall` v2 3D normal maps, 4-channel optical masks, `SmoothGlass` vs `FacetedCrystal` profiles, Monet 360° dual-tone orbit, and real-time mirrored glossy floor reflection.
- **Real GPU Liquid Glass (`shaders/liquid_glass.frag`) vs Material 3 Expressive:** Switchable live with zero window rebuild.
- **Zero-Dependency C++20 `.sfwall` Loader & Auto-Normal Engine:** Pure C++20 ZIP + RFC 1951 Inflate reader plus automatic 3D normal/mask synthesis for any custom PNG/JPG wallpaper.
- **Bilingual Persian (RTL) / English (LTR) UI:** Native Windows 11 DWM rounded frameless window + live **FPS / RAM MB / RHI** telemetry.
- **17 Pure C++20 Unit Tests (`tests/test_phase0_core.cpp`).**

## How to Build & Run (2 Options)

### Option A — 1-Click Cloud Build via GitHub Actions (Zero Local Install!)
1. Push this folder to a new branch (e.g. `v2-phase0`) or new repository on GitHub.
2. Open the **Actions** tab -> run **Build SyncFrame 2.0 (Phase 0 Windows)**.
3. Download **`SyncFrame_v2_Phase0_Win64.zip`** from Artifacts, extract, and launch `SyncFrame.exe`.

### Option B — Local Build on Windows
1. Install **Visual Studio 2022 Build Tools** (Desktop C++ workload) + **CMake** + **Qt 6.8+** (include **Qt Shader Tools** in Qt Maintenance Tool).
2. Double-click **`Build-Phase0.bat`**.
