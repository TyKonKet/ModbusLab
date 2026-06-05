using System.Windows;

namespace ModbusLab;

public partial class LogBytesWindow
{
    private readonly string _rawBytes;

    public LogBytesWindow(string title, string rawBytes, string displayBytes)
    {
        _rawBytes = rawBytes;
        InitializeComponent();
        Title = title;
        LogBytesTitleBar.Title = title;
        BytesText.Text = displayBytes;
    }

    private void Copy_Click(object sender, RoutedEventArgs e)
    {
        Clipboard.SetText(_rawBytes);
    }
}
