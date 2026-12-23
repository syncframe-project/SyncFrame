using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using SyncFrame.Core.Models;
using SyncFrame.Services;
using SyncFrame.UI.Theme;

namespace SyncFrame.UI.Windows
{
    public class TransferProgressWindow : Window
    {
        private readonly ThemeTokens _t;
        private readonly TextBlock _txtHeader;
        private readonly TextBlock _txtFile;
        private readonly ProgressBar _prg;
        private readonly TextBlock _txtSpeed;
        private volatile bool _cancelled = false;

        public TransferProgressWindow(AppConfig cfg, string target, AdbFileSyncService sync, string[] droppedPaths, string remoteDir)
        {
            _t = ThemeTokens.FromConfig(cfg);
            bool fa = (cfg.Lang == "FA");

            Title = "SyncFrame Transfer";
            Width = 380;
            SizeToContent = SizeToContent.Height;
            WindowStartupLocation = WindowStartupLocation.Manual;
            WindowStyle = WindowStyle.None;
            AllowsTransparency = true;
            Background = Brushes.Transparent;
            Topmost = true;
            ShowInTaskbar = false;
            FontFamily = new FontFamily("Segoe UI, Tahoma");

            Rect wa = SystemParameters.WorkArea;
            Left = wa.Right - Width - 22;
            Top = wa.Bottom - 135;

            StackPanel root = new StackPanel { FlowDirection = AppStrings.Dir(cfg.Lang) };
            Grid hdr = new Grid { Margin = new Thickness(0, 0, 0, 6) };
            _txtHeader = new TextBlock { Text = fa ? "⬆ در حال ارسال به گوشی..." : "⬆ Transferring to Phone...", Foreground = ThemeTokens.BrushOf(_t.OnSurface), FontSize = 11.4, FontWeight = FontWeights.Bold, VerticalAlignment = VerticalAlignment.Center };
            Button bCancel = UiFactory.CreatePillButton(fa ? "لغو" : "Cancel", _t.ErrCont, _t.OnErrCont, 22, 8, 8.8);
            bCancel.Padding = new Thickness(8, 0, 8, 0);
            bCancel.HorizontalAlignment = HorizontalAlignment.Right;
            bCancel.Click += delegate { _cancelled = true; };
            hdr.Children.Add(_txtHeader);
            hdr.Children.Add(bCancel);
            root.Children.Add(hdr);

            _txtFile = new TextBlock { Text = "", Foreground = ThemeTokens.BrushOf(_t.Primary), FontSize = 9.8, TextTrimming = TextTrimming.CharacterEllipsis, Margin = new Thickness(0, 0, 0, 6) };
            root.Children.Add(_txtFile);

            _prg = new ProgressBar { Minimum = 0, Maximum = 100, Value = 0, Height = 6, Background = ThemeTokens.BrushOf(_t.SurfaceHigh), Foreground = ThemeTokens.BrushOf(_t.Primary), BorderThickness = new Thickness(0), Margin = new Thickness(0, 0, 0, 5) };
            root.Children.Add(_prg);

            _txtSpeed = new TextBlock { Text = "0% • Direct ADB TCP...", Foreground = ThemeTokens.BrushOf(_t.OnSurfaceVar), FontSize = 9.0 };
            root.Children.Add(_txtSpeed);

            Content = UiFactory.CreateGlassShell(_t, new Thickness(14, 11, 14, 11), root, 16.0, false);
            GlassWindowHelper.AttachGlass(this, cfg, 16.0);

            Loaded += delegate { StartTransfer(target, sync, droppedPaths, remoteDir, fa); };
        }

        private void StartTransfer(string target, AdbFileSyncService sync, string[] droppedPaths, string remoteDir, bool fa)
        {
            ThreadPool.QueueUserWorkItem(delegate
            {
                List<KeyValuePair<string, string>> queue = new List<KeyValuePair<string, string>>();
                if (droppedPaths != null)
                {
                    for (int i = 0; i < droppedPaths.Length; i++)
                    {
                        string p = droppedPaths[i];
                        if (File.Exists(p)) queue.Add(new KeyValuePair<string, string>(p, remoteDir));
                        else if (Directory.Exists(p))
                        {
                            string baseDirName = Path.GetFileName(p.TrimEnd('\\', '/'));
                            string rootDst = remoteDir.TrimEnd('/') + "/" + baseDirName;
                            sync.CreateFolder(target, remoteDir, baseDirName);
                            foreach (string subFile in Directory.GetFiles(p, "*", SearchOption.AllDirectories))
                            {
                                string rel = subFile.Substring(p.Length).TrimStart('\\', '/');
                                string relDir = Path.GetDirectoryName(rel) ?? "";
                                string dstSub = string.IsNullOrEmpty(relDir) ? rootDst : (rootDst + "/" + relDir.Replace('\\', '/'));
                                if (!string.IsNullOrEmpty(relDir)) sync.CreateFolder(target, rootDst, relDir.Replace('\\', '/'));
                                queue.Add(new KeyValuePair<string, string>(subFile, dstSub));
                            }
                        }
                    }
                }

                int total = queue.Count;
                int okCount = 0;
                int apkCount = 0;
                string lastErr = "";

                for (int i = 0; i < total; i++)
                {
                    if (_cancelled) break;
                    string fp = queue[i].Key;
                    string dstDir = queue[i].Value;
                    string fn = Path.GetFileName(fp);
                    int idx1 = i + 1;

                    if (fn.EndsWith(".apk", StringComparison.OrdinalIgnoreCase) && dstDir == "/sdcard/Download")
                    {
                        Dispatcher.BeginInvoke(new Action(delegate
                        {
                            _txtHeader.Text = fa ? "📦 در حال نصب APK روی گوشی..." : "📦 Installing APK on Phone...";
                            _txtFile.Text = string.Format("({0}/{1})  {2}", idx1, total, fn);
                            _prg.IsIndeterminate = true;
                            _txtSpeed.Text = "adb install -r ...";
                        }));
                        string apkOut;
                        bool okApk = sync.InstallApk(target, fp, out apkOut);
                        Dispatcher.BeginInvoke(new Action(delegate { _prg.IsIndeterminate = false; _prg.Value = okApk ? 100 : 0; }));
                        if (okApk) { okCount++; apkCount++; } else lastErr = apkOut;
                        continue;
                    }

                    Dispatcher.BeginInvoke(new Action(delegate
                    {
                        _txtFile.Text = string.Format("({0}/{1})  {2}  ->  {3}", idx1, total, fn, dstDir);
                        _prg.Value = 0;
                    }));

                    string err;
                    bool ok = sync.UploadFile(target, fp, dstDir, delegate { return _cancelled; }, delegate(int pct, double mbps)
                    {
                        Dispatcher.BeginInvoke(new Action(delegate
                        {
                            _prg.Value = pct;
                            _txtSpeed.Text = string.Format("{0}%  •  {1:F1} MB/s", pct, mbps);
                        }));
                    }, out err);
                    if (ok) okCount++; else lastErr = err;
                }

                Dispatcher.BeginInvoke(new Action(delegate
                {
                    _prg.IsIndeterminate = false;
                    _prg.Value = _cancelled ? 0 : 100;
                    if (_cancelled) _txtHeader.Text = fa ? "ارسال لغو شد" : "Transfer Cancelled";
                    else if (apkCount > 0 && okCount == apkCount) _txtHeader.Text = fa ? ("✓ نصب شد (" + apkCount + " اپلیکیشن APK)") : ("✓ Installed " + apkCount + " APK(s)");
                    else if (okCount > 0) _txtHeader.Text = fa ? ("✓ ارسال شد (" + okCount + " فایل)") : ("✓ Uploaded " + okCount + " file(s)");
                    else _txtHeader.Text = "⚠ " + lastErr;
                    _txtSpeed.Text = remoteDir;
                }));

                Thread.Sleep(1800);
                Dispatcher.BeginInvoke(new Action(delegate { try { Close(); } catch { } }));
            });
        }
    }
}
