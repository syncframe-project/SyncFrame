using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using SyncFrame.Core;
using SyncFrame.Desktop.ViewModels;

namespace SyncFrame.Desktop.Views;

public partial class MainWindow : Window
{
    private DexWorkspaceWindow? _dexWin;
    private SetupWizardWindow? _wizWin;
    private ToolModalWindow? _toolWin;
    private AudioCoverWindow? _coverWin;
    private AudioCapsuleWindow? _capsuleWin;

    public MainWindow()
    {
        InitializeComponent();
        HeaderDragBar.PointerPressed += (_, e) =>
        {
            if (e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) BeginMoveDrag(e);
        };
        DataContextChanged += OnDataContextChanged;
        KeyDown += OnKeyDown;
        AddHandler(DragDrop.DragOverEvent, OnFilesDragOver);
        AddHandler(DragDrop.DropEvent, OnFilesDrop);
    }

    private void OnDataContextChanged(object? sender, EventArgs e)
    {
        if (DataContext is not MainWindowViewModel vm) return;
        vm.OpenDexWindowRequested += OpenDexWorkspaceWindow;
        vm.OpenSetupWizardRequested += OpenSetupWizardWindow;
        vm.OpenToolModalRequested += OpenToolModalWindow;
        vm.OpenAudioCoverRequested += OpenAudioCoverWindow;
        vm.OpenAudioCapsuleRequested += OpenAudioCapsuleWindow;
    }

    private void SafeShowChild(Window child)
    {
        try
        {
            Window? owner = (_dexWin is { IsVisible: true }) ? _dexWin : (IsVisible ? this : null);
            if (owner is not null) child.Show(owner);
            else child.Show();
        }
        catch (Exception ex)
        {
            AppLogger.Exception("WindowShow", ex);
            try { child.Show(); } catch { }
        }
    }

    private void OpenDexWorkspaceWindow()
    {
        if (DataContext is not MainWindowViewModel vm) return;
        if (_dexWin is { IsVisible: true }) { _dexWin.Activate(); return; }
        vm.OnEnterDexWorkspace();
        _dexWin = new DexWorkspaceWindow { DataContext = vm };
        _dexWin.Closed += (_, _) =>
        {
            _dexWin = null;
            vm.OnExitDexWorkspace();
            try { Show(); WindowState = WindowState.Normal; Activate(); } catch { }
        };
        Hide();
        _dexWin.Show();
    }

    private void OpenSetupWizardWindow()
    {
        if (DataContext is not MainWindowViewModel vm) return;
        if (_wizWin is { IsVisible: true }) { _wizWin.Activate(); return; }
        _wizWin = new SetupWizardWindow { DataContext = vm };
        _wizWin.Closed += (_, _) => _wizWin = null;
        SafeShowChild(_wizWin);
    }

    private void OpenToolModalWindow(string modalName)
    {
        if (DataContext is not MainWindowViewModel vm) return;
        if (_toolWin is { IsVisible: true }) { _toolWin.Activate(); return; }
        _toolWin = new ToolModalWindow { DataContext = vm };
        _toolWin.Closed += (_, _) => _toolWin = null;
        SafeShowChild(_toolWin);
    }

    private void OpenAudioCoverWindow()
    {
        if (DataContext is not MainWindowViewModel vm) return;
        if (_coverWin is { IsVisible: true }) { _coverWin.Activate(); return; }
        _coverWin = new AudioCoverWindow { DataContext = vm };
        _coverWin.Closed += (_, _) => _coverWin = null;
        _coverWin.Show();
    }

    private void OpenAudioCapsuleWindow()
    {
        if (DataContext is not MainWindowViewModel vm) return;
        if (_capsuleWin is { IsVisible: true }) { _capsuleWin.Activate(); return; }
        _capsuleWin = new AudioCapsuleWindow { DataContext = vm };
        _capsuleWin.Closed += (_, _) => _capsuleWin = null;
        _capsuleWin.Show();
    }

    private void OnMinimizeClick(object? sender, RoutedEventArgs e) => WindowState = WindowState.Minimized;
    private void OnCloseClick(object? sender, RoutedEventArgs e) => Close();

    private void OnFilesDragOver(object? sender, DragEventArgs e)
    {
        e.DragEffects = DragDropEffects.Copy;
        e.Handled = true;
    }

    private async void OnFilesDrop(object? sender, DragEventArgs e)
    {
        if (DataContext is not MainWindowViewModel vm) return;
        var files = e.DataTransfer.TryGetFiles();
        if (files is null) return;
        var paths = files.Select(f => f.TryGetLocalPath()).Where(p => !string.IsNullOrEmpty(p)).Cast<string>().ToList();
        if (paths.Count == 0) return;

        if (paths.Count == 1 && paths[0].EndsWith(".zip", StringComparison.OrdinalIgnoreCase) &&
            Path.GetFileName(paths[0]).Contains("SyncFrame", StringComparison.OrdinalIgnoreCase))
        {
            await vm.ApplyLocalZipUpdateAsync(paths[0]);
            return;
        }
        await vm.HandleDroppedLocalFilesAsync(paths, targetFolder: "/sdcard/Download", alsoPinToSuperHub: true);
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
