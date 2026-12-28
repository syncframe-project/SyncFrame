using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using SyncFrame.Desktop.ViewModels;

namespace SyncFrame.Desktop.Views;

public partial class MainWindow : Window
{
    private DexWorkspaceWindow? _dexWin;
    private SetupWizardWindow? _wizWin;
    private ToolModalWindow? _toolWin;

    public MainWindow()
    {
        InitializeComponent();
        HeaderDragBar.PointerPressed += (_, e) =>
        {
            if (e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) BeginMoveDrag(e);
        };
        DataContextChanged += OnDataContextChanged;
        KeyDown += OnKeyDown;
        AddHandler(DragDrop.DragOverEvent, OnZipDragOver);
        AddHandler(DragDrop.DropEvent, OnZipDrop);
    }

    private void OnDataContextChanged(object? sender, EventArgs e)
    {
        if (DataContext is not MainWindowViewModel vm) return;
        vm.OpenDexWindowRequested += OpenDexWorkspaceWindow;
        vm.OpenSetupWizardRequested += OpenSetupWizardWindow;
        vm.OpenToolModalRequested += OpenToolModalWindow;
    }

    private void OpenDexWorkspaceWindow()
    {
        if (DataContext is not MainWindowViewModel vm) return;
        if (_dexWin is { IsVisible: true }) { _dexWin.Activate(); return; }
        _dexWin = new DexWorkspaceWindow { DataContext = vm };
        _dexWin.Closed += (_, _) => _dexWin = null;
        _dexWin.Show();
    }

    private void OpenSetupWizardWindow()
    {
        if (DataContext is not MainWindowViewModel vm) return;
        if (_wizWin is { IsVisible: true }) { _wizWin.Activate(); return; }
        _wizWin = new SetupWizardWindow { DataContext = vm };
        _wizWin.Closed += (_, _) => _wizWin = null;
        _wizWin.Show(this);
    }

    private void OpenToolModalWindow(string modalName)
    {
        if (DataContext is not MainWindowViewModel vm) return;
        if (_toolWin is { IsVisible: true }) { _toolWin.Activate(); return; }
        _toolWin = new ToolModalWindow { DataContext = vm };
        _toolWin.Closed += (_, _) => _toolWin = null;
        _toolWin.Show(this);
    }

    private void OnMinimizeClick(object? sender, RoutedEventArgs e) => WindowState = WindowState.Minimized;
    private void OnCloseClick(object? sender, RoutedEventArgs e) => Close();

    private void OnZipDragOver(object? sender, DragEventArgs e)
    {
        e.DragEffects = DragDropEffects.Copy;
        e.Handled = true;
    }

    private async void OnZipDrop(object? sender, DragEventArgs e)
    {
        if (DataContext is not MainWindowViewModel vm) return;
        var files = e.DataTransfer.TryGetFiles();
        if (files is null) return;
        foreach (var item in files)
        {
            string? path = item.TryGetLocalPath();
            if (!string.IsNullOrEmpty(path) && path.EndsWith(".zip", StringComparison.OrdinalIgnoreCase))
            {
                await vm.ApplyLocalZipUpdateAsync(path);
                break;
            }
        }
    }

    private void OnKeyDown(object? sender, KeyEventArgs e)
    {
        if (DataContext is MainWindowViewModel vm && e.Key == Key.P && e.KeyModifiers.HasFlag(KeyModifiers.Control) && e.KeyModifiers.HasFlag(KeyModifiers.Alt))
        {
            e.Handled = true;
            vm.TogglePrivacyShield();
        }
    }
}
