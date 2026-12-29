using System;
using System.Collections.Generic;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using SyncFrame.Core.Adb;
using SyncFrame.Core.Device;
using SyncFrame.Core.Models;
using SyncFrame.Services;
using SyncFrame.UI.Theme;

namespace SyncFrame.UI.Windows
{
    public class SetupWizardWindow : Window
    {
        private readonly AppConfig _cfg;
        private readonly string _cfgPath;
        private readonly AdbRunner _adb;
        private readonly ThemeTokens _t;
        private readonly Button _tabUsb;
        private readonly Button _tabPair;
        private readonly Button _tabHealth;
        private readonly StackPanel _panelUsb;
        private readonly StackPanel _panelPair;
        private readonly StackPanel _panelHealth;
        private readonly TextBlock _txtHealthReport;
        private readonly TextBox _txtPort;
        private readonly TextBox _txtPairAddr;
        private readonly TextBox _txtPairCode;
        private readonly TextBlock _txtStatus;
        private readonly Image _qrImage;
        private QrPairingInfo _qrInfo;
        private MdnsDiscovery _mdns;
        private volatile bool _pairingInFlight;

        public string ResolvedTarget { get; private set; }

        public SetupWizardWindow(AppConfig cfg, string cfgPath, AdbRunner adb)
        {
            _cfg = cfg;
            _cfgPath = cfgPath;
            _adb = adb;
            _t = ThemeTokens.FromConfig(cfg);
            string lang = cfg.Lang;

            Title = "SyncFrame Setup Wizard";
            Width = 480;
            SizeToContent = SizeToContent.Height;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            WindowStyle = WindowStyle.None;
            AllowsTransparency = true;
            Background = Brushes.Transparent;
            Topmost = true;
            ShowInTaskbar = false;
            FontFamily = new FontFamily("Segoe UI, Tahoma");

            StackPanel root = new StackPanel { FlowDirection = AppStrings.Dir(lang) };

            Grid hdr = new Grid { Margin = new Thickness(0, 0, 0, 10) };
            StackPanel left = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            left.Children.Add(new Border { Width = 30, Height = 30, CornerRadius = new CornerRadius(10), Background = ThemeTokens.BrushOf(_t.PrimaryCont), Margin = new Thickness(0, 0, 8, 0), Child = VectorIcons.Create("Wizard", 15, _t.OnPrimaryCont) });
            left.Children.Add(new TextBlock { Text = AppStrings.Get(lang, "WizTitle"), Foreground = ThemeTokens.BrushOf(_t.OnSurface), FontSize = 14, FontWeight = FontWeights.Bold, VerticalAlignment = VerticalAlignment.Center });
            hdr.Children.Add(left);

            Button btnClose = UiFactory.CreateIconButton("Close", 11, _t.OnErrCont, _t.ErrCont, 26);
            btnClose.HorizontalAlignment = HorizontalAlignment.Right;
            btnClose.Click += delegate { Close(); };
            hdr.Children.Add(btnClose);
            root.Children.Add(hdr);

            // Tabs
            Grid tabGrid = new Grid();
            tabGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            tabGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(4) });
            tabGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            tabGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(4) });
            tabGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            _tabUsb = UiFactory.CreatePillButton(AppStrings.Get(lang, "WizTabUsb"), _t.Primary, _t.OnPrimary, 30, 10, 9.6);
            _tabPair = UiFactory.CreatePillButton(AppStrings.Get(lang, "WizTabPair"), "Transparent", _t.OnSurfaceVar, 30, 10, 9.6);
            _tabHealth = UiFactory.CreatePillButton((lang == "FA") ? "بررسی و بلوتوث" : "Health & BT", "Transparent", _t.OnSurfaceVar, 30, 10, 9.6);
            _tabUsb.Click += delegate { SwitchTab(0); };
            _tabPair.Click += delegate { SwitchTab(1); };
            _tabHealth.Click += delegate { SwitchTab(2); };
            Grid.SetColumn(_tabUsb, 0);
            Grid.SetColumn(_tabPair, 2);
            Grid.SetColumn(_tabHealth, 4);
            tabGrid.Children.Add(_tabUsb);
            tabGrid.Children.Add(_tabPair);
            tabGrid.Children.Add(_tabHealth);
            root.Children.Add(new Border { Background = ThemeTokens.BrushOf(_t.SurfaceLow), CornerRadius = new CornerRadius(12), Padding = new Thickness(3), Margin = new Thickness(0, 0, 0, 10), Child = tabGrid });

            // Panel 1: USB -> Wi-Fi
            _panelUsb = new StackPanel();
            _panelUsb.Children.Add(new TextBlock { Text = AppStrings.Get(lang, "WizUsbHint"), Foreground = ThemeTokens.BrushOf(_t.OnSurfaceVar), FontSize = 10.4, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(2, 0, 2, 10) });

            Grid portRow = new Grid { Margin = new Thickness(0, 0, 0, 10) };
            portRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(105) });
            portRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(8) });
            portRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            _txtPort = UiFactory.CreateTextBox(_t, 36, 12.5);
            _txtPort.Text = cfg.DefaultPort.ToString();
            Grid.SetColumn(_txtPort, 0);
            portRow.Children.Add(_txtPort);

            Button btnEnable = UiFactory.CreatePillButton(AppStrings.Get(lang, "WizEnableTcp"), _t.Primary, _t.OnPrimary, 36, 12, 10.5);
            btnEnable.Click += delegate { RunUsbToWifi(); };
            Grid.SetColumn(btnEnable, 2);
            portRow.Children.Add(btnEnable);
            _panelUsb.Children.Add(portRow);
            root.Children.Add(_panelUsb);

            // Panel 2: Wireless Pairing (QR + mDNS + Manual 6-digit code)
            _panelPair = new StackPanel { Visibility = Visibility.Collapsed };
            _panelPair.Children.Add(new TextBlock { Text = AppStrings.Get(lang, "WizPairHint"), Foreground = ThemeTokens.BrushOf(_t.OnSurfaceVar), FontSize = 10.0, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(2, 0, 2, 8) });

            _qrImage = new Image { Width = 166, Height = 166, Stretch = Stretch.Uniform };
            RenderOptions.SetBitmapScalingMode(_qrImage, BitmapScalingMode.NearestNeighbor);
            Border qrBox = new Border
            {
                HorizontalAlignment = HorizontalAlignment.Center,
                Background = Brushes.White,
                CornerRadius = new CornerRadius(14),
                Padding = new Thickness(6),
                Margin = new Thickness(0, 0, 0, 6),
                Child = _qrImage
            };
            _panelPair.Children.Add(qrBox);
            _panelPair.Children.Add(new TextBlock { Text = AppStrings.Get(lang, "WizQrHint"), Foreground = ThemeTokens.BrushOf(_t.Primary), FontSize = 9.4, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 0, 0, 10) });

            _panelPair.Children.Add(new TextBlock { Text = AppStrings.Get(lang, "WizManualPair"), Foreground = ThemeTokens.BrushOf(_t.OnSurfaceVar), FontSize = 9.8, FontWeight = FontWeights.SemiBold, Margin = new Thickness(2, 0, 2, 5) });
            Grid pairRow = new Grid { Margin = new Thickness(0, 0, 0, 8) };
            pairRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.4, GridUnitType.Star) });
            pairRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(6) });
            pairRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(0.8, GridUnitType.Star) });
            pairRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(6) });
            pairRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            _txtPairAddr = UiFactory.CreateTextBox(_t, 34, 11.4);
            _txtPairAddr.ToolTip = "IP:Port (e.g. 192.168.1.50:37123)";
            _txtPairCode = UiFactory.CreateTextBox(_t, 34, 11.4);
            _txtPairCode.ToolTip = "6-digit pairing code";
            Button btnPair = UiFactory.CreatePillButton(AppStrings.Get(lang, "WizPairBtn"), _t.Primary, _t.OnPrimary, 34, 11, 10.2);
            btnPair.Click += delegate { RunManualPair(); };
            Grid.SetColumn(_txtPairAddr, 0);
            Grid.SetColumn(_txtPairCode, 2);
            Grid.SetColumn(btnPair, 4);
            pairRow.Children.Add(_txtPairAddr);
            pairRow.Children.Add(_txtPairCode);
            pairRow.Children.Add(btnPair);
            _panelPair.Children.Add(pairRow);
            root.Children.Add(_panelPair);

            // Panel 3: Phase 4 Zero-Friction Health, HyperOS & Bluetooth HFP Onboarding Check
            _panelHealth = new StackPanel { Visibility = Visibility.Collapsed };
            _panelHealth.Children.Add(new TextBlock
            {
                Text = (lang == "FA")
                    ? "بررسی خودکار پیش‌نیازها (ADB، Scrcpy، مجوز HyperOS، اپ SyncFrame Link و بلوتوث تماس سیستم):"
                    : "1-Click readiness check for ADB, scrcpy, HyperOS USB Input, SyncFrame Link APK & PC Bluetooth HFP:",
                Foreground = ThemeTokens.BrushOf(_t.OnSurfaceVar),
                FontSize = 9.8, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(2, 0, 2, 8)
            });
            _txtHealthReport = new TextBlock
            {
                Text = (lang == "FA") ? "برای شروع تست روی دکمه زیر کلیک کن." : "Click Run Readiness Check below to inspect your setup.",
                Foreground = ThemeTokens.BrushOf(_t.OnSurface),
                FontSize = 9.6, TextWrapping = TextWrapping.Wrap, LineHeight = 17
            };
            _panelHealth.Children.Add(new Border
            {
                Background = ThemeTokens.BrushOf(_t.SurfaceLow),
                BorderBrush = ThemeTokens.BrushOf(_t.WinBorder2),
                BorderThickness = new Thickness(0.85),
                CornerRadius = new CornerRadius(12),
                Padding = new Thickness(11, 9, 11, 9),
                Margin = new Thickness(0, 0, 0, 9),
                Child = _txtHealthReport
            });
            Grid hBtns = new Grid { Margin = new Thickness(0, 0, 0, 6) };
            hBtns.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            hBtns.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(6) });
            hBtns.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            Button bRunChk = UiFactory.CreatePillButton((lang == "FA") ? "اجرای بررسی سیستم" : "Run Readiness Check", _t.Primary, _t.OnPrimary, 33, 11, 9.6);
            bRunChk.Click += delegate { RunOnboardingHealthCheck(); };
            Button bOpenBt = UiFactory.CreatePillButton((lang == "FA") ? "اتصال بلوتوث تماس (HFP) ↗" : "Pair Bluetooth (HFP) ↗", _t.PrimaryCont, _t.OnPrimaryCont, 33, 11, 9.6);
            bOpenBt.Click += delegate { CallRoutingService.OpenWindowsBluetoothSettings(); };
            Grid.SetColumn(bRunChk, 0); Grid.SetColumn(bOpenBt, 2);
            hBtns.Children.Add(bRunChk); hBtns.Children.Add(bOpenBt);
            _panelHealth.Children.Add(hBtns);
            root.Children.Add(_panelHealth);

            // HyperOS / MIUI explicit reminder
            root.Children.Add(new Border
            {
                Background = ThemeTokens.BrushOf(_t.SurfaceLow),
                BorderBrush = ThemeTokens.BrushOf(SyncFrame.Core.Native.ColorMath.SetAlpha(_t.WarnAmber, "66")),
                BorderThickness = new Thickness(0.9),
                CornerRadius = new CornerRadius(11),
                Padding = new Thickness(10, 7, 10, 7),
                Margin = new Thickness(0, 4, 0, 8),
                Child = new TextBlock { Text = AppStrings.Get(lang, "WizHyperNote"), Foreground = ThemeTokens.BrushOf(_t.WarnAmber), FontSize = 9.4, TextWrapping = TextWrapping.Wrap }
            });

            _txtStatus = new TextBlock { Foreground = ThemeTokens.BrushOf(_t.OkGreen), FontSize = 10.0, TextWrapping = TextWrapping.Wrap, HorizontalAlignment = HorizontalAlignment.Center };
            root.Children.Add(_txtStatus);

            Content = UiFactory.CreateGlassShell(_t, new Thickness(18, 15, 18, 15), root);
            GlassWindowHelper.AttachGlass(this, cfg, _t.CardRadius);

            Closed += delegate { StopMdns(); };
        }

        private void SwitchTab(int tabIdx)
        {
            _panelUsb.Visibility = (tabIdx == 0) ? Visibility.Visible : Visibility.Collapsed;
            _panelPair.Visibility = (tabIdx == 1) ? Visibility.Visible : Visibility.Collapsed;
            _panelHealth.Visibility = (tabIdx == 2) ? Visibility.Visible : Visibility.Collapsed;

            _tabUsb.Background = ThemeTokens.BrushOf((tabIdx == 0) ? _t.Primary : "Transparent");
            _tabUsb.Foreground = ThemeTokens.BrushOf((tabIdx == 0) ? _t.OnPrimary : _t.OnSurfaceVar);
            _tabPair.Background = ThemeTokens.BrushOf((tabIdx == 1) ? _t.Primary : "Transparent");
            _tabPair.Foreground = ThemeTokens.BrushOf((tabIdx == 1) ? _t.OnPrimary : _t.OnSurfaceVar);
            _tabHealth.Background = ThemeTokens.BrushOf((tabIdx == 2) ? _t.Primary : "Transparent");
            _tabHealth.Foreground = ThemeTokens.BrushOf((tabIdx == 2) ? _t.OnPrimary : _t.OnSurfaceVar);

            if (tabIdx == 1) StartQrAndMdns();
            else StopMdns();
            if (tabIdx == 2) RunOnboardingHealthCheck();
            GlassWindowHelper.RefreshClip(this, _t.CardRadius);
        }

        private void RunOnboardingHealthCheck()
        {
            bool fa = (_cfg.Lang == "FA");
            _txtHealthReport.Text = fa ? "در حال بررسی پیش‌نیازها..." : "Checking binaries & phone readiness...";
            ThreadPool.QueueUserWorkItem(delegate
            {
                bool binsOk = _adb.HasRequiredBinaries;
                List<DiscoveredDevice> devs = _adb.ListDevices();
                string devLine = (devs.Count > 0)
                    ? ("✓ " + (fa ? "دستگاه متصل: " : "Device detected: ") + devs[0].DisplayText)
                    : ("○ " + (fa ? "هنوز گوشی متصل نیست (از تب USB یا QR وصل کن)" : "No phone connected yet (use USB or QR tab)"));
                string hyperLine = "";
                if (devs.Count > 0)
                {
                    DeviceProfiler prof = new DeviceProfiler(_adb);
                    DeviceCapabilities caps = prof.ProbeDevice(devs[0].Address, true);
                    if (caps.IsHyperOS)
                    {
                        hyperLine = caps.AdbInputOk
                            ? ("\n✓ " + (fa ? "مجوز HyperOS (USB Debugging Security): فعال" : "HyperOS USB Debugging (Security): Enabled"))
                            : ("\n⚠ " + (fa ? "مجوز HyperOS غیرفعال است — در Developer Options فعالش کن" : "HyperOS Security Settings disabled — enable in Developer Options"));
                    }
                }
                string report =
                    (binsOk ? "✓ " : "✖ ") + (fa ? "ابزارهای ADB و Scrcpy: " : "ADB & scrcpy Binaries: ") + (binsOk ? (fa ? "آماده" : "Ready") : (fa ? "نیازمند دانلود" : "Missing")) + "\n" +
                    devLine + hyperLine + "\n" +
                    "ℹ " + (fa ? "برای پاسخ به تماس روی سیستم، گوشی را یک بار با بلوتوث ویندوز جفت کن." : "Pair your phone once via Windows Bluetooth for two-way PC call audio (HFP).");
                Dispatcher.BeginInvoke(new Action(delegate
                {
                    _txtHealthReport.Text = report;
                }));
            });
        }

        private void StartQrAndMdns()
        {
            StopMdns();
            _qrInfo = QrCodeEncoder.GenerateAdbPairingPayload();
            bool[,] mat = QrCodeEncoder.Encode(_qrInfo.Payload);
            _qrImage.Source = UiFactory.RenderQrBitmap(mat, 5, 3);
            _txtStatus.Text = (_cfg.Lang == "FA") ? "در انتظار اسکن QR توسط گوشی..." : "Waiting for phone to scan QR...";

            _mdns = new MdnsDiscovery();
            _mdns.Start(MdnsDiscovery.ServicePairing, delegate(MdnsEndpoint ep)
            {
                if (_pairingInFlight || ep == null || _qrInfo == null) return;
                if (ep.InstanceName.IndexOf(_qrInfo.ServiceName, StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    _pairingInFlight = true;
                    string hostPort = ep.IpAddress + ":" + ep.Port;
                    Dispatcher.BeginInvoke(new Action(delegate { _txtStatus.Text = "QR scanned! Pairing " + hostPort + "..."; }));
                    AdbResult pr = _adb.PairWireless(hostPort, _qrInfo.Password);
                    Dispatcher.BeginInvoke(new Action(delegate
                    {
                        if (pr.Success)
                        {
                            _txtStatus.Text = "✓ Paired! Discovering connect port...";
                            ListenForConnectEndpoint(ep.IpAddress);
                        }
                        else
                        {
                            _txtStatus.Text = "Pairing failed: " + pr.Error;
                            _pairingInFlight = false;
                        }
                    }));
                }
            });
        }

        private void ListenForConnectEndpoint(string targetIp)
        {
            StopMdns();
            _mdns = new MdnsDiscovery();
            _mdns.Start(MdnsDiscovery.ServiceConnect, delegate(MdnsEndpoint ep)
            {
                if (ep != null && string.Equals(ep.IpAddress, targetIp, StringComparison.OrdinalIgnoreCase) && ep.Port > 0)
                {
                    string target = ep.IpAddress + ":" + ep.Port;
                    if (_adb.EnsureConnected(target, true))
                    {
                        Dispatcher.BeginInvoke(new Action(delegate
                        {
                            ResolvedTarget = target;
                            _txtStatus.Text = "✓ Connected wirelessly: " + target;
                            Close();
                        }));
                    }
                }
            });
        }

        private void StopMdns()
        {
            if (_mdns != null)
            {
                try { _mdns.Dispose(); } catch { }
                _mdns = null;
            }
            _pairingInFlight = false;
        }

        private void RunUsbToWifi()
        {
            int port;
            if (!int.TryParse(_txtPort.Text.Trim(), out port) || port < 1024 || port > 65535) port = 5555;
            _cfg.DefaultPort = port;
            ConfigStore.SaveAtomic(_cfgPath, _cfg);
            _txtStatus.Text = (_cfg.Lang == "FA") ? "در حال بررسی دستگاه USB..." : "Checking USB device...";

            ThreadPool.QueueUserWorkItem(delegate
            {
                List<DiscoveredDevice> devs = _adb.ListDevices();
                DiscoveredDevice usb = null;
                for (int i = 0; i < devs.Count; i++) { if (devs[i].Source == "USB") { usb = devs[i]; break; } }
                if (usb == null)
                {
                    Dispatcher.BeginInvoke(new Action(delegate { _txtStatus.Text = (_cfg.Lang == "FA") ? "هیچ گوشی متصل به USB پیدا نشد." : "No USB Android device detected."; }));
                    return;
                }
                string ip = _adb.GetDeviceWifiIp(usb.Serial);
                bool okTcp = _adb.EnableTcpIp(usb.Serial, port);
                Thread.Sleep(600);
                string target = !string.IsNullOrEmpty(ip) ? (ip + ":" + port) : "";
                bool okConn = okTcp && !string.IsNullOrEmpty(target) && _adb.EnsureConnected(target, true);

                Dispatcher.BeginInvoke(new Action(delegate
                {
                    if (okConn)
                    {
                        ResolvedTarget = target;
                        _txtStatus.Text = "✓ Wireless ADB ready: " + target;
                        Close();
                    }
                    else
                    {
                        _txtStatus.Text = string.IsNullOrEmpty(ip) ? "Could not detect phone Wi-Fi IP (ensure phone is on Wi-Fi)." : ("Enabled tcpip:" + port + " — connect manually to " + target);
                    }
                }));
            });
        }

        private void RunManualPair()
        {
            string addr = _txtPairAddr.Text.Trim();
            string code = _txtPairCode.Text.Trim();
            if (string.IsNullOrEmpty(addr) || string.IsNullOrEmpty(code))
            {
                _txtStatus.Text = "Enter IP:Port and the 6-digit pairing code.";
                return;
            }
            _txtStatus.Text = "Pairing " + addr + "...";
            ThreadPool.QueueUserWorkItem(delegate
            {
                AdbResult pr = _adb.PairWireless(addr, code);
                Dispatcher.BeginInvoke(new Action(delegate
                {
                    if (pr.Success)
                    {
                        string ipOnly = addr.Contains(":") ? addr.Substring(0, addr.IndexOf(':')) : addr;
                        _txtStatus.Text = "✓ Paired! Searching wireless connect port on " + ipOnly + "...";
                        ListenForConnectEndpoint(ipOnly);
                    }
                    else
                    {
                        _txtStatus.Text = "Pair failed: " + pr.Error + " " + pr.Output;
                    }
                }));
            });
        }
    }
}
