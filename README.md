# SyncFrame 2.0 — Phase 0 (`Lumina Frame 2.0` + `Lumina Motion 2.0` + Qt 6 GPU Core)

Foundation milestone for **SyncFrame 2.0** built on **`C++20 + Qt 6 (Qt Quick / QML + RHI on Direct3D 11)`**.
See `docs/ROADMAP_v2.md` for the full 8-phase (Phases 0–7) architecture & motion roadmap.

## Clean Portable Layout (Zero Clutter, Zero `vc_redist.x64.exe`)
```text
SyncFrame_v2_Phase0/
├── SyncFrame.exe          # Tiny pure-Win32 root launcher with official SyncFrame icon
├── assets/                # 4x 4K .sfwall v2 crystal packs + icons
└── runtime/               # Isolated Qt 6 DLLs, QML runtime, tiny MSVC CRT DLLs & SyncFrameCore.exe
```

## Included in Phase 0 (v2)
- **Fixed QML Module Resolution (`QT_RESOURCE_ALIAS`) + CI `--smoke-test`:** Verified on GitHub Actions before packaging so `SyncFrame.exe` always boots cleanly.
- **`Lumina Motion 2.0` (Fluid Crystal Physics):** Dual-Spring physics (Spatial Jelly Spring + Optical Smooth Easing), Anchor Container Morph sheets emerging organically from the Dynamic Bar, Elastic Sliding Pill toggles, Tactile Jelly Buttons with cursor-tracking Reveal Highlight, 18ms Staggered Cascade reveals, and a live Reduce Motion toggle.
- **4K GPU Crystal Shader (`crystal_monet.frag`) & Real GPU Liquid Glass (`liquid_glass.frag`)** running directly on Direct3D 11 RHI.
