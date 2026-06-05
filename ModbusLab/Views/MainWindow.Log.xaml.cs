using ModbusLab.Models;
using ModbusLab.Runtime;
using ModbusLab.Services;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;

namespace ModbusLab;

public partial class MainWindow
{
    private void ClearLog_Click(object sender, RoutedEventArgs e)
    {
        ClearLiveUpdateFreeze("Log");
        SelectedRuntime?.Server.ClearLogs();
        ClearLogFooter();
        RefreshLiveViews();
    }

    private void LogContextMenu_Opened(object sender, RoutedEventArgs e)
    {
        ClearSelectedLogMenuItem.IsEnabled = LogGrid.SelectedItems.OfType<ModbusLogEntry>().Any();
        ClearAllLogMenuItem.IsEnabled = LogGrid.Items.OfType<ModbusLogEntry>().Any();
    }

    private void ClearSelectedLog_Click(object sender, RoutedEventArgs e)
    {
        if (SelectedRuntime is not { } runtime)
        {
            return;
        }

        var keys = LogGrid.SelectedItems.OfType<ModbusLogEntry>().Select(x => x.Key).ToList();
        if (keys.Count == 0)
        {
            return;
        }

        ClearLiveUpdateFreeze("Log");
        runtime.Server.ClearLogs(keys);
        RefreshLiveViews();
    }

    private void LogGrid_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        var selected = LogGrid.SelectedItems.OfType<ModbusLogEntry>().ToList();
        if (selected.Count == 0)
        {
            ClearLogFooter();
            return;
        }

        if (selected.Count > 1)
        {
            var operations = selected.Select(x => x.Operation).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            var functions = selected.Select(x => x.FunctionCode).Distinct().ToList();
            var clients = selected.Select(x => x.Client).Distinct(StringComparer.Ordinal).ToList();
            var units = selected.Select(x => x.UnitId).Distinct().ToList();

            LogSummaryTitle.Text = $"{selected.Count} log entries selected";
            LogFooterOperationDot.SetResourceReference(
                Shape.FillProperty,
                operations.Count == 1 ? GetModbusOperationBrushKey(operations[0], functions.Count == 1 ? functions[0] : null, null) : "ModbusUnknownFunctionBrush");
            var readCount = selected.Count(x => x.Operation == "Read");
            var writeCount = selected.Count(x => x.Operation == "Write");
            var readWriteCount = selected.Count(x => x.Operation == "Read/write");
            LogOperationBadge.Text = readWriteCount > 0
                ? $"{readCount} read / {writeCount} write / {readWriteCount} read-write"
                : $"{readCount} read / {writeCount} write";
            LogResultBadge.Text = $"{selected.Count(x => x.IsError)} errors";
            LogCountBadge.Text = $"{selected.Sum(x => x.Count):N0} requests";
            LogUnitText.Text = units.Count == 1 ? units[0].ToString(CultureInfo.InvariantCulture) : $"{units.Count} units";
            LogClientText.Text = clients.Count == 1 ? clients[0] : $"{clients.Count} clients";
            LogFunctionCodeText.Text = functions.Count == 1 ? functions[0].ToString(CultureInfo.InvariantCulture) : $"{functions.Count}";
            LogFunctionText.Text = functions.Count == 1 ? selected[0].Function : "mixed";
            LogFirstSeenText.Text = FormatClientTimestamp(selected.Min(x => x.FirstTimestamp));
            LogTimingText.Text = FormatClientTimestamp(selected.Max(x => x.LastTimestamp));
            LogRequestRawText.Text = "-";
            LogResponseRawText.Text = "-";
            SetLogPayloadButtons(false, false);
            return;
        }

        var entry = selected[0];
        LogSummaryTitle.Text = entry.Summary;
        LogFooterOperationDot.SetResourceReference(Shape.FillProperty, GetModbusOperationBrushKey(entry.Operation, entry.FunctionCode, null));
        LogOperationBadge.Text = entry.Operation;
        LogResultBadge.Text = entry.Result;
        LogCountBadge.Text = $"{entry.Count:N0} requests";
        LogUnitText.Text = entry.UnitId.ToString(CultureInfo.InvariantCulture);
        LogClientText.Text = entry.Client;
        LogFunctionCodeText.Text = entry.FunctionCode.ToString(CultureInfo.InvariantCulture);
        LogFunctionText.Text = entry.Function;
        LogFirstSeenText.Text = entry.FirstSeen;
        LogTimingText.Text = entry.LastSeen;
        LogRequestRawText.Text = entry.RequestHex;
        LogResponseRawText.Text = DisplayOrFallback(entry.ResponseHex);
        SetLogPayloadButtons(
            !string.IsNullOrWhiteSpace(entry.RequestHex),
            !string.IsNullOrWhiteSpace(entry.ResponseHex));
    }

    private void ClearLogFooter()
    {
        LogFooterOperationDot.ClearValue(Shape.FillProperty);
        LogFooterOperationDot.Fill = Brushes.Gray;
        LogSummaryTitle.Text = "No log entry selected";
        LogOperationBadge.Text = "No selection";
        LogResultBadge.Text = "-";
        LogCountBadge.Text = "-";
        LogUnitText.Text = "-";
        LogClientText.Text = "-";
        LogFunctionCodeText.Text = "-";
        LogFunctionText.Text = "-";
        LogFirstSeenText.Text = "-";
        LogTimingText.Text = "-";
        LogRequestRawText.Text = "-";
        LogResponseRawText.Text = "-";
        SetLogPayloadButtons(false, false);
    }

    private void SetLogPayloadButtons(bool requestEnabled, bool responseEnabled)
    {
        OpenRequestBytesButton.IsEnabled = requestEnabled;
        OpenResponseBytesButton.IsEnabled = responseEnabled;
    }

    private void OpenRequestBytes_Click(object sender, RoutedEventArgs e)
    {
        if (LogGrid.SelectedItem is ModbusLogEntry entry)
        {
            ShowLogBytesWindow("Request bytes", entry.RequestHex);
        }
    }

    private void OpenResponseBytes_Click(object sender, RoutedEventArgs e)
    {
        if (LogGrid.SelectedItem is ModbusLogEntry entry)
        {
            ShowLogBytesWindow("Response bytes", entry.ResponseHex);
        }
    }

    private void ShowLogBytesWindow(string title, string bytes)
    {
        if (string.IsNullOrWhiteSpace(bytes))
        {
            return;
        }

        var window = new LogBytesWindow(title, bytes, FormatHexForDisplay(bytes))
        {
            Owner = this
        };

        ApplyLogBytesWindowPlacement(window);
        window.Closing += (_, _) => SaveLogBytesWindowPlacement(window);
        window.ShowDialog();
    }

    private void ApplyLogBytesWindowPlacement(Window window)
    {
        var state = _viewModel.Project.UiState;
        WindowPlacementService.Apply(
            window,
            state.LogBytesWindowPlacementSaved,
            state.LogBytesWindowLeft,
            state.LogBytesWindowTop,
            state.LogBytesWindowWidth,
            state.LogBytesWindowHeight,
            620,
            520);
    }

    private void SaveLogBytesWindowPlacement(Window window)
    {
        if (!WindowPlacementService.TryCapture(window, out var bounds))
        {
            return;
        }

        var state = _viewModel.Project.UiState;
        state.LogBytesWindowLeft = bounds.Left;
        state.LogBytesWindowTop = bounds.Top;
        state.LogBytesWindowWidth = Math.Max(window.MinWidth, bounds.Width);
        state.LogBytesWindowHeight = Math.Max(window.MinHeight, bounds.Height);
        state.LogBytesWindowPlacementSaved = true;
        _viewModel.SaveNow(createBackup: false);
    }

    private static string FormatHexForDisplay(string bytes)
    {
        var tokens = bytes.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (tokens.Length <= 16)
        {
            return string.Join(' ', tokens);
        }

        return string.Join(
            Environment.NewLine,
            tokens.Chunk(24).Select(chunk => string.Join(' ', chunk)));
    }

    private static string? GetLogKey(ModbusLogEntry? entry)
    {
        return entry?.Key;
    }

    private static string DisplayOrFallback(string? value)
    {
        return string.IsNullOrWhiteSpace(value) ? "n/a" : value;
    }

    private static string GetModbusOperationBrushKey(string? access, byte? functionCode, MemoryArea? area)
    {
        if (string.Equals(access, "Read/write", StringComparison.OrdinalIgnoreCase))
        {
            return functionCode == 23 ? "ModbusWriteHoldingRegistersBrush" : "ModbusUnknownFunctionBrush";
        }

        if (string.Equals(access, "Write", StringComparison.OrdinalIgnoreCase))
        {
            return functionCode switch
            {
                5 or 15 => "ModbusWriteCoilsBrush",
                6 or 16 or 23 => "ModbusWriteHoldingRegistersBrush",
                22 => "ModbusWriteMaskRegisterBrush",
                _ => area == MemoryArea.Coils ? "ModbusWriteCoilsBrush" : "ModbusWriteBrush"
            };
        }

        if (string.Equals(access, "Read", StringComparison.OrdinalIgnoreCase))
        {
            return functionCode switch
            {
                1 => "ModbusReadCoilsBrush",
                2 => "ModbusReadDiscreteInputsBrush",
                3 or 23 => "ModbusReadHoldingRegistersBrush",
                4 => "ModbusReadInputRegistersBrush",
                _ => area switch
                {
                    MemoryArea.Coils => "ModbusReadCoilsBrush",
                    MemoryArea.DiscreteInputs => "ModbusReadDiscreteInputsBrush",
                    MemoryArea.HoldingRegisters => "ModbusReadHoldingRegistersBrush",
                    MemoryArea.InputRegisters => "ModbusReadInputRegistersBrush",
                    _ => "ModbusReadBrush"
                }
            };
        }

        return "ModbusUnknownFunctionBrush";
    }
}


