using Avalonia.Controls;
using Avalonia.Interactivity;

namespace SyncFrame.Desktop.Views;

public partial class SetupWizardWindow : Window
{
    public SetupWizardWindow()
    {
        InitializeComponent();
        WizDragBar.PointerPressed += (_, e) =>
        {
            if (e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) BeginMoveDrag(e);
        };
    }

    private void OnCloseClick(object? sender, RoutedEventArgs e) => Close();
}
