using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using SyncFrame.Core;

namespace SyncFrame.Desktop.Controls;

/// <summary>
/// Crisp GPU-rendered 29x29 QR Code control for zero-friction Companion Wi-Fi Pairing &amp; AOSP Wireless ADB!
/// </summary>
public sealed class QrMatrixControl : Control
{
    public static readonly StyledProperty<string> PayloadProperty =
        AvaloniaProperty.Register<QrMatrixControl, string>(nameof(Payload), "");

    private bool[,]? _matrix;

    static QrMatrixControl()
    {
        AffectsRender<QrMatrixControl>(PayloadProperty);
    }

    public string Payload
    {
        get => GetValue(PayloadProperty);
        set => SetValue(PayloadProperty, value);
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == PayloadProperty)
        {
            string val = change.GetNewValue<string>() ?? "";
            _matrix = string.IsNullOrWhiteSpace(val) ? null : QrCodeEncoder.EncodeMatrix29(val);
        }
    }

    public override void Render(DrawingContext context)
    {
        base.Render(context);
        double side = Math.Min(Bounds.Width, Bounds.Height);
        if (side < 24) return;

        // Crisp high-contrast white quiet-zone plate for instant phone camera scanning
        context.DrawRectangle(Brushes.White, null, new Rect(0, 0, side, side), 12, 12);

        var grid = _matrix ?? QrCodeEncoder.EncodeMatrix29(Payload);
        int n = grid.GetLength(0);
        double pad = side * 0.08;
        double cell = (side - pad * 2.0) / n;

        for (int r = 0; r < n; r++)
        {
            for (int c = 0; c < n; c++)
            {
                if (!grid[r, c]) continue;
                context.FillRectangle(Brushes.Black, new Rect(pad + c * cell, pad + r * cell, cell + 0.35, cell + 0.35));
            }
        }
    }
}
