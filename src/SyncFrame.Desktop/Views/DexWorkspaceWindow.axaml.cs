using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using SyncFrame.Core;
using SyncFrame.Desktop.ViewModels;

namespace SyncFrame.Desktop.Views;

public partial class DexWorkspaceWindow : Window
{
    private bool _draggingWidgets;
    private Point _widgetDragOrigin;
    private double _widgetOffX;
    private double _widgetOffY;

    public DexWorkspaceWindow()
    {
        InitializeComponent();
        AddHandler(KeyDownEvent, OnDexKeyDownTunnel, RoutingStrategies.Tunnel);
        AddHandler(DragDrop.DragOverEvent, OnDexDragOver);
        AddHandler(DragDrop.DropEvent, OnDexDrop);
    }

    private void OnCloseDexClick(object? sender, RoutedEventArgs e) => Close();

    private void OnBackdropDismissSheet(object? sender, PointerPressedEventArgs e)
    {
        if (DataContext is MainWindowViewModel vm) vm.CloseDexSheet();
    }

    private void OnDexDragOver(object? sender, DragEventArgs e)
    {
        e.DragEffects = DragDropEffects.Copy;
        e.Handled = true;
    }

    private async void OnDexDrop(object? sender, DragEventArgs e)
    {
        if (DataContext is not MainWindowViewModel vm) return;
        var files = e.DataTransfer.TryGetFiles();
        if (files is null) return;
        var paths = files.Select(f => f.TryGetLocalPath()).Where(p => !string.IsNullOrEmpty(p)).Cast<string>().ToList();
        if (paths.Count > 0)
            await vm.HandleDroppedLocalFilesAsync(paths, targetFolder: "/sdcard/Download", alsoPinToSuperHub: true);
    }

    private void OnWidgetPanelPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (DataContext is not MainWindowViewModel vm || vm.DexLayoutLocked) return;
        if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) return;
        if (e.Source is TextBox or Button or Slider) return;
        _draggingWidgets = true;
        _widgetDragOrigin = e.GetPosition(this);
        e.Pointer.Capture(DexWidgetDockPanel);
    }

    private void OnWidgetPanelPointerMoved(object? sender, PointerEventArgs e)
    {
        if (!_draggingWidgets) return;
        Point cur = e.GetPosition(this);
        double nx = Math.Clamp(_widgetOffX + (cur.X - _widgetDragOrigin.X), -900, 120);
        double ny = Math.Clamp(_widgetOffY + (cur.Y - _widgetDragOrigin.Y), -40, 380);
        DexWidgetDockPanel.RenderTransform = new TranslateTransform(nx, ny);
    }

    private void OnWidgetPanelPointerReleased(object? sender, PointerReleasedEventArgs e)
    {
        if (!_draggingWidgets) return;
        _draggingWidgets = false;
        if (DexWidgetDockPanel.RenderTransform is TranslateTransform tt) { _widgetOffX = tt.X; _widgetOffY = tt.Y; }
        e.Pointer.Capture(null);
    }

    private void OnLaunchPhoneAppClick(object? sender, RoutedEventArgs e)
    {
        if (DataContext is MainWindowViewModel vm && sender is Button btn && btn.Tag is PhoneAppDisplayItem app)
            vm.LaunchPhoneAppWindow(app);
    }

    private void OnBindPhoneWidgetClick(object? sender, RoutedEventArgs e)
    {
        if (DataContext is MainWindowViewModel vm && sender is Button btn && btn.Tag is CompanionWidgetEntry entry)
            vm.BindPhoneWidget(entry);
    }

    private void OnPhoneVolumeSliderReleased(object? sender, PointerReleasedEventArgs e)
    {
        if (DataContext is MainWindowViewModel vm && sender is Slider s)
            vm.PushPhoneVolumeToCompanion((int)Math.Round(s.Value));
    }

    private void OnDynamicHubSeekReleased(object? sender, PointerReleasedEventArgs e)
    {
        if (DataContext is MainWindowViewModel vm && sender is Slider s)
            vm.UnifiedMediaSeek(s.Value);
    }

    private void OnDismissNotifClick(object? sender, RoutedEventArgs e)
    {
        if (DataContext is MainWindowViewModel vm && sender is Button btn && btn.Tag is CompanionNotificationItem n)
            vm.DismissNotification(n);
    }

    private void OnReplyNotifClick(object? sender, RoutedEventArgs e)
    {
        if (DataContext is MainWindowViewModel vm && sender is Button btn && btn.Tag is CompanionNotificationItem n)
            vm.ReplyNotification(n);
    }

    private void OnDexKeyDownTunnel(object? sender, KeyEventArgs e)
    {
        if (DataContext is not MainWindowViewModel vm) return;
        if (e.Key == Key.P && e.KeyModifiers.HasFlag(KeyModifiers.Control) && e.KeyModifiers.HasFlag(KeyModifiers.Alt))
        {
            e.Handled = true; vm.TogglePrivacyShield(); return;
        }
        if (e.Key == Key.Escape)
        {
            if (vm.CalibrationOverlayVisible) { e.Handled = true; vm.CancelFivePointCalibration(); return; }
            if (vm.HasOpenDexSheet) { e.Handled = true; vm.CloseDexSheet(); return; }
        }
        if (e.Key == Key.Space && e.KeyModifiers == KeyModifiers.None)
        {
            if (FocusManager?.GetFocusedElement() is TextBox) return;
            e.Handled = true;
            if (vm.CalibrationOverlayVisible) vm.CaptureCurrentCalibrationPoint();
            else vm.HandleSpaceHotkeySafe();
        }
    }
}
