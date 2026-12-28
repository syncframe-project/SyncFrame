using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using SyncFrame.Desktop.ViewModels;

namespace SyncFrame.Desktop.Views;

public partial class ToolModalWindow : Window
{
    public ToolModalWindow()
    {
        InitializeComponent();
        ModalDragBar.PointerPressed += (_, e) =>
        {
            if (e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) BeginMoveDrag(e);
        };
    }

    private void OnCloseClick(object? sender, RoutedEventArgs e) => Close();

    private void OnAudioSeekReleased(object? sender, PointerReleasedEventArgs e)
    {
        if (DataContext is MainWindowViewModel vm && sender is Slider s)
            vm.SeekAudioToSeconds(s.Value);
    }

    private async void OnOpenLocalAudioClick(object? sender, RoutedEventArgs e)
    {
        if (DataContext is not MainWindowViewModel vm) return;
        var picked = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "Select Audio File (FLAC / MP3 / WAV / M4A)",
            AllowMultiple = false,
            FileTypeFilter = [new FilePickerFileType("Audio Files") { Patterns = ["*.flac", "*.mp3", "*.wav", "*.m4a", "*.aac", "*.ogg"] }]
        });
        string? p = picked.FirstOrDefault()?.TryGetLocalPath();
        if (!string.IsNullOrEmpty(p)) vm.PlayLocalAudioFile(p);
    }

    private async void OnPhoneTrackDoubleTapped(object? sender, TappedEventArgs e)
    {
        if (DataContext is MainWindowViewModel vm)
            await vm.PlaySelectedPhoneTrackAsync();
    }

    private async void OnFileDoubleTapped(object? sender, TappedEventArgs e)
    {
        if (DataContext is not MainWindowViewModel vm || vm.SelectedFile is null) return;
        if (vm.SelectedFile.IsDirectory) await vm.BrowseRemoteFolderAsync(vm.SelectedFile.FullPath);
        else await vm.QuickLookSelectedImageAsync();
    }

    private async void OnUploadFileClick(object? sender, RoutedEventArgs e)
    {
        if (DataContext is not MainWindowViewModel vm) return;
        var picked = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions { Title = "Select File to Upload to Phone", AllowMultiple = false });
        string? p = picked.FirstOrDefault()?.TryGetLocalPath();
        if (!string.IsNullOrEmpty(p)) await vm.UploadLocalFileAsync(p);
    }

    private async void OnPickFolderClick(object? sender, RoutedEventArgs e)
    {
        if (DataContext is not MainWindowViewModel vm || sender is not Button btn) return;
        string kind = btn.Tag?.ToString() ?? "Downloads";
        var picked = await StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions { Title = $"Select {kind} Folder", AllowMultiple = false });
        string? p = picked.FirstOrDefault()?.TryGetLocalPath();
        if (!string.IsNullOrEmpty(p)) vm.SetCustomFolder(kind, p);
    }

    private async void OnCopyBugReportClick(object? sender, RoutedEventArgs e)
    {
        if (DataContext is not MainWindowViewModel vm) return;
        vm.RefreshBugReportMarkdown();
        if (Clipboard is not null)
        {
            await Clipboard.SetTextAsync(vm.BugReportMarkdown);
            vm.StatusBanner = vm.IsFa ? "✓ گزارش ایمن در کلیپ‌بورد کپی شد!" : "✓ Safe masked report copied to clipboard!";
        }
    }

    private async void OnSaveBugReportClick(object? sender, RoutedEventArgs e)
    {
        if (DataContext is not MainWindowViewModel vm) return;
        vm.RefreshBugReportMarkdown();
        var saved = await StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = "Save Safe Diagnostic Report",
            SuggestedFileName = $"SyncFrame_Report_{DateTime.Now:yyyyMMdd_HHmm}.md",
            DefaultExtension = "md"
        });
        string? p = saved?.TryGetLocalPath();
        if (!string.IsNullOrEmpty(p))
        {
            await File.WriteAllTextAsync(p, vm.BugReportMarkdown);
            vm.StatusBanner = vm.IsFa ? $"✓ ذخیره شد: {p}" : $"✓ Saved: {p}";
        }
    }

    private async void OnBrowseLocalZipClick(object? sender, RoutedEventArgs e)
    {
        if (DataContext is not MainWindowViewModel vm) return;
        var picked = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "Select SyncFrame Update ZIP",
            AllowMultiple = false,
            FileTypeFilter = [new FilePickerFileType("ZIP Archives") { Patterns = ["*.zip"] }]
        });
        string? p = picked.FirstOrDefault()?.TryGetLocalPath();
        if (!string.IsNullOrEmpty(p)) await vm.ApplyLocalZipUpdateAsync(p);
    }
}
