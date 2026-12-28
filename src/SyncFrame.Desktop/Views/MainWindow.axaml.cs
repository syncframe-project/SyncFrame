using Avalonia.Controls;
using Avalonia.Input;
using SyncFrame.Desktop.ViewModels;

namespace SyncFrame.Desktop.Views;

public partial class MainWindow : Window
{
    public MainWindow()
    {
        InitializeComponent();
        KeyDown += OnWindowKeyDown;
    }

    private void OnWindowKeyDown(object? sender, KeyEventArgs e)
    {
        if (DataContext is not MainWindowViewModel vm) return;

        if (e.Key == Key.P && e.KeyModifiers.HasFlag(KeyModifiers.Control) && e.KeyModifiers.HasFlag(KeyModifiers.Alt))
        {
            e.Handled = true;
            vm.TogglePrivacyShield();
            return;
        }

        if (e.Key == Key.Escape && vm.CalibrationOverlayVisible)
        {
            e.Handled = true;
            vm.CancelFivePointCalibration();
            return;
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
