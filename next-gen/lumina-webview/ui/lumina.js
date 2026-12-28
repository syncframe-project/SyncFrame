(() => {
  const host = window.chrome && window.chrome.webview ? window.chrome.webview : null;

  const state = {
    appVersion: "v0.5.0-p5",
    pureBlack: false,
    target: "",
    connected: false,
    skin: "Glass",
    glassBlur: 24,
    glassOpacity: 0.50,
    glassStyle: "Acrylic",
    callMode: "Phone",
    gamepad: false,
    layoutLocked: false,
    magicAbsolute: false,
    magicCalibrated: false,
    magicCalStep: -1,
    privacy: false,
    superHubCount: 0,
    securitySuite: "X25519MLKEM768+AES-256-GCM",
    devices: [],
    hasBinaries: false,
    pcRamPct: 0,
    currentDir: "/sdcard",
    files: [],
    openSheet: "",
    activeModal: "",
    settingsTab: 0,
    engineIdx: 0,
    wallpaper: "dex_wp_logo.png"
  };

  const ENGINES = [
    { label: "G Google", url: "https://www.google.com/search?q=" },
    { label: "✦ Gemini", url: "https://gemini.google.com/app?q=" },
    { label: "◉ Perplexity", url: "https://www.perplexity.ai/search?q=" },
    { label: "◈ ChatGPT", url: "https://chatgpt.com/?q=" }
  ];

  const WALLPAPERS = [
    { file: "dex_wp_logo.png", name: "SyncFrame Glass" },
    { file: "dex_wp_rose.jpg", name: "Crystal Rose" },
    { file: "dex_wp_feather.jpg", name: "Crystal Wings" },
    { file: "dex_wp_owl.jpg", name: "Crystal Owl" }
  ];

  const CAL_POSITIONS = [
    { key: "center", label: "Point 1/5 — Center of Monitor" },
    { key: "tl", label: "Point 2/5 — Top-Left Corner" },
    { key: "tr", label: "Point 3/5 — Top-Right Corner" },
    { key: "br", label: "Point 4/5 — Bottom-Right Corner" },
    { key: "bl", label: "Point 5/5 — Bottom-Left Corner" }
  ];

  function sendCmd(obj) {
    if (host) {
      try { host.postMessage(JSON.stringify(obj)); } catch (_) {}
    }
  }

  function showToast(msg, ms = 2400) {
    const bar = document.getElementById("toast-bar");
    bar.textContent = msg;
    bar.classList.remove("hidden");
    clearTimeout(showToast._t);
    showToast._t = setTimeout(() => bar.classList.add("hidden"), ms);
  }

  function hexToRgbTuple(hex) {
    const clean = (hex || "#38bdf8").replace("#", "");
    const h = clean.length === 8 ? clean.slice(2) : clean;
    const n = parseInt(h, 16);
    if (Number.isNaN(n)) return "56, 189, 248";
    return `${(n >> 16) & 255}, ${(n >> 8) & 255}, ${n & 255}`;
  }

  function applyVisualTokens() {
    const root = document.documentElement.style;
    document.body.setAttribute("data-skin", state.skin.toLowerCase() === "material" ? "material" : "glass");
    document.body.setAttribute("data-pure-black", state.pureBlack ? "true" : "false");
    root.setProperty("--glass-blur", `${state.skin.toLowerCase() === "material" ? 0 : state.glassBlur}px`);
    root.setProperty("--glass-alpha", (0.24 + state.glassOpacity * 0.62).toFixed(2));
    document.getElementById("privacy-veil").classList.toggle("hidden", !state.privacy);
    updateCalibrationOverlay();
  }

  function applyPalette(p) {
    if (!p) return;
    const root = document.documentElement.style;
    if (p.PrimaryHex) {
      const hex6 = p.PrimaryHex.length === 9 ? "#" + p.PrimaryHex.slice(3) : p.PrimaryHex;
      root.setProperty("--accent", hex6);
      root.setProperty("--accent-rgb", hexToRgbTuple(hex6));
    }
    if (p.SecondaryHex) {
      const hex6 = p.SecondaryHex.length === 9 ? "#" + p.SecondaryHex.slice(3) : p.SecondaryHex;
      root.setProperty("--accent2", hex6);
      root.setProperty("--accent2-rgb", hexToRgbTuple(hex6));
    }
  }

  function applyCoreSnapshot(s) {
    if (!s) return;
    state.appVersion = s.AppVersion || state.appVersion;
    state.target = s.Target || state.target;
    state.connected = !!s.Connected;
    state.skin = s.ThemeSkin || state.skin;
    state.pureBlack = !!s.PureBlackAmoled;
    state.glassBlur = typeof s.GlassBlurRadius === "number" ? s.GlassBlurRadius : state.glassBlur;
    state.glassOpacity = typeof s.GlassOpacity === "number" ? s.GlassOpacity : state.glassOpacity;
    state.glassStyle = s.GlassBackdropStyle || state.glassStyle;
    state.callMode = s.CallAnswerMode || state.callMode;
    state.gamepad = !!s.GamingGamepadUhid;
    state.layoutLocked = !!s.LayoutLocked;
    state.magicAbsolute = !!s.MagicAbsoluteMode;
    state.magicCalibrated = !!s.MagicCalibrated;
    state.magicCalStep = typeof s.MagicCalibrationStep === "number" ? s.MagicCalibrationStep : -1;
    state.privacy = !!s.PrivacyShieldActive;
    state.superHubCount = s.SuperHubCount || 0;
    state.securitySuite = s.SecuritySuite || state.securitySuite;

    if (s.Palette) applyPalette(s.Palette);
    if (s.Telemetry) {
      const lvl = s.Telemetry.BatteryLevel || 96;
      const tmp = (s.Telemetry.TempC || 28).toFixed(1);
      document.getElementById("bat-pct").textContent = `${lvl}%`;
      document.getElementById("bat-temp").textContent = `${tmp}°C`;
      document.getElementById("bat-src").textContent = s.Telemetry.ChargeSource || "Battery";
      document.getElementById("tb-bat").textContent = `${lvl}% • ${tmp}°C`;
      document.getElementById("bat-ring").style.strokeDashoffset = (251.2 * (1 - lvl / 100)).toFixed(1);
    }

    document.getElementById("di-main").textContent = state.connected ? `Connected • ${state.target || "Android"}` : `SyncFrame ${state.appVersion}`;
    document.getElementById("di-sub").textContent = `${state.securitySuite} • SuperHub (${state.superHubCount})`;
    applyVisualTokens();
    if (state.activeModal === "settings") renderSettingsModal();
    if (state.activeModal === "launcher") renderLauncherModal();
  }

  function updateCalibrationOverlay() {
    const ov = document.getElementById("cal-overlay");
    if (state.magicCalStep < 0 || state.magicCalStep > 4) {
      ov.classList.add("hidden");
      return;
    }
    const cur = CAL_POSITIONS[state.magicCalStep];
    ov.classList.remove("hidden");
    document.getElementById("cal-step-num").textContent = String(state.magicCalStep + 1);
    document.getElementById("cal-instruction").textContent = `${cur.label} — Aim phone steadily and click Capture (or press Volume Down on phone).`;
    document.getElementById("cal-target").setAttribute("data-pos", cur.key);
  }

  // =========================================================================
  // Desktop Rail & Morphing Sheets
  // =========================================================================
  function renderDesktopRail() {
    const rail = document.getElementById("icon-rail");
    const items = [
      { ico: "⚡", lbl: "Launcher", act: () => openModal("launcher") },
      { ico: "📁", lbl: "Files", act: () => openModal("files") },
      { ico: "🎵", lbl: "Audio", act: () => openModal("audio") },
      { ico: "🎯", lbl: "5-Pt Mouse", act: () => { sendCmd({ cmd: "cal_start" }); } },
      { ico: "⚙", lbl: "Settings", act: () => openModal("settings") },
      { ico: "🛡", lbl: "Privacy", act: () => sendCmd({ cmd: "privacy_shield", active: !state.privacy }) },
      { ico: "🖼", lbl: "Wallpapers", act: () => toggleSheet("wallpapers", "left") },
      { ico: "📦", lbl: "SuperHub", act: () => toggleSheet("superhub", "center") }
    ];
    rail.innerHTML = "";
    items.forEach(it => {
      const btn = document.createElement("button");
      btn.className = "desk-tile";
      btn.innerHTML = `<div class="desk-ico">${it.ico}</div><span>${it.lbl}</span>`;
      btn.onclick = it.act;
      rail.appendChild(btn);
    });
  }

  function toggleSheet(tag, align) {
    const sh = document.getElementById("morph-sheet");
    if (state.openSheet === tag) {
      state.openSheet = "";
      sh.classList.add("hidden");
      return;
    }
    state.openSheet = tag;
    sh.setAttribute("data-align", align || "left");
    sh.classList.remove("hidden");

    if (tag === "wallpapers") {
      sh.innerHTML = `
        <div class="row-between"><strong>Lumina Glass & Wallpaper Studio</strong><small>${state.skin}</small></div>
        <div class="chip-row" style="margin-top:10px">
          ${WALLPAPERS.map(w => `<button class="chip-btn ${state.wallpaper === w.file ? "active" : ""}" data-wp="${w.file}">${w.name}</button>`).join("")}
        </div>
        <div class="card-box" style="margin-top:12px">
          <div class="row-between"><span>GPU Glass Blur Radius</span><strong id="qs-blur-val">${state.glassBlur}px</strong></div>
          <input id="qs-blur-sl" type="range" min="0" max="36" value="${state.glassBlur}" />
          <div class="row-between"><span>Frosty Glass Opacity</span><strong id="qs-op-val">${Math.round(state.glassOpacity * 100)}%</strong></div>
          <input id="qs-op-sl" type="range" min="15" max="100" value="${Math.round(state.glassOpacity * 100)}" />
        </div>`;
      sh.querySelectorAll("[data-wp]").forEach(b => b.onclick = () => {
        state.wallpaper = b.dataset.wp;
        document.getElementById("wallpaper-img").style.backgroundImage = `url("https://assets.syncframe/${state.wallpaper}")`;
        toggleSheet("wallpapers", "left"); toggleSheet("wallpapers", "left");
      });
      sh.querySelector("#qs-blur-sl").oninput = e => {
        state.glassBlur = Number(e.target.value);
        sh.querySelector("#qs-blur-val").textContent = `${state.glassBlur}px`;
        applyVisualTokens();
        sendCmd({ cmd: "set_glass_blur", blur: state.glassBlur });
      };
      sh.querySelector("#qs-op-sl").oninput = e => {
        state.glassOpacity = Number(e.target.value) / 100;
        sh.querySelector("#qs-op-val").textContent = `${e.target.value}%`;
        applyVisualTokens();
        sendCmd({ cmd: "set_glass_opacity", opacity: state.glassOpacity });
      };
    } else if (tag === "qs") {
      sh.innerHTML = `
        <div class="row-between"><strong>Lumina Quick Settings</strong><span class="modal-badge">${state.appVersion}</span></div>
        <div class="card-box" style="margin-top:10px">
          <div class="row-between"><span>Workspace Skin</span>
            <div class="chip-row">
              <button class="chip-btn ${state.skin === "Glass" ? "active" : ""}" id="qs-sk-glass">Frosty Glass</button>
              <button class="chip-btn ${state.skin === "Material" ? "active" : ""}" id="qs-sk-mat">Material 3</button>
            </div>
          </div>
          <div class="row-between"><span>Call Answer Route</span>
            <div class="chip-row">
              <button class="chip-btn ${state.callMode === "Phone" ? "active" : ""}" id="qs-call-ph">Phone</button>
              <button class="chip-btn ${state.callMode === "PC" ? "active" : ""}" id="qs-call-pc">PC (HFP)</button>
            </div>
          </div>
          <div class="row-between"><span>5-Point Absolute Air-Mouse</span>
            <button class="chip-btn ${state.magicAbsolute ? "active" : ""}" id="qs-abs-toggle">${state.magicAbsolute ? "ON" : "OFF"}</button>
          </div>
        </div>
        <div class="chip-row" style="margin-top:10px">
          <button class="chip-btn" id="qs-cal-btn">🎯 Calibrate 5 Points</button>
          <button class="chip-btn" id="qs-recenter-btn">⌖ Re-Center</button>
          <button class="chip-btn" id="qs-open-set">⚙ All Settings</button>
        </div>`;
      sh.querySelector("#qs-sk-glass").onclick = () => sendCmd({ cmd: "set_skin", skin: "Glass" });
      sh.querySelector("#qs-sk-mat").onclick = () => sendCmd({ cmd: "set_skin", skin: "Material" });
      sh.querySelector("#qs-call-ph").onclick = () => sendCmd({ cmd: "set_call_mode", mode: "Phone" });
      sh.querySelector("#qs-call-pc").onclick = () => sendCmd({ cmd: "set_call_mode", mode: "PC" });
      sh.querySelector("#qs-abs-toggle").onclick = () => sendCmd({ cmd: "set_magic_absolute", enabled: !state.magicAbsolute });
      sh.querySelector("#qs-cal-btn").onclick = () => { toggleSheet("qs", "right"); sendCmd({ cmd: "cal_start" }); };
      sh.querySelector("#qs-recenter-btn").onclick = () => { sendCmd({ cmd: "cal_recenter" }); showToast("Air-Mouse center realigned"); };
      sh.querySelector("#qs-open-set").onclick = () => { toggleSheet("qs", "right"); openModal("settings"); };
    } else if (tag === "superhub") {
      sh.innerHTML = `
        <div class="row-between"><strong>Lumina SuperHub Shelf</strong><small>${state.superHubCount} item(s)</small></div>
        <div class="chip-row" style="margin-top:10px">
          <input id="hub-in" type="text" placeholder="Add note or URL to SuperHub..." style="flex:1;padding:7px 10px;border-radius:10px;border:1px solid rgba(255,255,255,0.16);background:rgba(0,0,0,0.3);color:#fff" />
          <button class="primary-pill" id="hub-add">Add</button>
          <button class="chip-btn" id="hub-clr">Clear</button>
        </div>`;
      sh.querySelector("#hub-add").onclick = () => {
        const v = sh.querySelector("#hub-in").value.trim();
        if (v) { sendCmd({ cmd: "superhub_add", text: v }); sh.querySelector("#hub-in").value = ""; showToast("Added to SuperHub"); }
      };
      sh.querySelector("#hub-clr").onclick = () => { sendCmd({ cmd: "superhub_clear" }); showToast("SuperHub cleared"); };
    } else {
      sh.innerHTML = `
        <div class="row-between"><strong>Lumina App Launcher</strong><small>scrcpy v5.2</small></div>
        <div class="chip-row" style="margin-top:10px">
          <button class="chip-btn" id="app-desk">🖥 Launch DeX Desktop</button>
          <button class="chip-btn" id="app-aud">🎵 Launch Audio Bridge</button>
          <button class="chip-btn" id="app-stop">⏹ Stop scrcpy</button>
        </div>`;
      sh.querySelector("#app-desk").onclick = () => { sendCmd({ cmd: "launch_mode", mode: "Desktop" }); showToast("Launching scrcpy 5.2 Desktop..."); };
      sh.querySelector("#app-aud").onclick = () => { sendCmd({ cmd: "launch_mode", mode: "Audio" }); showToast("Launching Wi-Fi Audio Bridge..."); };
      sh.querySelector("#app-stop").onclick = () => { sendCmd({ cmd: "stop_scrcpy" }); showToast("Stopped scrcpy"); };
    }
  }

  // =========================================================================
  // Full Multi-View Modals (Launcher / Files / Audio / 5-Tab Settings)
  // =========================================================================
  function openModal(kind) {
    state.activeModal = kind;
    state.openSheet = "";
    document.getElementById("morph-sheet").classList.add("hidden");
    document.getElementById("modal-backdrop").classList.remove("hidden");
    if (kind === "launcher") { sendCmd({ cmd: "discover_devices" }); renderLauncherModal(); }
    else if (kind === "files") { sendCmd({ cmd: "list_files", dir: state.currentDir }); renderFilesModal(); }
    else if (kind === "audio") renderAudioModal();
    else if (kind === "settings") renderSettingsModal();
  }

  function closeModal() {
    state.activeModal = "";
    document.getElementById("modal-backdrop").classList.add("hidden");
  }

  function renderLauncherModal() {
    document.getElementById("modal-title").textContent = "Multi-Device Command Deck (.NET 10)";
    document.getElementById("modal-badge").textContent = state.appVersion;
    const body = document.getElementById("modal-body");
    const devHtml = state.devices.length
      ? state.devices.map(d => `<button class="chip-btn ${state.target === d.Serial ? "active" : ""}" data-dev="${d.Serial}">${d.IsTcpIp ? "📶" : "🔌"} ${d.Model || d.Serial} (${d.State})</button>`).join("")
      : `<span style="font-size:12px;color:var(--text-muted)">No ADB devices detected yet — connect USB or Wi-Fi Debugging and click Scan.</span>`;
    body.innerHTML = `
      <div class="card-box">
        <div class="row-between"><strong>Detected Android Devices (Direct ADB Port 5037)</strong><button class="chip-btn" id="btn-rescan">↻ Scan ADB</button></div>
        <div class="chip-row">${devHtml}</div>
        <small style="color:var(--text-muted)">PC RAM: ${state.pcRamPct}% • scrcpy 5.2 Binaries: ${state.hasBinaries ? "Ready" : "Place in app/bin/"}</small>
      </div>
      <div class="chip-row">
        <button class="primary-pill" id="m-go-dex">🖥 Launch DeX Workspace</button>
        <button class="chip-btn" id="m-go-audio">🎵 Launch Audio Bridge</button>
        <button class="chip-btn" id="m-go-files">📁 Open File Explorer</button>
        <button class="chip-btn" id="m-go-cal">🎯 5-Point Magic Mouse</button>
      </div>`;
    body.querySelector("#btn-rescan").onclick = () => sendCmd({ cmd: "discover_devices" });
    body.querySelectorAll("[data-dev]").forEach(b => b.onclick = () => { sendCmd({ cmd: "set_target", target: b.dataset.dev }); showToast(`Selected ${b.dataset.dev}`); });
    body.querySelector("#m-go-dex").onclick = () => { sendCmd({ cmd: "launch_mode", mode: "Desktop" }); closeModal(); };
    body.querySelector("#m-go-audio").onclick = () => { sendCmd({ cmd: "launch_mode", mode: "Audio" }); closeModal(); };
    body.querySelector("#m-go-files").onclick = () => openModal("files");
    body.querySelector("#m-go-cal").onclick = () => { closeModal(); sendCmd({ cmd: "cal_start" }); };
  }

  function renderFilesModal() {
    document.getElementById("modal-title").textContent = `File Explorer — ${state.currentDir}`;
    document.getElementById("modal-badge").textContent = "DIRECT ADB SYNC";
    const body = document.getElementById("modal-body");
    const rows = state.files.length
      ? state.files.map(f => `<div class="file-row" data-path="${f.FullPath}" data-dir="${f.IsDirectory}"><span>${f.IsDirectory ? "📁" : "📄"}</span><span>${f.Name}</span><small style="text-align:right;color:var(--text-muted)">${f.IsDirectory ? "DIR" : Math.round(f.SizeBytes / 1024) + " KB"}</small></div>`).join("")
      : `<div style="padding:18px;text-align:center;color:var(--text-muted);font-size:12.5px">Select a connected device in Launcher to browse phone storage live.</div>`;
    body.innerHTML = `
      <div class="chip-row">
        <button class="chip-btn" data-nav="/sdcard">SDCard</button>
        <button class="chip-btn" data-nav="/sdcard/Download">Download</button>
        <button class="chip-btn" data-nav="/sdcard/DCIM/Camera">Camera</button>
        <button class="chip-btn" data-nav="/sdcard/Music">Music</button>
      </div>
      <div class="card-box" style="max-height:360px;overflow-y:auto">${rows}</div>`;
    body.querySelectorAll("[data-nav]").forEach(b => b.onclick = () => {
      state.currentDir = b.dataset.nav;
      sendCmd({ cmd: "list_files", dir: state.currentDir });
    });
    body.querySelectorAll(".file-row").forEach(r => r.onclick = () => {
      if (r.dataset.dir === "true") {
        state.currentDir = r.dataset.path;
        sendCmd({ cmd: "list_files", dir: state.currentDir });
      }
    });
  }

  function renderAudioModal() {
    document.getElementById("modal-title").textContent = "Pro Audio Studio & Bilingual Lyrics";
    document.getElementById("modal-badge").textContent = "LOSSLESS";
    const body = document.getElementById("modal-body");
    body.innerHTML = `
      <div class="card-box">
        <div class="row-between"><strong>Chromatic Cover Sync Palette</strong>
          <div class="chip-row">
            <button class="chip-btn" data-seed="#38BDF8">Cyan</button>
            <button class="chip-btn" data-seed="#A855F7">Violet</button>
            <button class="chip-btn" data-seed="#F59E0B">Amber</button>
            <button class="chip-btn" data-seed="#10B981">Emerald</button>
            <button class="chip-btn" data-seed="#F43F5E">Crimson</button>
          </div>
        </div>
        <p style="font-size:12px;color:var(--text-muted)">Powered by .NET 10 LrcBilingualParser & AboveNormal scrcpy 5.2 audio stream.</p>
      </div>`;
    body.querySelectorAll("[data-seed]").forEach(b => b.onclick = () => sendCmd({ cmd: "set_cover_seed", hex: b.dataset.seed }));
  }

  function renderSettingsModal() {
    document.getElementById("modal-title").textContent = "SyncFrame 5-Tab Settings (2-Way Instant Sync)";
    document.getElementById("modal-badge").textContent = "LIVE SYNC";
    const body = document.getElementById("modal-body");
    const tabs = ["General & Glass", "DeX & scrcpy 5.2", "Audio & Calls", "Magic Mouse 5-Pt", "Security"];
    let pane = "";
    if (state.settingsTab === 0) {
      pane = `
        <div class="card-box">
          <div class="row-between"><span>Workspace Skin</span>
            <div class="chip-row">
              <button class="chip-btn ${state.skin === "Glass" ? "active" : ""}" id="s-sk-g">Frosty Glass</button>
              <button class="chip-btn ${state.skin === "Material" ? "active" : ""}" id="s-sk-m">Material 3</button>
            </div>
          </div>
          <div class="row-between"><span>Pure Black OLED (#000000)</span><button class="chip-btn ${state.pureBlack ? "active" : ""}" id="s-pb">${state.pureBlack ? "ON" : "OFF"}</button></div>
          <div class="row-between"><span>GPU Backdrop Blur Radius</span><strong>${state.glassBlur}px</strong></div>
          <input id="s-blur" type="range" min="0" max="36" value="${state.glassBlur}" />
          <div class="row-between"><span>Glass Opacity</span><strong>${Math.round(state.glassOpacity * 100)}%</strong></div>
          <input id="s-op" type="range" min="15" max="100" value="${Math.round(state.glassOpacity * 100)}" />
        </div>`;
    } else if (state.settingsTab === 1) {
      pane = `<div class="card-box"><div class="row-between"><span>Active Engine</span><strong>scrcpy v5.2 (--vd-desktop-mode)</strong></div><div class="row-between"><span>Desktop Layout Lock</span><button class="chip-btn ${state.layoutLocked ? "active" : ""}" id="s-lock">${state.layoutLocked ? "Locked" : "Unlocked"}</button></div></div>`;
    } else if (state.settingsTab === 2) {
      pane = `<div class="card-box"><div class="row-between"><span>Call Answer Route</span><div class="chip-row"><button class="chip-btn ${state.callMode === "Phone" ? "active" : ""}" id="s-c-ph">Phone</button><button class="chip-btn ${state.callMode === "PC" ? "active" : ""}" id="s-c-pc">PC (HFP)</button></div></div></div>`;
    } else if (state.settingsTab === 3) {
      pane = `
        <div class="card-box">
          <div class="row-between"><span>5-Point Absolute Air-Mouse Mode</span><button class="chip-btn ${state.magicAbsolute ? "active" : ""}" id="s-m-abs">${state.magicAbsolute ? "ON (Absolute)" : "OFF (Relative)"}</button></div>
          <div class="row-between"><span>Calibration Status</span><strong>${state.magicCalibrated ? "✓ 5-Point Calibrated" : "Not Calibrated Yet"}</strong></div>
          <div class="chip-row">
            <button class="primary-pill" id="s-m-cal">🎯 Start 5-Point Calibration</button>
            <button class="chip-btn" id="s-m-rec">⌖ Re-Center</button>
          </div>
        </div>`;
    } else {
      pane = `<div class="card-box"><div class="row-between"><span>Post-Quantum Cipher Suite</span><strong>${state.securitySuite}</strong></div><div class="row-between"><span>Privacy Shield (Ctrl+Alt+P)</span><button class="chip-btn" id="s-priv">${state.privacy ? "Active" : "Off"}</button></div><small style="color:var(--text-muted)">Dual Licensed under GNU AGPLv3 / Commercial License (see LICENSE, NOTICE & TRADEMARK.md).</small></div>`;
    }

    body.innerHTML = `<div class="tabs-bar">${tabs.map((t, i) => `<button class="tab-btn ${state.settingsTab === i ? "active" : ""}" data-tab="${i}">${t}</button>`).join("")}</div>${pane}`;
    body.querySelectorAll("[data-tab]").forEach(b => b.onclick = () => { state.settingsTab = Number(b.dataset.tab); renderSettingsModal(); });
    const g = body.querySelector("#s-sk-g"); if (g) g.onclick = () => sendCmd({ cmd: "set_skin", skin: "Glass" });
    const m = body.querySelector("#s-sk-m"); if (m) m.onclick = () => sendCmd({ cmd: "set_skin", skin: "Material" });
    const pb = body.querySelector("#s-pb"); if (pb) pb.onclick = () => sendCmd({ cmd: "set_pure_black", enabled: !state.pureBlack });
    const bl = body.querySelector("#s-blur"); if (bl) bl.oninput = e => sendCmd({ cmd: "set_glass_blur", blur: Number(e.target.value) });
    const op = body.querySelector("#s-op"); if (op) op.oninput = e => sendCmd({ cmd: "set_glass_opacity", opacity: Number(e.target.value) / 100 });
    const lk = body.querySelector("#s-lock"); if (lk) lk.onclick = () => sendCmd({ cmd: "set_layout_lock", locked: !state.layoutLocked });
    const cph = body.querySelector("#s-c-ph"); if (cph) cph.onclick = () => sendCmd({ cmd: "set_call_mode", mode: "Phone" });
    const cpc = body.querySelector("#s-c-pc"); if (cpc) cpc.onclick = () => sendCmd({ cmd: "set_call_mode", mode: "PC" });
    const ma = body.querySelector("#s-m-abs"); if (ma) ma.onclick = () => sendCmd({ cmd: "set_magic_absolute", enabled: !state.magicAbsolute });
    const mcal = body.querySelector("#s-m-cal"); if (mcal) mcal.onclick = () => { closeModal(); sendCmd({ cmd: "cal_start" }); };
    const mrec = body.querySelector("#s-m-rec"); if (mrec) mrec.onclick = () => { sendCmd({ cmd: "cal_recenter" }); showToast("Re-centered Air Mouse"); };
    const pr = body.querySelector("#s-priv"); if (pr) pr.onclick = () => sendCmd({ cmd: "privacy_shield", active: !state.privacy });
  }

  // =========================================================================
  // Clock & Events Wiring
  // =========================================================================
  function tickClock() {
    const now = new Date();
    const s = now.getSeconds(), m = now.getMinutes(), h = now.getHours();
    document.getElementById("hand-sec").style.transform = `rotate(${s * 6}deg)`;
    document.getElementById("hand-min").style.transform = `rotate(${m * 6 + s * 0.1}deg)`;
    document.getElementById("hand-hour").style.transform = `rotate(${(h % 12) * 30 + m * 0.5}deg)`;
    document.getElementById("tb-time").textContent = now.toLocaleTimeString([], { hour: "2-digit", minute: "2-digit" });
    document.getElementById("tb-date").textContent = now.toLocaleDateString();
  }

  document.getElementById("btn-apps").onclick = () => toggleSheet("apps", "left");
  document.getElementById("btn-launcher").onclick = () => openModal("launcher");
  document.getElementById("btn-files").onclick = () => openModal("files");
  document.getElementById("btn-audio").onclick = () => openModal("audio");
  document.getElementById("btn-wallpapers").onclick = () => toggleSheet("wallpapers", "left");
  document.getElementById("btn-settings").onclick = () => openModal("settings");
  document.getElementById("btn-qs").onclick = () => toggleSheet("qs", "right");
  document.getElementById("btn-cal").onclick = () => sendCmd({ cmd: "cal_start" });
  document.getElementById("btn-privacy").onclick = () => sendCmd({ cmd: "privacy_shield", active: !state.privacy });
  document.getElementById("btn-disable-privacy").onclick = () => sendCmd({ cmd: "privacy_shield", active: false });
  document.getElementById("btn-dock-pos").onclick = () => {
    const next = document.body.getAttribute("data-dock") === "top" ? "bottom" : "top";
    document.body.setAttribute("data-dock", next);
  };
  document.getElementById("dynamic-island").onclick = () => toggleSheet("superhub", "center");
  document.getElementById("modal-close").onclick = closeModal;
  document.getElementById("cal-btn-capture").onclick = () => sendCmd({ cmd: "cal_capture" });
  document.getElementById("cal-btn-cancel").onclick = () => sendCmd({ cmd: "cal_cancel" });

  document.getElementById("omni-engine-btn").onclick = () => {
    state.engineIdx = (state.engineIdx + 1) % ENGINES.length;
    document.getElementById("omni-engine-btn").textContent = ENGINES[state.engineIdx].label;
  };
  const runSearch = () => {
    const q = document.getElementById("omni-input").value.trim();
    if (q) window.open(ENGINES[state.engineIdx].url + encodeURIComponent(q), "_blank");
  };
  document.getElementById("omni-go-btn").onclick = runSearch;
  document.getElementById("omni-input").onkeydown = e => { if (e.key === "Enter") runSearch(); };

  window.addEventListener("keydown", e => {
    if (e.key === "Escape") { closeModal(); state.openSheet = ""; document.getElementById("morph-sheet").classList.add("hidden"); }
  });

  if (host) {
    host.addEventListener("message", ev => {
      const msg = typeof ev.data === "string" ? JSON.parse(ev.data) : ev.data;
      if (!msg) return;
      if (msg.type === "state") applyCoreSnapshot(msg.payload);
      else if (msg.type === "devices") {
        state.devices = msg.devices || [];
        state.hasBinaries = !!msg.hasBinaries;
        state.pcRamPct = msg.pcRamPct || 0;
        if (state.activeModal === "launcher") renderLauncherModal();
      } else if (msg.type === "files_list") {
        state.currentDir = msg.dir || state.currentDir;
        state.files = msg.items || [];
        if (state.activeModal === "files") renderFilesModal();
      } else if (msg.AppVersion) {
        applyCoreSnapshot(msg);
      }
    });
  }

  renderDesktopRail();
  applyVisualTokens();
  tickClock();
  setInterval(tickClock, 1000);
  sendCmd({ cmd: "get_state" });
  sendCmd({ cmd: "discover_devices" });
})();
