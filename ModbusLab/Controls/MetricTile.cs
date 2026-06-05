using System.Windows;
using System.Windows.Controls;
using UiCard = Wpf.Ui.Controls.Card;
using UiTextBlock = Wpf.Ui.Controls.TextBlock;

namespace ModbusLab.Controls;

public sealed class MetricTile : UiCard
{
    private readonly UiTextBlock _caption = new();
    private readonly UiTextBlock _value = new();

    public MetricTile()
    {
        Padding = new Thickness(12, 10, 12, 10);
        Margin = new Thickness(0, 0, 10, 10);
        BorderThickness = new Thickness(1);
        SetResourceReference(BackgroundProperty, "ControlFillColorDefaultBrush");
        SetResourceReference(BorderBrushProperty, "ControlStrokeColorDefaultBrush");

        _caption.FontSize = 12;
        _caption.FontWeight = FontWeights.SemiBold;
        _caption.SetResourceReference(TextBlock.ForegroundProperty, "TextFillColorSecondaryBrush");
        _value.FontSize = 18;
        _value.Text = "0";
        _value.SetResourceReference(TextBlock.ForegroundProperty, "TextFillColorPrimaryBrush");

        Content = new StackPanel
        {
            Children =
            {
                _caption,
                _value
            }
        };
    }

    public string Caption
    {
        get => _caption.Text;
        set => _caption.Text = value;
    }

    public string Value
    {
        get => _value.Text;
        set => _value.Text = value;
    }

    public double ValueFontSize
    {
        get => _value.FontSize;
        set => _value.FontSize = value;
    }

    public FontWeight ValueFontWeight
    {
        get => _value.FontWeight;
        set => _value.FontWeight = value;
    }

    public double CaptionFontSize
    {
        get => _caption.FontSize;
        set => _caption.FontSize = value;
    }
}
