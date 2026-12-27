(function () {
  const isHost = !!(window.chrome && window.chrome.webview);
  const state = {
    playing: true,
    volume: 82,
    dockPos: "bottom",
    openSheet: "",
    engineIdx: 0,
    engines: [
      { label: "G Google", url: "https://www.google.com/search?q=" },
      { label: "✦ Gemini", url: "https://gemini.google.com/app?q=" },
      { label: "✦ Perplexity", url: "https://www.perplexity.ai/search?q=" },
      { label: "✦ ChatGPT", url: "https://chatgpt.com/?q=" }
    ],
    tracks: [
      { title: "Bird Set Free", artist: "Sia", lyric: "♪ I don't care if I sing off key...", primary: "#f59e0b", secondary: "#ec4899" },
      { title: "MIDDLE OF THE NIGHT", artist: "Elley Duhé", lyric: "♪ Summon you in the middle of the night...", primary: "#22c55e", secondary: "#06b6d4" },
      { title: "Starlight", artist: "Muse", lyric: "♪ Hold you in my arms, I just wanted to hold...", primary: "#38bdf8", secondary: "#8b5cf6" },
      { title: "Blinding Lights", artist: "The Weeknd", lyric: "♪ I said, ooh, I'm blinded by the lights...", primary: "#fb7185", secondary: "#f97316" }
    ],
    trackIdx: 0,
    openApps: [
      { pkg: "org.telegram.messenger", label: "Telegram", initials: "TG", color: "#0088cc" },
      { pkg: "com.oceanwing.soundcore", label: "Soundcore", initials: "SC", color: "#2563eb" },
      { pkg: "com.aimp.player", label: "AIMP", initials: "AI", color: "#f59e0b" }
    ]
  };

  function postCmd(obj) {
    if (isHost) {
      window.chrome.webview.postMessage(JSON.stringify(obj));
    }
  }

  function applyChromaticPalette(primary, secondary) {
    document.documentElement.style.setProperty("--accent-primary", primary);
    document.documentElement.style.setProperty("--accent-secondary", secondary);
  }

  function renderTrack() {
    const tr = state.tracks[state.trackIdx];
    document.getElementById("card-title").textContent = tr.title;
    document.getElementById("card-artist").textContent = tr.artist;
    document.getElementById("card-lyric").textContent = tr.lyric;
    document.getElementById("di-main").textContent = tr.title;
    document.getElementById("di-sub").textContent = tr.artist + " • Scroll = Volume";
    document.getElementById("card-play").textContent = state.playing ? "⏸" : "▶";
    document.getElementById("di-play").textContent = state.playing ? "⏸" : "▶";
    document.body.classList.toggle("paused", !state.playing);
    applyChromaticPalette(tr.primary, tr.secondary);
  }

  // Build Left 2x4 System Icon Rail
  const sysIcons = [
    ["Mirror", "📱", "#2563eb"], ["Audio", "🎧", "#7c3aed"],
    ["Files", "📁", "#0ea5e9"], ["Webcam", "📷", "#10b981"],
    ["Phone", "📞", "#0284c7"], ["Contacts", "👤", "#3b82f6"],
    ["Messages", "💬", "#06b6d4"], ["Settings", "⚙", "#64748b"]
  ];
  const rail = document.getElementById("icon-rail");
  sysIcons.forEach(([name, glyph, bg]) => {
    const d = document.createElement("div");
    d.className = "desk-icon";
    d.innerHTML = `<div class="squircle" style="background:linear-gradient(145deg,${bg},#0f172a)">${glyph}</div><span>${name}</span>`;
    d.onclick = () => postCmd({ cmd: "launch_app", pkg: "SYNCFRAME:" + name, label: name });
    rail.appendChild(d);
  });

  // Render In-Place Morphing Active App Bubble
  function renderAppBubble() {
    const host = document.getElementById("app-bubble-items");
    host.innerHTML = "";
    state.openApps.forEach((a) => {
      const el = document.createElement("div");
      el.className = "mini-app";
      el.style.background = a.color;
      el.textContent = a.initials;
      el.title = a.label + " (Click to focus)";
      el.onclick = (e) => { e.stopPropagation(); postCmd({ cmd: "focus_app", pkg: a.pkg }); };
      host.appendChild(el);
    });
    document.getElementById("app-count-badge").textContent = String(state.openApps.length);
  }
  renderAppBubble();

  // Unified Omni-Search Engine Switcher
  const engBtn = document.getElementById("omni-engine-btn");
  const omniIn = document.getElementById("omni-input");
  engBtn.onclick = () => {
    state.engineIdx = (state.engineIdx + 1) % state.engines.length;
    engBtn.textContent = state.engines[state.engineIdx].label;
  };
  function runSearch() {
    const q = omniIn.value.trim();
    if (!q) return;
    window.open(state.engines[state.engineIdx].url + encodeURIComponent(q), "_blank");
    omniIn.value = "";
  }
  document.getElementById("omni-go-btn").onclick = runSearch;
  omniIn.addEventListener("keydown", (e) => { if (e.key === "Enter") runSearch(); });

  // Media Controls
  document.querySelectorAll("[data-media]").forEach((btn) => {
    btn.onclick = (e) => {
      e.stopPropagation();
      const act = btn.getAttribute("data-media");
      if (act === "play_pause") state.playing = !state.playing;
      else if (act === "next") { state.trackIdx = (state.trackIdx + 1) % state.tracks.length; state.playing = true; }
      else if (act === "prev") { state.trackIdx = (state.trackIdx - 1 + state.tracks.length) % state.tracks.length; state.playing = true; }
      renderTrack();
      postCmd({ cmd: "media_control", action: act });
    };
  });

  // Dynamic Island Scroll Volume HUD
  let volTimer = null;
  document.getElementById("dynamic-island").addEventListener("wheel", (e) => {
    e.preventDefault();
    const delta = e.deltaY < 0 ? 5 : -5;
    state.volume = Math.max(0, Math.min(100, state.volume + delta));
    document.getElementById("di-text").classList.add("hidden");
    document.getElementById("di-controls").classList.add("hidden");
    document.getElementById("di-vol-hud").classList.remove("hidden");
    document.getElementById("di-vol-pct").textContent = (state.volume === 0 ? "🔇 " : "🔊 ") + state.volume + "%";
    document.getElementById("di-vol-fill").style.width = state.volume + "%";
    postCmd({ cmd: "step_volume", delta: delta > 0 ? 1 : -1 });
    clearTimeout(volTimer);
    volTimer = setTimeout(() => {
      document.getElementById("di-vol-hud").classList.add("hidden");
      document.getElementById("di-text").classList.remove("hidden");
      document.getElementById("di-controls").classList.remove("hidden");
    }, 1500);
  }, { passive: false });

  // Left Water-Droplet Notification Demo
  let dropTimer = null;
  document.getElementById("btn-sim-notif").onclick = () => {
    const droplet = document.getElementById("music-droplet");
    droplet.classList.remove("hidden");
    document.getElementById("di-main").textContent = "Telegram • New Message";
    document.getElementById("di-sub").textContent = "OTP Code: 849201 (Click to open)";
    clearTimeout(dropTimer);
    dropTimer = setTimeout(() => {
      droplet.classList.add("hidden");
      renderTrack();
    }, 4500);
  };
  document.getElementById("music-droplet").onclick = () => toggleSheet("wallpapers", "center");

  // Top / Bottom Dock Toggle
  document.getElementById("btn-dock-pos").onclick = () => {
    state.dockPos = state.dockPos === "bottom" ? "top" : "bottom";
    document.body.setAttribute("data-dock", state.dockPos);
    postCmd({ cmd: "set_dock_position", pos: state.dockPos === "top" ? "Top" : "Bottom" });
  };

  // Morphing Sheet Controller (Toggle-to-Close!)
  const sheet = document.getElementById("morph-sheet");
  function toggleSheet(tag, align) {
    if (state.openSheet === tag) {
      state.openSheet = "";
      sheet.classList.add("hidden");
      return;
    }
    state.openSheet = tag;
    sheet.setAttribute("data-align", align);
    if (tag === "wallpapers") {
      sheet.innerHTML = `
        <div class="sheet-title">🖼 Lumina Glass Wallpaper & Live Music Chromatics</div>
        <div class="wp-grid" style="grid-template-columns:repeat(2,1fr)">
          <div class="wp-card" data-wp="dex_wp_logo.png" data-key="DEFAULT"><div class="wp-thumb" style="background-image:url('../../../app/assets/dex_wp_logo.png')"></div><span>SyncFrame Glass</span></div>
          <div class="wp-card" data-wp="dex_wp_rose.jpg" data-key="GLASS_ROSE"><div class="wp-thumb" style="background-image:url('../../../app/assets/dex_wp_rose.jpg')"></div><span>Crystal Rose</span></div>
          <div class="wp-card" data-wp="dex_wp_feather.jpg" data-key="GLASS_FEATHER"><div class="wp-thumb" style="background-image:url('../../../app/assets/dex_wp_feather.jpg')"></div><span>Crystal Wings</span></div>
          <div class="wp-card" data-wp="dex_wp_owl.jpg" data-key="GLASS_OWL"><div class="wp-thumb" style="background-image:url('../../../app/assets/dex_wp_owl.jpg')"></div><span>Crystal Owl</span></div>
        </div>
        <div style="font-size:11px;color:#b8c7e0">Test Live Album-Art Chromatic Mood:</div>
        <div class="swatch-row">
          <button class="swatch" style="background:#f59e0b" data-tr="0">Amber (Sia)</button>
          <button class="swatch" style="background:#16a34a" data-tr="1">Emerald (Elley)</button>
          <button class="swatch" style="background:#0284c7" data-tr="2">Azure (Muse)</button>
          <button class="swatch" style="background:#e11d48" data-tr="3">Crimson (Weeknd)</button>
        </div>
        <div style="margin-top:10px;display:flex;align-items:center;justify-content:space-between;font-size:11px;color:#b8c7e0">
          <span>Frosty Glass Opacity</span><span id="glass-op-val">50%</span>
        </div>
        <input id="glass-op-slider" type="range" min="15" max="100" value="50" style="width:100%;margin-top:4px" />`;
      sheet.querySelectorAll(".wp-card").forEach((c) => {
        c.onclick = () => {
          document.getElementById("wallpaper-img").style.backgroundImage = `url('../../../app/assets/${c.dataset.wp}')`;
          postCmd({ cmd: "set_wallpaper", key: c.dataset.key });
        };
      });
      sheet.querySelectorAll(".swatch").forEach((b) => {
        b.onclick = () => { state.trackIdx = Number(b.dataset.tr); state.playing = true; renderTrack(); };
      });
    } else if (tag === "apps") {
      sheet.innerHTML = `<div class="sheet-title">⊞ All Phone Apps (Hybrid WebView2 Pilot)</div><div class="apps-grid">` +
        state.openApps.map((a) => `<div class="desk-icon" data-pkg="${a.pkg}"><div class="squircle" style="background:${a.color}">${a.initials}</div><span>${a.label}</span></div>`).join("") + `</div>`;
      sheet.querySelectorAll("[data-pkg]").forEach((el) => {
        el.onclick = () => { postCmd({ cmd: "launch_app", pkg: el.dataset.pkg, label: el.textContent }); toggleSheet("apps", "left"); };
      });
    } else {
      sheet.innerHTML = `<div class="sheet-title">⚙ Quick Controls (Hybrid Pilot)</div><p style="font-size:12px;color:#cbd5e1;line-height:1.6">Connected to SyncFrame Core Protocol v1.0.<br/>All glass blurs & caustics run natively on GPU at 60 FPS.</p>`;
    }
    sheet.classList.remove("hidden");
  }

  document.getElementById("btn-apps").onclick = () => toggleSheet("apps", "left");
  document.getElementById("btn-wallpapers").onclick = () => toggleSheet("wallpapers", "left");
  document.getElementById("btn-qs").onclick = () => toggleSheet("qs", "right");
  document.getElementById("dynamic-island").onclick = () => toggleSheet("wallpapers", "center");
  document.getElementById("desktop-canvas").onclick = (e) => { if (e.target.id === "desktop-canvas" && state.openSheet) toggleSheet(state.openSheet, "left"); };

  // Live Clock Tick
  function updateClock() {
    const d = new Date();
    const s = d.getSeconds(), m = d.getMinutes(), h = d.getHours() % 12;
    document.getElementById("hand-sec").style.transform = `rotate(${s * 6}deg)`;
    document.getElementById("hand-min").style.transform = `rotate(${(m + s / 60) * 6}deg)`;
    document.getElementById("hand-hour").style.transform = `rotate(${(h + m / 60) * 30}deg)`;
    document.getElementById("tb-time").textContent = d.toLocaleTimeString([], { hour: "numeric", minute: "2-digit" });
    document.getElementById("tb-date").textContent = d.toLocaleDateString();
  }
  updateClock();
  setInterval(updateClock, 1000);

  // Receive Live Snapshots from C# SyncFrameCoreBridge when hosted in WebView2!
  if (isHost) {
    window.chrome.webview.addEventListener("message", (ev) => {
      try {
        const snap = typeof ev.data === "string" ? JSON.parse(ev.data) : ev.data;
        if (snap && snap.Chromatics) {
          applyChromaticPalette(snap.Chromatics.PrimaryHex.replace(/^#FF/i, "#"), snap.Chromatics.SecondaryHex.replace(/^#FF/i, "#"));
        }
        if (snap && snap.Media && snap.Media.Active) {
          document.getElementById("card-title").textContent = snap.Media.Title;
          document.getElementById("card-artist").textContent = snap.Media.Artist;
          document.getElementById("di-main").textContent = snap.Media.Title;
          state.playing = !!snap.Media.IsPlaying;
          document.body.classList.toggle("paused", !state.playing);
        }
        if (snap && snap.ThemeSkin) {
          document.body.setAttribute("data-skin", snap.ThemeSkin.toLowerCase());
        }
        if (snap && Array.isArray(snap.OpenWindows) && snap.OpenWindows.length > 0) {
          state.openApps = snap.OpenWindows.map((w) => ({
            pkg: w.PackageName || "",
            label: w.Label || w.PackageName || "App",
            initials: (w.Label || "AP").slice(0, 2).toUpperCase(),
            color: "#2563eb"
          }));
          renderAppBubble();
        }
        if (snap && Array.isArray(snap.Notifications) && snap.Notifications.length > 0) {
          const topN = snap.Notifications[0];
          if (topN && topN.AppName) {
            document.getElementById("di-sub").textContent = topN.AppName + (topN.OtpCode ? (" • OTP " + topN.OtpCode) : "");
          }
        }
      } catch (_) {}
    });
    postCmd({ cmd: "get_state" });
  }

  renderTrack();
})();


// Phase 1 Core Bridge: Call Answer Route ("Phone" | "PC") + Live State Push v2
window.syncFrameSetCallMode = function(mode) {
  callAnswerMode = (mode === "PC") ? "PC" : "Phone";
  if (window.chrome && window.chrome.webview) {
    window.chrome.webview.postMessage(JSON.stringify({ cmd: "set_call_mode", mode: callAnswerMode }));
  }
};
if (window.chrome && window.chrome.webview) {
  window.chrome.webview.addEventListener("message", function(ev) {
    try {
      const st = (typeof ev.data === "string") ? JSON.parse(ev.data) : ev.data;
      if (!st) return;
      if (st.Chromatics && st.Chromatics.PrimaryHex) {
        const p = "#" + st.Chromatics.PrimaryHex.replace(/^#([0-9A-Fa-f]{2})?/, "");
        const s = st.Chromatics.SecondaryHex ? ("#" + st.Chromatics.SecondaryHex.replace(/^#([0-9A-Fa-f]{2})?/, "")) : p;
        document.documentElement.style.setProperty("--accent-primary", p);
        document.documentElement.style.setProperty("--accent-secondary", s);
      }
      if (st.CallAnswerMode) callAnswerMode = st.CallAnswerMode;
    } catch (_) {}
  });
}

window.syncFrameSetGlassBlur = function(px) {
  const clamped = Math.max(0, Math.min(36, Number(px) || 24));
  document.documentElement.style.setProperty("--glass-blur", clamped + "px");
  if (window.chrome && window.chrome.webview) {
    window.chrome.webview.postMessage(JSON.stringify({ cmd: "set_glass_blur", blur: clamped }));
  }
};
window.syncFrameSetLayoutLock = function(locked) {
  document.body.dataset.layoutLocked = locked ? "true" : "false";
  if (window.chrome && window.chrome.webview) {
    window.chrome.webview.postMessage(JSON.stringify({ cmd: "set_layout_lock", locked: !!locked }));
  }
};
