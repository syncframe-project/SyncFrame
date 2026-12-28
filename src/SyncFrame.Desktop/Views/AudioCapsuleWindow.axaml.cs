using Avalonia.Controls;
using Avalonia.Interactivity;

namespace SyncFrame.Desktop.Views;

public partial class AudioCapsuleWindow : Window
{
    public AudioCapsuleWindow()
    {
        InitializeComponent();
        CapDragBar.PointerPressed += (_, e) =>
        {
            if (e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) BeginMoveDrag(e);
        };
    }

    private void OnCloseClick(object? sender, RoutedEventArgs e) => Close();
}
