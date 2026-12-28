using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using SyncFrame.Desktop.ViewModels;

namespace SyncFrame.Desktop.Views;

public partial class AudioCoverWindow : Window
{
    public AudioCoverWindow()
    {
        InitializeComponent();
        CoverDragBar.PointerPressed += (_, e) =>
        {
            if (e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) BeginMoveDrag(e);
        };
    }

    private void OnCloseClick(object? sender, RoutedEventArgs e) => Close();

    private void OnSeekReleased(object? sender, PointerReleasedEventArgs e)
    {
        if (DataContext is MainWindowViewModel vm && sender is Slider s)
            vm.UnifiedMediaSeek(s.Value);
    }
}
