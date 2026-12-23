using System;
using System.IO;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using SyncFrame.Core.Adb;
using SyncFrame.Core.Models;
using SyncFrame.UI.Theme;

namespace SyncFrame.UI.Windows
{
    public class BinarySetupWindow : Window
    {
        private readonly AppConfig _cfg;
        private readonly string _binDir;
        private readonly ProgressBar _prg;
        private readonly TextBlock _status;
        private readonly Button _btnInstall;
        private readonly Button _btnBrowse;

        public bool InstalledOk { get; private set; }

        public BinarySetupWindow(AppConfig cfg, string binDir)
        {
            _cfg = cfg;
            _binDir = binDir;
            ThemeTokens t = ThemeTokens.FromConfig(cfg);
            string lang = cfg.Lang;

            Title = "SyncFrame Setup";
            Width = 440;
            SizeToContent = SizeToContent.Height;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            WindowStyle = WindowStyle.None;
            AllowsTransparency = true;
            Background = Brushes.Transparent;
            Topmost = true;
            FontFamily = new FontFamily("Segoe UI, Tahoma");

            StackPanel root = new StackPanel { FlowDirection = AppStrings.Dir(lang) };

            Grid hdr = new Grid { Margin = new Thickness(0, 0, 0, 10) };
            StackPanel titleSp = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            Border ic = new Border { Width = 30, Height = 30, CornerRadius = new CornerRadius(10), Background = ThemeTokens.BrushOf(t.SurfaceHigh), Margin = new Thickness(0, 0, 9, 0), Child = VectorIcons.Create("Download", 15, t.Primary) };
            titleSp.Children.Add(ic);
            titleSp.Children.Add(new TextBlock { Text = AppStrings.Get(lang, "BinTitle"), Foreground = ThemeTokens.BrushOf(t.OnSurface), FontSize = 14, FontWeight = FontWeights.Bold, VerticalAlignment = VerticalAlignment.Center });
            hdr.Children.Add(titleSp);

            Button btnClose = UiFactory.CreateIconButton("Close", 11, t.OnErrCont, t.ErrCont, 26);
            btnClose.HorizontalAlignment = HorizontalAlignment.Right;
            btnClose.Click += delegate { Close(); };
            hdr.Children.Add(btnClose);
            root.Children.Add(hdr);

            root.Children.Add(new TextBlock
            {
                Text = AppStrings.Get(lang, "BinSub"),
                Foreground = ThemeTokens.BrushOf(t.OnSurfaceVar),
                FontSize = 10.6,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(2, 0, 2, 12)
            });

            _prg = new ProgressBar
            {
                Minimum = 0,
                Maximum = 100,
                Value = 0,
                Height = 7,
                Background = ThemeTokens.BrushOf(t.SurfaceLow),
                Foreground = ThemeTokens.BrushOf(t.Primary),
                BorderThickness = new Thickness(0),
                Margin = new Thickness(0, 0, 0, 7)
            };
            root.Children.Add(_prg);

            _status = new TextBlock
            {
                Text = "Target: app\\bin\\",
                Foreground = ThemeTokens.BrushOf(t.Primary),
                FontSize = 9.8,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(2, 0, 2, 12)
            };
            root.Children.Add(_status);

            _btnInstall = UiFactory.CreatePillButton(AppStrings.Get(lang, "BinInstall"), t.Primary, t.OnPrimary, 36, 12, 10.8);
            _btnInstall.Margin = new Thickness(0, 0, 0, 7);
            _btnInstall.Click += delegate { StartDownload(); };
            root.Children.Add(_btnInstall);

            _btnBrowse = UiFactory.CreatePillButton(AppStrings.Get(lang, "BinBrowse"), t.SurfaceHigh, t.OnSurface, 32, 11, 10.2);
            _btnBrowse.Click += delegate { BrowseExisting(); };
            root.Children.Add(_btnBrowse);

            Content = UiFactory.CreateGlassShell(t, new Thickness(18, 16, 18, 16), root);
            GlassWindowHelper.AttachGlass(this, cfg, t.CardRadius);
        }

        private void StartDownload()
        {
            _btnInstall.IsEnabled = false;
            _btnBrowse.IsEnabled = false;
            ThreadPool.QueueUserWorkItem(delegate
            {
                string err;
                bool ok = BinaryInstaller.DownloadAndInstallOfficialScrcpy(_binDir, delegate(int pct, string msg)
                {
                    Dispatcher.BeginInvoke(new Action(delegate
                    {
                        _prg.Value = pct;
                        _status.Text = msg;
                    }));
                }, out err);

                Dispatcher.BeginInvoke(new Action(delegate
                {
                    if (ok)
                    {
                        InstalledOk = true;
                        Close();
                    }
                    else
                    {
                        _status.Text = "Error: " + err;
                        _btnInstall.IsEnabled = true;
                        _btnBrowse.IsEnabled = true;
                    }
                }));
            });
        }

        private void BrowseExisting()
        {
            Microsoft.Win32.OpenFileDialog dlg = new Microsoft.Win32.OpenFileDialog();
            dlg.Filter = "scrcpy.exe|scrcpy.exe|All Executables (*.exe)|*.exe";
            dlg.Title = "Select official scrcpy.exe (next to adb.exe)";
            if (dlg.ShowDialog() == true)
            {
                string dir = Path.GetDirectoryName(dlg.FileName);
                if (!string.IsNullOrEmpty(dir) && File.Exists(Path.Combine(dir, "adb.exe")))
                {
                    try
                    {
                        if (!Directory.Exists(_binDir)) Directory.CreateDirectory(_binDir);
                        foreach (string f in Directory.GetFiles(dir))
                        {
                            File.Copy(f, Path.Combine(_binDir, Path.GetFileName(f)), true);
                        }
                        InstalledOk = true;
                        Close();
                    }
                    catch (Exception ex)
                    {
                        _status.Text = "Copy error: " + ex.Message;
                    }
                }
                else
                {
                    _status.Text = "Selected folder must contain both adb.exe and scrcpy.exe.";
                }
            }
        }
    }
}
