using System;
using System.Collections.Generic;
using System.Web.Script.Serialization;
using SyncFrame.Core.Adb;
using SyncFrame.Core.Bridge;
using SyncFrame.Core.Models;

namespace SyncFrame.Services
{
    /// <summary>
    /// Stage 3 Core / Protocol Boundary Service (Zero WPF UI Dependency!).
    /// Exposes a deterministic JSON Command & State Bridge so any modern frontend
    /// (WebView2 Hybrid Pilot, WinUI 3, or WPF) interacts with SyncFrame's ADB, scrcpy,
    /// Companion, Chromatic, and Audio services through a single clean contract.
    /// </summary>
    public sealed class SyncFrameCoreBridge
    {
        private readonly object _lock = new object();
        private readonly AppConfig _cfg;
        private readonly string _cfgPath;
        private readonly AdbRunner _adb;
        private readonly string _target;
        private readonly Func<string, string, string, bool> _onLaunchApp;
        private readonly Action<string> _onFocusApp;
        private readonly Action<string> _onCloseApp;
        private readonly Action<string> _onSetWallpaper;
        private readonly Action<string> _onSetDockPos;
        private readonly Action<long> _onMediaSeek;
        private readonly Action<string> _onMediaControl;
        private readonly Action<int> _onStepVolume;
        private readonly Action _onToggleScreenOff;

        private WorkspaceStateSnapshot _state = new WorkspaceStateSnapshot();

        public event Action<string> StateJsonUpdated;

        public SyncFrameCoreBridge(
            AppConfig cfg,
            string cfgPath,
            AdbRunner adb,
            string target,
            Func<string, string, string, bool> onLaunchApp = null,
            Action<string> onFocusApp = null,
            Action<string> onCloseApp = null,
            Action<string> onSetWallpaper = null,
            Action<string> onSetDockPos = null,
            Action<long> onMediaSeek = null,
            Action<string> onMediaControl = null,
            Action<int> onStepVolume = null,
            Action onToggleScreenOff = null)
        {
            _cfg = cfg ?? new AppConfig();
            _cfgPath = cfgPath ?? "";
            _adb = adb;
            _target = target ?? "";
            _onLaunchApp = onLaunchApp;
            _onFocusApp = onFocusApp;
            _onCloseApp = onCloseApp;
            _onSetWallpaper = onSetWallpaper;
            _onSetDockPos = onSetDockPos;
            _onMediaSeek = onMediaSeek;
            _onMediaControl = onMediaControl;
            _onStepVolume = onStepVolume;
            _onToggleScreenOff = onToggleScreenOff;

            _state.ThemeSkin = _cfg.Theme;
            _state.DockPosition = _cfg.DexWorkspaceDockPos;
            _state.AudioRoute = _cfg.AudioRoute;
            _state.CallAnswerMode = _cfg.CallAnswerMode;
            _state.AppDpi = _cfg.DexAppDpi;
            _state.Chromatics.WallpaperKey = _cfg.DexWallpaper;
            _state.Chromatics.WallpaperDim = _cfg.DexWallpaperDim;
            _state.Chromatics.MusicSyncEnabled = _cfg.GlobalMusicColorSync;
            _state.Chromatics.GlassLightMotionEnabled = _cfg.DexGlassLightMotion;
            _state.Chromatics.FloorReflectionEnabled = _cfg.DexGlassFloorReflection;
            _state.Chromatics.GlassLightIntensity = _cfg.DexGlassLightIntensity;
            _state.Chromatics.GlassBlurRadius = _cfg.DexGlassBlurRadius;
            _state.LayoutLocked = _cfg.DexLayoutLocked;
            _state.GamingGamepadUhid = _cfg.GamingGamepadUhid;
            _state.SuperHubCount = SuperHubService.Count;
        }

        public void PublishState(Action<WorkspaceStateSnapshot> mutator)
        {
            string json;
            lock (_lock)
            {
                if (mutator != null) mutator(_state);
                json = _state.ToJson();
            }
            Action<string> h = StateJsonUpdated;
            if (h != null) { try { h(json); } catch { } }
        }

        public string GetStateJson()
        {
            lock (_lock) { return _state.ToJson(); }
        }

        public BridgeCommandResult ExecuteCommandJson(string commandJson)
        {
            BridgeCommandResult res = new BridgeCommandResult { Ok = false, Command = "", Message = "Invalid JSON" };
            if (string.IsNullOrWhiteSpace(commandJson)) return res;

            try
            {
                JavaScriptSerializer ser = new JavaScriptSerializer();
                Dictionary<string, object> obj = ser.DeserializeObject(commandJson) as Dictionary<string, object>;
                if (obj == null || !obj.ContainsKey("cmd")) return res;
                string cmd = Convert.ToString(obj["cmd"]) ?? "";
                res.Command = cmd;

                if (cmd == "get_state")
                {
                    res.Ok = true;
                    res.Message = GetStateJson();
                    return res;
                }
                if (cmd == "launch_app")
                {
                    string pkg = obj.ContainsKey("pkg") ? Convert.ToString(obj["pkg"]) : "";
                    string label = obj.ContainsKey("label") ? Convert.ToString(obj["label"]) : pkg;
                    string mode = obj.ContainsKey("mode") ? Convert.ToString(obj["mode"]) : _cfg.ResolveAppWindowMode(pkg);
                    res.Ok = !string.IsNullOrWhiteSpace(pkg) && (_onLaunchApp == null || _onLaunchApp(pkg, label, mode));
                    res.Message = res.Ok ? ("Launched " + label + " (" + mode + ")") : "Launch failed";
                    return res;
                }
                if (cmd == "focus_app")
                {
                    string pkg = obj.ContainsKey("pkg") ? Convert.ToString(obj["pkg"]) : "";
                    if (_onFocusApp != null && !string.IsNullOrEmpty(pkg)) _onFocusApp(pkg);
                    res.Ok = !string.IsNullOrEmpty(pkg);
                    res.Message = "Focused " + pkg;
                    return res;
                }
                if (cmd == "close_app")
                {
                    string pkg = obj.ContainsKey("pkg") ? Convert.ToString(obj["pkg"]) : "";
                    if (_onCloseApp != null && !string.IsNullOrEmpty(pkg)) _onCloseApp(pkg);
                    res.Ok = !string.IsNullOrEmpty(pkg);
                    res.Message = "Closed " + pkg;
                    return res;
                }
                if (cmd == "set_wallpaper")
                {
                    string key = obj.ContainsKey("key") ? Convert.ToString(obj["key"]) : "DEFAULT";
                    _cfg.DexWallpaper = key;
                    if (!string.IsNullOrEmpty(_cfgPath)) ConfigStore.SaveAtomic(_cfgPath, _cfg);
                    if (_onSetWallpaper != null) _onSetWallpaper(key);
                    PublishState(delegate(WorkspaceStateSnapshot s) { s.Chromatics.WallpaperKey = key; });
                    res.Ok = true;
                    res.Message = "Wallpaper set to " + key;
                    return res;
                }
                if (cmd == "set_dock_position")
                {
                    string pos = obj.ContainsKey("pos") ? Convert.ToString(obj["pos"]) : "Bottom";
                    if (pos != "Top" && pos != "Bottom") pos = "Bottom";
                    _cfg.DexWorkspaceDockPos = pos;
                    if (!string.IsNullOrEmpty(_cfgPath)) ConfigStore.SaveAtomic(_cfgPath, _cfg);
                    if (_onSetDockPos != null) _onSetDockPos(pos);
                    PublishState(delegate(WorkspaceStateSnapshot s) { s.DockPosition = pos; });
                    res.Ok = true;
                    res.Message = "Dock moved to " + pos;
                    return res;
                }
                if (cmd == "set_chromatic_options")
                {
                    if (obj.ContainsKey("music_sync")) _cfg.GlobalMusicColorSync = Convert.ToBoolean(obj["music_sync"]);
                    if (obj.ContainsKey("light_motion")) _cfg.DexGlassLightMotion = Convert.ToBoolean(obj["light_motion"]);
                    if (obj.ContainsKey("floor_reflection")) _cfg.DexGlassFloorReflection = Convert.ToBoolean(obj["floor_reflection"]);
                    if (!string.IsNullOrEmpty(_cfgPath)) ConfigStore.SaveAtomic(_cfgPath, _cfg);
                    PublishState(delegate(WorkspaceStateSnapshot s)
                    {
                        s.Chromatics.MusicSyncEnabled = _cfg.GlobalMusicColorSync;
                        s.Chromatics.GlassLightMotionEnabled = _cfg.DexGlassLightMotion;
                        s.Chromatics.FloorReflectionEnabled = _cfg.DexGlassFloorReflection;
                    });
                    res.Ok = true;
                    res.Message = "Chromatic options updated";
                    return res;
                }
                if (cmd == "media_control")
                {
                    string act = obj.ContainsKey("action") ? Convert.ToString(obj["action"]) : "play_pause";
                    if (_onMediaControl != null) _onMediaControl(act);
                    res.Ok = true;
                    res.Message = "Media: " + act;
                    return res;
                }
                if (cmd == "media_seek")
                {
                    long ms = obj.ContainsKey("pos_ms") ? Convert.ToInt64(obj["pos_ms"]) : 0L;
                    if (_onMediaSeek != null) _onMediaSeek(ms);
                    res.Ok = true;
                    res.Message = "Seeked to " + ms + "ms";
                    return res;
                }
                if (cmd == "step_volume")
                {
                    int d = obj.ContainsKey("delta") ? Convert.ToInt32(obj["delta"]) : 0;
                    if (_onStepVolume != null) _onStepVolume(d);
                    res.Ok = true;
                    res.Message = "Volume step " + d;
                    return res;
                }
                if (cmd == "toggle_screen")
                {
                    if (_onToggleScreenOff != null) _onToggleScreenOff();
                    res.Ok = true;
                    res.Message = "Toggled phone screen";
                    return res;
                }
                if (cmd == "set_layout_lock")
                {
                    bool locked = obj.ContainsKey("locked") && Convert.ToBoolean(obj["locked"]);
                    _cfg.DexLayoutLocked = locked;
                    if (!string.IsNullOrEmpty(_cfgPath)) ConfigStore.SaveAtomic(_cfgPath, _cfg);
                    PublishState(delegate(WorkspaceStateSnapshot s) { s.LayoutLocked = locked; });
                    res.Ok = true;
                    res.Message = locked ? "Desktop layout locked" : "Desktop layout unlocked";
                    return res;
                }
                if (cmd == "set_glass_blur")
                {
                    int blur = obj.ContainsKey("blur") ? Math.Max(0, Math.Min(36, Convert.ToInt32(obj["blur"]))) : 24;
                    _cfg.DexGlassBlurRadius = blur;
                    if (!string.IsNullOrEmpty(_cfgPath)) ConfigStore.SaveAtomic(_cfgPath, _cfg);
                    PublishState(delegate(WorkspaceStateSnapshot s) { s.Chromatics.GlassBlurRadius = blur; });
                    res.Ok = true;
                    res.Message = "Glass blur set to " + blur + "px";
                    return res;
                }
                if (cmd == "set_call_mode")
                {
                    string mode = obj.ContainsKey("mode") ? Convert.ToString(obj["mode"]) : "Phone";
                    string norm = CallRoutingService.NormalizeMode(mode);
                    _cfg.CallAnswerMode = norm;
                    if (!string.IsNullOrEmpty(_cfgPath)) ConfigStore.SaveAtomic(_cfgPath, _cfg);
                    PublishState(delegate(WorkspaceStateSnapshot s) { s.CallAnswerMode = norm; });
                    res.Ok = true;
                    res.Message = "Call answer route set to " + norm;
                    return res;
                }
                if (cmd == "answer_call")
                {
                    string route = obj.ContainsKey("route") ? Convert.ToString(obj["route"]) : _cfg.CallAnswerMode;
                    CallRoutingService.AnswerCallAsync(_target, route, _adb, CompanionBridgeService.Current);
                    res.Ok = true;
                    res.Message = "Answering call on " + CallRoutingService.NormalizeMode(route);
                    return res;
                }
                if (cmd == "decline_call")
                {
                    CallRoutingService.DeclineCallAsync(_target, _adb, CompanionBridgeService.Current);
                    res.Ok = true;
                    res.Message = "Call declined";
                    return res;
                }
                if (cmd == "set_skin")
                {
                    string skin = obj.ContainsKey("skin") ? Convert.ToString(obj["skin"]) : "Glass";
                    if (skin != "Glass" && skin != "Material") skin = "Glass";
                    _cfg.Theme = skin;
                    if (!string.IsNullOrEmpty(_cfgPath)) ConfigStore.SaveAtomic(_cfgPath, _cfg);
                    PublishState(delegate(WorkspaceStateSnapshot s) { s.ThemeSkin = skin; });
                    res.Ok = true;
                    res.Message = "Skin set to " + skin;
                    return res;
                }
                if (cmd == "reply_notification")
                {
                    string key = obj.ContainsKey("key") ? (Convert.ToString(obj["key"]) ?? "") : "";
                    string txt = obj.ContainsKey("text") ? (Convert.ToString(obj["text"]) ?? "") : "";
                    bool sent = CompanionBridgeService.Current != null && CompanionBridgeService.Current.SendReplyNotification(key, txt);
                    res.Ok = !string.IsNullOrWhiteSpace(key) && !string.IsNullOrWhiteSpace(txt);
                    res.Message = sent ? "Reply dispatched to phone" : "Reply queued";
                    return res;
                }
                if (cmd == "find_my_phone")
                {
                    bool act = !obj.ContainsKey("active") || Convert.ToBoolean(obj["active"]);
                    if (CompanionBridgeService.Current != null) CompanionBridgeService.Current.SendFindMyPhone(act);
                    res.Ok = true;
                    res.Message = act ? "Ringing phone" : "Stopped phone ring";
                    return res;
                }
                if (cmd == "superhub_add")
                {
                    string txt = obj.ContainsKey("text") ? (Convert.ToString(obj["text"]) ?? "") : "";
                    SuperHubItem it = SuperHubService.AddTextOrLink(txt, "PC");
                    PublishState(delegate(WorkspaceStateSnapshot s) { s.SuperHubCount = SuperHubService.Count; });
                    res.Ok = (it != null);
                    res.Message = res.Ok ? "Added to Lumina SuperHub" : "Empty item";
                    return res;
                }
                if (cmd == "set_gamepad_uhid")
                {
                    bool en = obj.ContainsKey("enabled") && Convert.ToBoolean(obj["enabled"]);
                    _cfg.GamingGamepadUhid = en;
                    if (!string.IsNullOrEmpty(_cfgPath)) ConfigStore.SaveAtomic(_cfgPath, _cfg);
                    PublishState(delegate(WorkspaceStateSnapshot s) { s.GamingGamepadUhid = en; });
                    res.Ok = true;
                    res.Message = en ? "Gamepad UHID enabled" : "Gamepad UHID disabled";
                    return res;
                }
                if (cmd == "dismiss_notification")
                {
                    string pkg = obj.ContainsKey("pkg") ? Convert.ToString(obj["pkg"]) : "";
                    PublishState(delegate(WorkspaceStateSnapshot s)
                    {
                        if (s.Notifications != null && !string.IsNullOrEmpty(pkg))
                            s.Notifications.RemoveAll(delegate(BridgeNotificationSummary n) { return string.Equals(n.PackageName, pkg, StringComparison.OrdinalIgnoreCase); });
                    });
                    res.Ok = true;
                    res.Message = "Dismissed notification";
                    return res;
                }

                res.Message = "Unknown command: " + cmd;
                return res;
            }
            catch (Exception ex)
            {
                res.Message = ex.Message;
                return res;
            }
        }
    }
}
