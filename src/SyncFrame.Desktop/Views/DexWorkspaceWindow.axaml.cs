using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using SyncFrame.Desktop.ViewModels;

namespace SyncFrame.Desktop.Views;

public partial class DexWorkspaceWindow : Window
{
    public DexWorkspaceWindow()
    {
        InitializeComponent();
        KeyDown += OnDexKeyDown;
    }

    private void OnCloseDexClick(object? sender, RoutedEventArgs e) => Close();

    private void OnDexKeyDown(object? sender, KeyEventArgs e)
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
