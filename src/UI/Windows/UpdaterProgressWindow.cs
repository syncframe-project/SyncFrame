using System;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using SyncFrame.Core.Models;
using SyncFrame.Services;
using SyncFrame.UI.Theme;

namespace SyncFrame.UI.Windows
{
    public class UpdaterProgressWindow : Window
    {
        private readonly ThemeTokens _t;
        private readonly bool _fa;
        private readonly ProgressBar _prg;
        private readonly TextBlock _txtStep;
        private readonly TextBlock _txtSub;
        private readonly TextBox _txtLog;
        private readonly Border _logHost;
        private readonly Button _btnToggleLog;
        private readonly Button _btnClose;
        private readonly StringBuilder _logBuf = new StringBuilder();

        private readonly int _oldPid;
        private readonly string _payloadRoot;
        private readonly string _installRoot;
        private readonly string _exePath;
        private readonly string _stagingDir;
        private readonly string _kind;
        private bool _logExpanded = false;

        public UpdaterProgressWindow(AppConfig cfg, int oldPid, string payloadRoot, string installRoot, string exePath, string stagingDir, string kind)
        {
            _t = ThemeTokens.FromConfig(cfg);
            _fa = (cfg != null && cfg.Lang == "FA");
            _oldPid = oldPid;
            _payloadRoot = (payloadRoot ?? "").TrimEnd('\\');
            _installRoot = (installRoot ?? "").TrimEnd('\\');
            _exePath = exePath ?? Path.Combine(_installRoot, "SyncFrame.exe");
            _stagingDir = (stagingDir ?? "").TrimEnd('\\');
            _kind = kind ?? "Source";

            Title = "SyncFrame Lumina Updater";
            Width = 490;
            SizeToContent = SizeToContent.Height;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            WindowStyle = WindowStyle.None;
            AllowsTransparency = true;
            Background = Brushes.Transparent;
            Topmost = true;
            ShowInTaskbar = true;
            FontFamily = new FontFamily("Segoe UI, Tahoma");

            StackPanel root = new StackPanel { FlowDirection = AppStrings.Dir(_fa ? "FA" : "EN") };

            Grid hdr = new Grid { Margin = new Thickness(0, 0, 0, 12) };
            StackPanel hLeft = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            hLeft.Children.Add(new Border
            {
                Width = 34, Height = 34, CornerRadius = new CornerRadius(11),
                Background = ThemeTokens.BrushOf(_t.PrimaryCont), Margin = new Thickness(0, 0, 10, 0),
                Child = VectorIcons.Create("Sync", 17, _t.OnPrimaryCont)
            });
            StackPanel hCol = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            hCol.Children.Add(new TextBlock
            {
                Text = _fa ? "به‌روزرسانی هوشمند SyncFrame" : "SyncFrame Lumina Updater",
                Foreground = ThemeTokens.BrushOf(_t.OnSurface), FontSize = 14.2, FontWeight = FontWeights.Bold
            });
            hCol.Children.Add(new TextBlock
            {
                Text = _fa ? "حفظ خودکار تنظیمات، adb/scrcpy، اسکرین‌شات‌ها و .git" : "Preserving settings, adb/scrcpy, screenshots & .git",
                Foreground = ThemeTokens.BrushOf(_t.OnSurfaceVar), FontSize = 8.9
            });
            hLeft.Children.Add(hCol);
            hdr.Children.Add(hLeft);
            root.Children.Add(hdr);

            _txtStep = new TextBlock
            {
                Text = _fa ? "مرحله ۱/۴ — در حال بستن ایمن نسخه فعلی..." : "Step 1/4 — Closing current SyncFrame instance...",
                Foreground = ThemeTokens.BrushOf(_t.Primary), FontSize = 11.0, FontWeight = FontWeights.SemiBold,
                Margin = new Thickness(2, 0, 2, 4)
            };
            root.Children.Add(_txtStep);

            _txtSub = new TextBlock
            {
                Text = _fa ? "لطفاً چند لحظه صبر کنید؛ پنجره جدید به صورت خودکار باز می‌شود." : "Please wait a moment; the updated SyncFrame will launch automatically.",
                Foreground = ThemeTokens.BrushOf(_t.OnSurfaceVar), FontSize = 9.2, TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(2, 0, 2, 10)
            };
            root.Children.Add(_txtSub);

            _prg = new ProgressBar
            {
                Minimum = 0, Maximum = 100, Value = 10, Height = 7,
                Background = ThemeTokens.BrushOf(_t.SurfaceHigh),
                Foreground = ThemeTokens.BrushOf(_t.Primary),
                BorderThickness = new Thickness(0),
                Margin = new Thickness(0, 0, 0, 12)
            };
            root.Children.Add(_prg);

            _txtLog = new TextBox
            {
                IsReadOnly = true, Height = 165,
                Background = Brushes.Transparent, Foreground = ThemeTokens.BrushOf(_t.OnSurfaceVar),
                BorderThickness = new Thickness(0), FontFamily = new FontFamily("Consolas, Segoe UI"),
                FontSize = 9.2, TextWrapping = TextWrapping.Wrap,
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto, FlowDirection = FlowDirection.LeftToRight
            };
            _logHost = new Border
            {
                Visibility = Visibility.Collapsed,
                Background = ThemeTokens.BrushOf(_t.SurfaceLow),
                BorderBrush = ThemeTokens.BrushOf(_t.WinBorder2), BorderThickness = new Thickness(0.8),
                CornerRadius = new CornerRadius(11), Padding = new Thickness(8), Margin = new Thickness(0, 0, 0, 10),
                Child = _txtLog
            };
            root.Children.Add(_logHost);

            Grid foot = new Grid();
            foot.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            foot.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(8) });
            foot.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            _btnToggleLog = UiFactory.CreatePillButton(_fa ? "نمایش جزئیات لاگ" : "Show Log Details", _t.SurfaceHigh, _t.OnSurface, 30, 10, 9.2);
            _btnToggleLog.Click += delegate
            {
                _logExpanded = !_logExpanded;
                _logHost.Visibility = _logExpanded ? Visibility.Visible : Visibility.Collapsed;
                _btnToggleLog.Content = _logExpanded ? (_fa ? "مخفی کردن لاگ" : "Hide Log Details") : (_fa ? "نمایش جزئیات لاگ" : "Show Log Details");
            };
            _btnClose = UiFactory.CreatePillButton(_fa ? "بستن" : "Close", _t.ErrCont, _t.OnErrCont, 30, 10, 9.2);
            _btnClose.Padding = new Thickness(16, 0, 16, 0);
            _btnClose.Visibility = Visibility.Collapsed;
            _btnClose.Click += delegate { Close(); };

            Grid.SetColumn(_btnToggleLog, 0); Grid.SetColumn(_btnClose, 2);
            foot.Children.Add(_btnToggleLog); foot.Children.Add(_btnClose);
            root.Children.Add(foot);

            Content = UiFactory.CreateGlassShell(_t, new Thickness(18, 16, 18, 16), root);
            GlassWindowHelper.AttachGlass(this, cfg, _t.CardRadius);

            Loaded += delegate { ThreadPool.QueueUserWorkItem(delegate { RunUpdatePipeline(); }); };
        }

        private void SetUi(int pct, string step, string sub)
        {
            Dispatcher.BeginInvoke(new Action(delegate
            {
                _prg.Value = pct;
                if (!string.IsNullOrEmpty(step)) _txtStep.Text = step;
                if (!string.IsNullOrEmpty(sub)) _txtSub.Text = sub;
            }));
        }

        private void AppendLog(string line)
        {
            if (string.IsNullOrEmpty(line)) return;
            lock (_logBuf) { _logBuf.AppendLine(line); }
            Dispatcher.BeginInvoke(new Action(delegate
            {
                string snap;
                lock (_logBuf) { snap = _logBuf.ToString(); }
                _txtLog.Text = snap;
                _txtLog.ScrollToEnd();
            }));
        }

        private void RunUpdatePipeline()
        {
            try
            {
                AppendLog("=== SyncFrame Lumina Graphical Updater (" + _kind + ") ===");
                for (int tries = 0; tries < 30 && _oldPid > 0; tries++)
                {
                    try
                    {
                        using (Process oldP = Process.GetProcessById(_oldPid))
                        {
                            if (oldP.HasExited) break;
                        }
                    }
                    catch { break; }
                    Thread.Sleep(250);
                }

                SetUi(32, _fa ? "مرحله ۲/۴ — همگام‌سازی فایل‌های نسخه جدید..." : "Step 2/4 — Syncing updated files...",
                    _fa ? "تنظیمات و باینری‌های adb/scrcpy دست‌نخورده حفظ می‌شوند." : "User settings and adb/scrcpy binaries remain untouched.");

                if (string.Equals(_kind, "Source", StringComparison.OrdinalIgnoreCase))
                {
                    string[] mirrorDirs = new string[] { "src", "companion", "dev", "tests", "next-gen", ".github", "packaging" };
                    for (int i = 0; i < mirrorDirs.Length; i++)
                    {
                        string sDir = Path.Combine(_payloadRoot, mirrorDirs[i]);
                        string dDir = Path.Combine(_installRoot, mirrorDirs[i]);
                        if (Directory.Exists(sDir)) CopyDirManaged(sDir, dDir);
                    }
                    string sAssets = Path.Combine(_payloadRoot, "app\\assets");
                    if (Directory.Exists(sAssets)) CopyDirManaged(sAssets, Path.Combine(_installRoot, "app\\assets"));
                    string sPlugins = Path.Combine(_payloadRoot, "app\\plugins");
                    if (Directory.Exists(sPlugins)) CopyDirManaged(sPlugins, Path.Combine(_installRoot, "app\\plugins"));

                    string sApk = Path.Combine(_payloadRoot, "app\\bin\\SyncFrameLink.apk");
                    if (File.Exists(sApk))
                    {
                        string dBin = Path.Combine(_installRoot, "app\\bin");
                        if (!Directory.Exists(dBin)) Directory.CreateDirectory(dBin);
                        File.Copy(sApk, Path.Combine(dBin, "SyncFrameLink.apk"), true);
                    }
                    string sShow = Path.Combine(_payloadRoot, "docs\\RELEASE_SHOWCASE.md");
                    if (File.Exists(sShow))
                    {
                        string dDocs = Path.Combine(_installRoot, "docs");
                        if (!Directory.Exists(dDocs)) Directory.CreateDirectory(dDocs);
                        File.Copy(sShow, Path.Combine(dDocs, "RELEASE_SHOWCASE.md"), true);
                    }
                    foreach (string bat in Directory.GetFiles(_payloadRoot, "*.bat"))
                    {
                        File.Copy(bat, Path.Combine(_installRoot, Path.GetFileName(bat)), true);
                    }
                    string[] rootDocs = new string[] { "app.manifest", "README.md", "CHANGELOG.md", "LICENSE", "NOTICE", "TRADEMARK.md", ".gitignore" };
                    for (int i = 0; i < rootDocs.Length; i++)
                    {
                        string sf = Path.Combine(_payloadRoot, rootDocs[i]);
                        if (File.Exists(sf)) File.Copy(sf, Path.Combine(_installRoot, rootDocs[i]), true);
                    }
                    AppendLog("[OK] Source tree synced cleanly.");

                    SetUi(62, _fa ? "مرحله ۳/۴ — کامپایل SyncFrame.exe و اجرای تست‌های واحد..." : "Step 3/4 — Compiling SyncFrame.exe & running unit tests...",
                        _fa ? "در حال ساخت بدون پنجره CMD..." : "Compiling natively in background...");
                    string buildPs1 = Path.Combine(_installRoot, "dev\\Build.ps1");
                    int code = RunHidden("powershell.exe", "-NoProfile -ExecutionPolicy Bypass -File \"" + buildPs1 + "\"", false);
                    if (code != 0)
                    {
                        ShowErrorState(_fa ? "خطا در مرحله بیلد یا تست‌های واحد (لاگ زیر را ببینید)." : "Build or unit tests failed (see log details below).");
                        return;
                    }
                }
                else
                {
                    string sExe = Path.Combine(_payloadRoot, "SyncFrame.exe");
                    if (File.Exists(sExe)) CopyWithRetry(sExe, _exePath);
                    string sAssets = Path.Combine(_payloadRoot, "app\\assets");
                    if (Directory.Exists(sAssets)) CopyDirManaged(sAssets, Path.Combine(_installRoot, "app\\assets"));
                    string sApk = Path.Combine(_payloadRoot, "app\\bin\\SyncFrameLink.apk");
                    if (File.Exists(sApk))
                    {
                        string dBin = Path.Combine(_installRoot, "app\\bin");
                        if (!Directory.Exists(dBin)) Directory.CreateDirectory(dBin);
                        File.Copy(sApk, Path.Combine(dBin, "SyncFrameLink.apk"), true);
                    }
                    string[] docs = new string[] { "README.md", "CHANGELOG.md", "LICENSE", "NOTICE", "TRADEMARK.md" };
                    for (int i = 0; i < docs.Length; i++)
                    {
                        string sf = Path.Combine(_payloadRoot, docs[i]);
                        if (File.Exists(sf)) File.Copy(sf, Path.Combine(_installRoot, docs[i]), true);
                    }
                    AppendLog("[OK] Portable files swapped cleanly.");
                }

                SetUi(95, _fa ? "مرحله ۴/۴ — در حال اجرای نسخه جدید SyncFrame..." : "Step 4/4 — Launching updated SyncFrame...",
                    _fa ? "به‌روزرسانی با موفقیت کامل شد!" : "Update completed successfully!");
                if (File.Exists(_exePath))
                {
                    Process.Start(new ProcessStartInfo { FileName = _exePath, WorkingDirectory = _installRoot, UseShellExecute = true });
                }
                SetUi(100, _fa ? "✓ به‌روزرسانی کامل شد!" : "✓ Update Complete!", "");
                Thread.Sleep(650);
                Dispatcher.BeginInvoke(new Action(delegate { Close(); }));
            }
            catch (Exception ex)
            {
                AppendLog("[EXCEPTION] " + ex.Message);
                ShowErrorState((_fa ? "خطا در به‌روزرسانی: " : "Update error: ") + ex.Message);
            }
        }

        private void ShowErrorState(string msg)
        {
            Dispatcher.BeginInvoke(new Action(delegate
            {
                _txtStep.Foreground = ThemeTokens.BrushOf(_t.WarnAmber);
                _txtStep.Text = _fa ? "به‌روزرسانی متوقف شد" : "Update Stopped";
                _txtSub.Text = msg;
                _logExpanded = true;
                _logHost.Visibility = Visibility.Visible;
                _btnToggleLog.Content = _fa ? "مخفی کردن لاگ" : "Hide Log Details";
                _btnClose.Visibility = Visibility.Visible;
            }));
        }

        private void CopyDirManaged(string srcDir, string dstDir)
        {
            if (!Directory.Exists(dstDir)) Directory.CreateDirectory(dstDir);
            foreach (string f in Directory.GetFiles(srcDir, "*", SearchOption.AllDirectories))
            {
                string rel = f.Substring(srcDir.Length).TrimStart('\\', '/');
                string dst = Path.Combine(dstDir, rel);
                string parent = Path.GetDirectoryName(dst);
                if (!string.IsNullOrEmpty(parent) && !Directory.Exists(parent)) Directory.CreateDirectory(parent);
                CopyWithRetry(f, dst);
            }
        }

        private void CopyWithRetry(string src, string dst)
        {
            for (int i = 0; i < 12; i++)
            {
                try { File.Copy(src, dst, true); return; }
                catch { Thread.Sleep(300); }
            }
            File.Copy(src, dst, true);
        }

        private int RunHidden(string fileName, string args, bool isRobocopy)
        {
            ProcessStartInfo psi = new ProcessStartInfo
            {
                FileName = fileName,
                Arguments = args,
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                StandardOutputEncoding = Encoding.UTF8,
                StandardErrorEncoding = Encoding.UTF8
            };
            using (Process p = Process.Start(psi))
            {
                if (p == null) return -1;
                p.OutputDataReceived += delegate(object s, DataReceivedEventArgs e) { if (e.Data != null && !isRobocopy) AppendLog(e.Data); };
                p.ErrorDataReceived += delegate(object s, DataReceivedEventArgs e) { if (e.Data != null && !isRobocopy) AppendLog(e.Data); };
                p.BeginOutputReadLine();
                p.BeginErrorReadLine();
                p.WaitForExit();
                return p.ExitCode;
            }
        }
    }
}
