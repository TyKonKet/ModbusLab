using ModbusLab.Models;
using ModbusLab.Runtime;
using System.Globalization;

namespace ModbusLab;

public sealed partial class ModbusTcpServer
{
    private void ApplyWriteReactions(MemoryArea area, int startAddress, IReadOnlyList<ushort> values, bool respectWriteMode = true)
    {
        if (respectWriteMode && _profile.WriteMode is ModbusWriteMode.IgnoreWrites or ModbusWriteMode.LogOnly)
        {
            return;
        }

        foreach (var rule in _profile.WriteReactionRules.ToList())
        {
            if (!rule.Enabled || rule.TriggerArea != area)
            {
                continue;
            }

            if (!TryReadReactionTriggerValue(rule, area, startAddress, values, out var triggerValue, out var triggerDataType, out _))
            {
                continue;
            }

            if (!MatchesReactionValue(rule, triggerValue))
            {
                continue;
            }

            rule.HitCount++;
            rule.LastHit = DateTimeOffset.Now;
            if (rule.DelayMs <= 0)
            {
                ExecuteWriteReaction(rule);
                continue;
            }

            _ = Task.Run(async () =>
            {
                await Task.Delay(rule.DelayMs);
                ExecuteWriteReaction(rule);
            });
        }
    }

    private bool TryReadReactionTriggerValue(
        WriteReactionRule rule,
        MemoryArea writtenArea,
        int writtenStartAddress,
        IReadOnlyList<ushort> writtenValues,
        out string triggerValue,
        out string triggerDataType,
        out ushort rawTriggerValue)
    {
        triggerValue = "";
        triggerDataType = WatchDataTypes.UInt16;
        rawTriggerValue = 0;

        if (rule.TriggerKind == WriteReactionEndpointKind.Watch)
        {
            var watch = FindWatch(rule.TriggerWatchName);
            if (watch is null || watch.Area != writtenArea || !RangesOverlap(writtenStartAddress, writtenValues.Count, watch.Address, GetWatchRangeLength(watch)))
            {
                return false;
            }

            triggerDataType = watch.DataType;
            triggerValue = ReadWatchValue(watch);
            rawTriggerValue = TryReadRawWatchValue(watch);
            return true;
        }

        if (!RangesOverlap(writtenStartAddress, writtenValues.Count, rule.TriggerAddress, 1))
        {
            return false;
        }

        var offset = rule.TriggerAddress - writtenStartAddress;
        if (offset < 0 || offset >= writtenValues.Count)
        {
            return false;
        }

        rawTriggerValue = writtenValues[offset];
        triggerDataType = writtenArea is MemoryArea.Coils or MemoryArea.DiscreteInputs ? WatchDataTypes.Bool : WatchDataTypes.UInt16;
        triggerValue = triggerDataType == WatchDataTypes.Bool
            ? (rawTriggerValue == 0 ? "False" : "True")
            : rawTriggerValue.ToString(CultureInfo.InvariantCulture);
        return true;
    }

    private void ExecuteWriteReaction(WriteReactionRule rule)
    {
        try
        {
            switch (rule.Action)
            {
                case WriteReactionAction.WriteValue:
                    WriteReactionTargetValue(rule, rule.Value);
                    break;
                case WriteReactionAction.ResetTrigger:
                    ResetReactionTrigger(rule);
                    break;
                case WriteReactionAction.ToggleBit:
                    ToggleReactionTarget(rule);
                    break;
                case WriteReactionAction.IncrementRegister:
                    IncrementReactionTarget(rule);
                    break;
            }
        }
        catch (Exception ex) when (ex is ModbusException or InvalidOperationException or FormatException or OverflowException or ArgumentException)
        {
            LastError = ex.Message;
        }
    }

    private void WriteReactionTargetValue(WriteReactionRule rule, string value)
    {
        if (rule.TargetKind == WriteReactionEndpointKind.Watch)
        {
            if (FindWatch(rule.TargetWatchName) is { } watch)
            {
                WriteWatchValue(watch, value);
            }

            return;
        }

        if (rule.TargetArea is MemoryArea.Coils or MemoryArea.DiscreteInputs)
        {
            _store.WriteBit(rule.TargetArea, rule.TargetAddress, TryParseBoolLike(value, out var bit) && bit, markAccess: false);
            return;
        }

        WriteReactionValue(rule.TargetArea, rule.TargetAddress, ParseReactionValue(value));
    }

    private void ResetReactionTrigger(WriteReactionRule rule)
    {
        if (rule.TriggerKind == WriteReactionEndpointKind.Watch)
        {
            if (FindWatch(rule.TriggerWatchName) is { } watch)
            {
                WriteWatchValue(watch, GetNeutralWatchValue(watch));
            }

            return;
        }

        if (rule.TriggerArea is MemoryArea.Coils or MemoryArea.DiscreteInputs)
        {
            _store.WriteBit(rule.TriggerArea, rule.TriggerAddress, false, markAccess: false);
            return;
        }

        WriteReactionValue(rule.TriggerArea, rule.TriggerAddress, 0);
    }

    private void ToggleReactionTarget(WriteReactionRule rule)
    {
        if (rule.TargetKind == WriteReactionEndpointKind.Watch)
        {
            if (FindWatch(rule.TargetWatchName) is { } watch)
            {
                WriteWatchValue(watch, TryReadRawWatchValue(watch) == 0 ? "true" : "false");
            }

            return;
        }

        if (rule.TargetArea is MemoryArea.Coils or MemoryArea.DiscreteInputs)
        {
            var current = _store.ReadBits(rule.TargetArea, rule.TargetAddress, 1, markAccess: false)[0];
            _store.WriteBit(rule.TargetArea, rule.TargetAddress, !current, markAccess: false);
            return;
        }

        var value = _store.ReadRegisters(rule.TargetArea, rule.TargetAddress, 1, markAccess: false)[0];
        WriteReactionValue(rule.TargetArea, rule.TargetAddress, value == 0 ? (ushort)1 : (ushort)0);
    }

    private void IncrementReactionTarget(WriteReactionRule rule)
    {
        if (rule.TargetKind == WriteReactionEndpointKind.Watch)
        {
            if (FindWatch(rule.TargetWatchName) is { } watch && IsNumericWatch(watch))
            {
                var current = ReadWatchValue(watch);
                var step = GetReactionIncrementStep(rule.Value);
                if (watch.DataType is WatchDataTypes.Float32 or WatchDataTypes.Double)
                {
                    if (!TryParseFlexibleDouble(current, out var currentValue))
                    {
                        throw new FormatException($"Watch '{watch.Name}' does not contain a numeric value.");
                    }

                    WriteWatchValue(watch, (currentValue + step).ToString("G17", CultureInfo.InvariantCulture));
                }
                else
                {
                    if (!TryParseFlexibleDecimal(current, out var currentValue))
                    {
                        throw new FormatException($"Watch '{watch.Name}' does not contain an integral value.");
                    }

                    WriteWatchValue(watch, (currentValue + (decimal)step).ToString(CultureInfo.InvariantCulture));
                }
            }

            return;
        }

        if (rule.TargetArea is MemoryArea.Coils or MemoryArea.DiscreteInputs)
        {
            return;
        }

        var value = _store.ReadRegisters(rule.TargetArea, rule.TargetAddress, 1, markAccess: false)[0];
        var rawStep = (ushort)Math.Clamp(Math.Round(GetReactionIncrementStep(rule.Value)), ushort.MinValue, ushort.MaxValue);
        WriteReactionValue(rule.TargetArea, rule.TargetAddress, unchecked((ushort)(value + rawStep)));
    }

    private void WriteReactionValue(MemoryArea area, int address, ushort value)
    {
        if (area is MemoryArea.Coils or MemoryArea.DiscreteInputs)
        {
            _store.WriteBit(area, address, value != 0, markAccess: false);
            return;
        }

        _store.WriteRegister(area, address, value, markAccess: false);
    }

    private static bool MatchesReactionValue(WriteReactionRule rule, string actual)
    {
        if (rule.MatchOperator is WriteReactionMatchOperator.Equals or WriteReactionMatchOperator.NotEquals &&
            string.IsNullOrWhiteSpace(rule.MatchValue))
        {
            return true;
        }

        var expected = rule.MatchValue;
        var equals = string.Equals(actual, expected, StringComparison.OrdinalIgnoreCase);
        if (rule.MatchOperator == WriteReactionMatchOperator.Equals)
        {
            return equals;
        }

        if (rule.MatchOperator == WriteReactionMatchOperator.NotEquals)
        {
            return !equals;
        }

        if (!TryParseFlexibleDouble(actual, out var actualNumber) || !TryParseFlexibleDouble(expected, out var expectedNumber))
        {
            return false;
        }

        return rule.MatchOperator switch
        {
            WriteReactionMatchOperator.GreaterThan => actualNumber > expectedNumber,
            WriteReactionMatchOperator.GreaterOrEqual => actualNumber >= expectedNumber,
            WriteReactionMatchOperator.LessThan => actualNumber < expectedNumber,
            WriteReactionMatchOperator.LessOrEqual => actualNumber <= expectedNumber,
            _ => false
        };
    }

    private WatchItem? FindWatch(string name)
    {
        return _profile.WatchItems.FirstOrDefault(x => string.Equals(x.Name, name, StringComparison.OrdinalIgnoreCase));
    }

    private string ReadWatchValue(WatchItem watch)
    {
        return _store.ReadFormattedWatchValue(watch.Area, watch.Address, watch.DataType, watch.Count, watch.StringFormat, _profile.ByteOrder, _profile.WordOrder, markAccess: false);
    }

    private void WriteWatchValue(WatchItem watch, string value)
    {
        _store.WriteFormattedWatchValue(watch.Area, watch.Address, watch.DataType, watch.Count, watch.StringFormat, value, _profile.ByteOrder, _profile.WordOrder, markAccess: false);
    }

    private ushort TryReadRawWatchValue(WatchItem watch)
    {
        if (watch.Area is MemoryArea.Coils or MemoryArea.DiscreteInputs)
        {
            return _store.ReadBits(watch.Area, watch.Address, 1, markAccess: false)[0] ? (ushort)1 : (ushort)0;
        }

        return _store.ReadRegisters(watch.Area, watch.Address, 1, markAccess: false)[0];
    }

    private static int GetWatchRangeLength(WatchItem watch)
    {
        return watch.DataType == WatchDataTypes.String
            ? Math.Clamp(watch.Count, 1, 125)
            : WatchDataTypes.RegisterCount(watch.DataType);
    }

    private static bool RangesOverlap(int leftStart, int leftCount, int rightStart, int rightCount)
    {
        return leftStart < rightStart + rightCount && rightStart < leftStart + leftCount;
    }

    private static bool IsNumericWatch(WatchItem watch)
    {
        return watch.Area is not MemoryArea.Coils and not MemoryArea.DiscreteInputs &&
               watch.DataType is not WatchDataTypes.Bool and not WatchDataTypes.String;
    }

    private static string GetNeutralWatchValue(WatchItem watch)
    {
        return watch.DataType == WatchDataTypes.Bool ? "false" : watch.DataType == WatchDataTypes.String ? "" : "0";
    }

    private static bool TryParseBoolLike(string value, out bool result)
    {
        if (bool.TryParse(value, out result))
        {
            return true;
        }

        if (ushort.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var numeric))
        {
            result = numeric != 0;
            return true;
        }

        return false;
    }

    private static bool TryParseFlexibleDouble(string value, out double result)
    {
        return double.TryParse(value, NumberStyles.Float, CultureInfo.CurrentCulture, out result) ||
               double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out result);
    }

    private static bool TryParseFlexibleDecimal(string value, out decimal result)
    {
        return decimal.TryParse(value, NumberStyles.Float, CultureInfo.CurrentCulture, out result) ||
               decimal.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out result);
    }

    private static double GetReactionIncrementStep(string value)
    {
        return TryParseFlexibleDouble(value, out var step) && step > 0 ? step : 1d;
    }

    private static bool NearlyEqual(double left, double right)
    {
        return Math.Abs(left - right) < 0.000001d;
    }

    private static ushort ParseReactionValue(string value)
    {
        if (bool.TryParse(value, out var bit))
        {
            return bit ? (ushort)1 : (ushort)0;
        }

        return ushort.Parse(value, NumberStyles.Integer, CultureInfo.InvariantCulture);
    }
}

