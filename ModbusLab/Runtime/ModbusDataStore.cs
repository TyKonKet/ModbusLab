using ModbusLab.Models;
using System.Buffers.Binary;
using System.Globalization;
using System.Text;

namespace ModbusLab.Runtime;

public enum AccessKind
{
    None,
    Read,
    Write
}

public sealed class ModbusDataStore
{
    private readonly MemoryImage _memory;
    private readonly Lock _sync = new();
    private readonly long[] _coilReads;
    private readonly long[] _coilWrites;
    private readonly long[] _discreteReads;
    private readonly long[] _discreteWrites;
    private readonly long[] _holdingReads;
    private readonly long[] _holdingWrites;
    private readonly long[] _inputReads;
    private readonly long[] _inputWrites;
    private readonly long[] _coilReadTimes;
    private readonly long[] _coilWriteTimes;
    private readonly long[] _discreteReadTimes;
    private readonly long[] _discreteWriteTimes;
    private readonly long[] _holdingReadTimes;
    private readonly long[] _holdingWriteTimes;
    private readonly long[] _inputReadTimes;
    private readonly long[] _inputWriteTimes;

    public ModbusDataStore(MemoryImage memory)
    {
        _memory = memory;
        _memory.EnsureDefaultSizes();
        _coilReads = new long[_memory.Coils.Length];
        _coilWrites = new long[_memory.Coils.Length];
        _discreteReads = new long[_memory.DiscreteInputs.Length];
        _discreteWrites = new long[_memory.DiscreteInputs.Length];
        _holdingReads = new long[_memory.HoldingRegisters.Length];
        _holdingWrites = new long[_memory.HoldingRegisters.Length];
        _inputReads = new long[_memory.InputRegisters.Length];
        _inputWrites = new long[_memory.InputRegisters.Length];
        _coilReadTimes = new long[_memory.Coils.Length];
        _coilWriteTimes = new long[_memory.Coils.Length];
        _discreteReadTimes = new long[_memory.DiscreteInputs.Length];
        _discreteWriteTimes = new long[_memory.DiscreteInputs.Length];
        _holdingReadTimes = new long[_memory.HoldingRegisters.Length];
        _holdingWriteTimes = new long[_memory.HoldingRegisters.Length];
        _inputReadTimes = new long[_memory.InputRegisters.Length];
        _inputWriteTimes = new long[_memory.InputRegisters.Length];
    }

    public int GetSize(MemoryArea area)
    {
        return area switch
        {
            MemoryArea.Coils => _memory.Coils.Length,
            MemoryArea.DiscreteInputs => _memory.DiscreteInputs.Length,
            MemoryArea.HoldingRegisters => _memory.HoldingRegisters.Length,
            MemoryArea.InputRegisters => _memory.InputRegisters.Length,
            _ => 0
        };
    }

    public MemoryImage CreateMemorySnapshot()
    {
        lock (_sync)
        {
            return _memory.Clone();
        }
    }

    public void ClearAllMemory(bool markAccess = false)
    {
        lock (_sync)
        {
            Array.Clear(_memory.Coils);
            Array.Clear(_memory.DiscreteInputs);
            Array.Clear(_memory.HoldingRegisters);
            Array.Clear(_memory.InputRegisters);

            if (markAccess)
            {
                Mark(MemoryArea.Coils, 0, _memory.Coils.Length, true);
                Mark(MemoryArea.DiscreteInputs, 0, _memory.DiscreteInputs.Length, true);
                Mark(MemoryArea.HoldingRegisters, 0, _memory.HoldingRegisters.Length, true);
                Mark(MemoryArea.InputRegisters, 0, _memory.InputRegisters.Length, true);
            }
        }
    }

    public void ApplyMemoryImage(MemoryImage source, bool markAccess = false)
    {
        ArgumentNullException.ThrowIfNull(source);
        source.EnsureDefaultSizes();

        lock (_sync)
        {
            CopyArea(source.Coils, _memory.Coils);
            CopyArea(source.DiscreteInputs, _memory.DiscreteInputs);
            CopyArea(source.HoldingRegisters, _memory.HoldingRegisters);
            CopyArea(source.InputRegisters, _memory.InputRegisters);

            if (markAccess)
            {
                Mark(MemoryArea.Coils, 0, _memory.Coils.Length, true);
                Mark(MemoryArea.DiscreteInputs, 0, _memory.DiscreteInputs.Length, true);
                Mark(MemoryArea.HoldingRegisters, 0, _memory.HoldingRegisters.Length, true);
                Mark(MemoryArea.InputRegisters, 0, _memory.InputRegisters.Length, true);
            }
        }
    }

    public bool[] ReadBits(MemoryArea area, int start, int count, bool markAccess = true)
    {
        var source = area switch
        {
            MemoryArea.Coils => _memory.Coils,
            MemoryArea.DiscreteInputs => _memory.DiscreteInputs,
            _ => throw new ModbusException(0x02, "Bit area expected.")
        };

        ValidateRange(source.Length, start, count);
        lock (_sync)
        {
            var result = new bool[count];
            Array.Copy(source, start, result, 0, count);
            if (markAccess)
            {
                Mark(area, start, count, false);
            }

            return result;
        }
    }

    public ushort[] ReadRegisters(MemoryArea area, int start, int count, bool markAccess = true)
    {
        var source = area switch
        {
            MemoryArea.HoldingRegisters => _memory.HoldingRegisters,
            MemoryArea.InputRegisters => _memory.InputRegisters,
            _ => throw new ModbusException(0x02, "Register area expected.")
        };

        ValidateRange(source.Length, start, count);
        lock (_sync)
        {
            var result = new ushort[count];
            Array.Copy(source, start, result, 0, count);
            if (markAccess)
            {
                Mark(area, start, count, false);
            }

            return result;
        }
    }

    public void WriteBit(MemoryArea area, int address, bool value, bool markAccess = true)
    {
        var target = area switch
        {
            MemoryArea.Coils => _memory.Coils,
            MemoryArea.DiscreteInputs => _memory.DiscreteInputs,
            _ => throw new ModbusException(0x02, "Bit area expected.")
        };

        ValidateRange(target.Length, address, 1);
        lock (_sync)
        {
            target[address] = value;
            if (markAccess)
            {
                Mark(area, address, 1, true);
            }
        }
    }

    public void WriteBits(MemoryArea area, int start, IReadOnlyList<bool> values, bool markAccess = true)
    {
        var target = area switch
        {
            MemoryArea.Coils => _memory.Coils,
            MemoryArea.DiscreteInputs => _memory.DiscreteInputs,
            _ => throw new ModbusException(0x02, "Bit area expected.")
        };

        ValidateRange(target.Length, start, values.Count);
        lock (_sync)
        {
            for (var i = 0; i < values.Count; i++)
            {
                target[start + i] = values[i];
            }

            if (markAccess)
            {
                Mark(area, start, values.Count, true);
            }
        }
    }

    public void WriteRegister(MemoryArea area, int address, ushort value, bool markAccess = true)
    {
        var target = area switch
        {
            MemoryArea.HoldingRegisters => _memory.HoldingRegisters,
            MemoryArea.InputRegisters => _memory.InputRegisters,
            _ => throw new ModbusException(0x02, "Register area expected.")
        };

        ValidateRange(target.Length, address, 1);
        lock (_sync)
        {
            target[address] = value;
            if (markAccess)
            {
                Mark(area, address, 1, true);
            }
        }
    }

    public void WriteRegisters(MemoryArea area, int start, IReadOnlyList<ushort> values, bool markAccess = true)
    {
        var target = area switch
        {
            MemoryArea.HoldingRegisters => _memory.HoldingRegisters,
            MemoryArea.InputRegisters => _memory.InputRegisters,
            _ => throw new ModbusException(0x02, "Register area expected.")
        };

        ValidateRange(target.Length, start, values.Count);
        lock (_sync)
        {
            for (var i = 0; i < values.Count; i++)
            {
                target[start + i] = values[i];
            }

            if (markAccess)
            {
                Mark(area, start, values.Count, true);
            }
        }
    }

    public void MaskWriteRegister(int address, ushort andMask, ushort orMask, bool markAccess = true)
    {
        ValidateRange(_memory.HoldingRegisters.Length, address, 1);
        lock (_sync)
        {
            var current = _memory.HoldingRegisters[address];
            _memory.HoldingRegisters[address] = (ushort)((current & andMask) | (orMask & ~andMask));
            if (markAccess)
            {
                Mark(MemoryArea.HoldingRegisters, address, 1, true);
            }
        }
    }

    public object GetValue(MemoryArea area, int address)
    {
        ValidateRange(GetSize(area), address, 1);
        lock (_sync)
        {
            return area switch
            {
                MemoryArea.Coils => _memory.Coils[address],
                MemoryArea.DiscreteInputs => _memory.DiscreteInputs[address],
                MemoryArea.HoldingRegisters => _memory.HoldingRegisters[address],
                MemoryArea.InputRegisters => _memory.InputRegisters[address],
                _ => 0
            };
        }
    }

    public void ClearArea(MemoryArea area, bool markAccess = true)
    {
        lock (_sync)
        {
            switch (area)
            {
                case MemoryArea.Coils:
                    Array.Clear(_memory.Coils);
                    if (markAccess)
                    {
                        Mark(area, 0, _memory.Coils.Length, true);
                    }

                    break;
                case MemoryArea.DiscreteInputs:
                    Array.Clear(_memory.DiscreteInputs);
                    if (markAccess)
                    {
                        Mark(area, 0, _memory.DiscreteInputs.Length, true);
                    }

                    break;
                case MemoryArea.HoldingRegisters:
                    Array.Clear(_memory.HoldingRegisters);
                    if (markAccess)
                    {
                        Mark(area, 0, _memory.HoldingRegisters.Length, true);
                    }

                    break;
                case MemoryArea.InputRegisters:
                    Array.Clear(_memory.InputRegisters);
                    if (markAccess)
                    {
                        Mark(area, 0, _memory.InputRegisters.Length, true);
                    }

                    break;
            }
        }
    }

    public void SetValue(MemoryArea area, int address, object value, bool markAccess = true)
    {
        if (area is MemoryArea.Coils or MemoryArea.DiscreteInputs)
        {
            var bit = value switch
            {
                bool b => b,
                string s => s.Equals("true", StringComparison.OrdinalIgnoreCase) || s == "1",
                int i => i != 0,
                _ => Convert.ToBoolean(value)
            };
            WriteBit(area, address, bit, markAccess);
            return;
        }

        var register = value switch
        {
            ushort u => u,
            string s when s.StartsWith("0x", StringComparison.OrdinalIgnoreCase) => Convert.ToUInt16(s[2..], 16),
            _ => Convert.ToUInt16(value)
        };
        WriteRegister(area, address, register, markAccess);
    }

    public AccessKind GetRecentAccess(MemoryArea area, int address, TimeSpan age)
    {
        var (reads, writes) = area switch
        {
            MemoryArea.Coils => (_coilReads, _coilWrites),
            MemoryArea.DiscreteInputs => (_discreteReads, _discreteWrites),
            MemoryArea.HoldingRegisters => (_holdingReads, _holdingWrites),
            MemoryArea.InputRegisters => (_inputReads, _inputWrites),
            _ => ([], [])
        };

        if (address < 0 || address >= reads.Length)
        {
            return AccessKind.None;
        }

        var now = Environment.TickCount64;
        var maxAge = (long)age.TotalMilliseconds;
        var readAge = now - Interlocked.Read(ref reads[address]);
        var writeAge = now - Interlocked.Read(ref writes[address]);
        if (writeAge >= 0 && writeAge <= maxAge)
        {
            return AccessKind.Write;
        }

        if (readAge >= 0 && readAge <= maxAge)
        {
            return AccessKind.Read;
        }

        return AccessKind.None;
    }

    public DateTimeOffset? GetLastAccessTime(MemoryArea area, int address)
    {
        var (readTimes, writeTimes) = area switch
        {
            MemoryArea.Coils => (_coilReadTimes, _coilWriteTimes),
            MemoryArea.DiscreteInputs => (_discreteReadTimes, _discreteWriteTimes),
            MemoryArea.HoldingRegisters => (_holdingReadTimes, _holdingWriteTimes),
            MemoryArea.InputRegisters => (_inputReadTimes, _inputWriteTimes),
            _ => ([], [])
        };

        if (address < 0 || address >= readTimes.Length)
        {
            return null;
        }

        var readTicks = Interlocked.Read(ref readTimes[address]);
        var writeTicks = Interlocked.Read(ref writeTimes[address]);
        var ticks = Math.Max(readTicks, writeTicks);
        return ticks <= 0 ? null : new DateTimeOffset(ticks, TimeSpan.Zero).ToLocalTime();
    }

    public double ReadTypedValue(MemoryArea area, int start, string dataType, ByteOrderMode byteOrder, WordOrderMode wordOrder, bool markAccess = true)
    {
        dataType = WatchDataTypes.Normalize(dataType);
        if (area is MemoryArea.Coils or MemoryArea.DiscreteInputs)
        {
            return Convert.ToDouble(ReadBits(area, start, 1, markAccess)[0]);
        }

        var needed = WatchDataTypes.RegisterCount(dataType);
        var regs = ReadRegisters(area, start, needed, markAccess);
        Span<byte> bytes = stackalloc byte[needed * 2];
        for (var i = 0; i < regs.Length; i++)
        {
            var targetIndex = wordOrder == WordOrderMode.HighWordFirst ? i : regs.Length - 1 - i;
            if (byteOrder == ByteOrderMode.BigEndian)
            {
                BinaryPrimitives.WriteUInt16BigEndian(bytes.Slice(targetIndex * 2, 2), regs[i]);
            }
            else
            {
                BinaryPrimitives.WriteUInt16LittleEndian(bytes.Slice(targetIndex * 2, 2), regs[i]);
            }
        }

        return dataType switch
        {
            WatchDataTypes.Int16 => byteOrder == ByteOrderMode.BigEndian ? BinaryPrimitives.ReadInt16BigEndian(bytes) : BinaryPrimitives.ReadInt16LittleEndian(bytes),
            WatchDataTypes.UInt16 => byteOrder == ByteOrderMode.BigEndian ? BinaryPrimitives.ReadUInt16BigEndian(bytes) : BinaryPrimitives.ReadUInt16LittleEndian(bytes),
            WatchDataTypes.Int32 => byteOrder == ByteOrderMode.BigEndian ? BinaryPrimitives.ReadInt32BigEndian(bytes) : BinaryPrimitives.ReadInt32LittleEndian(bytes),
            WatchDataTypes.UInt32 => byteOrder == ByteOrderMode.BigEndian ? BinaryPrimitives.ReadUInt32BigEndian(bytes) : BinaryPrimitives.ReadUInt32LittleEndian(bytes),
            WatchDataTypes.Int64 => byteOrder == ByteOrderMode.BigEndian ? BinaryPrimitives.ReadInt64BigEndian(bytes) : BinaryPrimitives.ReadInt64LittleEndian(bytes),
            WatchDataTypes.UInt64 => byteOrder == ByteOrderMode.BigEndian ? BinaryPrimitives.ReadUInt64BigEndian(bytes) : BinaryPrimitives.ReadUInt64LittleEndian(bytes),
            WatchDataTypes.Float32 => BitConverter.Int32BitsToSingle(byteOrder == ByteOrderMode.BigEndian ? BinaryPrimitives.ReadInt32BigEndian(bytes) : BinaryPrimitives.ReadInt32LittleEndian(bytes)),
            WatchDataTypes.Double => BitConverter.Int64BitsToDouble(byteOrder == ByteOrderMode.BigEndian ? BinaryPrimitives.ReadInt64BigEndian(bytes) : BinaryPrimitives.ReadInt64LittleEndian(bytes)),
            _ => 0
        };
    }

    public string ReadFormattedWatchValue(MemoryArea area, int start, string dataType, int count, string stringFormat, ByteOrderMode byteOrder, WordOrderMode wordOrder, bool markAccess = true)
    {
        dataType = WatchDataTypes.NormalizeForArea(area, dataType);
        if (area is MemoryArea.Coils or MemoryArea.DiscreteInputs)
        {
            return ReadBits(area, start, 1, markAccess)[0] ? "True" : "False";
        }

        if (dataType == WatchDataTypes.Bool)
        {
            return ReadRegisters(area, start, 1, markAccess)[0] == 0 ? "False" : "True";
        }

        if (dataType == WatchDataTypes.String)
        {
            var regs = ReadRegisters(area, start, Math.Clamp(count, 1, 125), markAccess);
            return DecodeStringRegisters(regs, WatchStringFormats.Normalize(stringFormat), byteOrder);
        }

        var needed = WatchDataTypes.RegisterCount(dataType);
        var bytes = BuildRegisterBytes(ReadRegisters(area, start, needed, markAccess), byteOrder, wordOrder);
        return dataType switch
        {
            WatchDataTypes.Int16 => ReadInt16(bytes, byteOrder).ToString(CultureInfo.CurrentCulture),
            WatchDataTypes.UInt16 => ReadUInt16(bytes, byteOrder).ToString(CultureInfo.CurrentCulture),
            WatchDataTypes.Int32 => ReadInt32(bytes, byteOrder).ToString(CultureInfo.CurrentCulture),
            WatchDataTypes.UInt32 => ReadUInt32(bytes, byteOrder).ToString(CultureInfo.CurrentCulture),
            WatchDataTypes.Int64 => ReadInt64(bytes, byteOrder).ToString(CultureInfo.CurrentCulture),
            WatchDataTypes.UInt64 => ReadUInt64(bytes, byteOrder).ToString(CultureInfo.CurrentCulture),
            WatchDataTypes.Float32 => BitConverter.Int32BitsToSingle(ReadInt32(bytes, byteOrder)).ToString("G7", CultureInfo.CurrentCulture),
            WatchDataTypes.Double => BitConverter.Int64BitsToDouble(ReadInt64(bytes, byteOrder)).ToString("G15", CultureInfo.CurrentCulture),
            _ => ""
        };
    }

    public void WriteFormattedWatchValue(
        MemoryArea area,
        int start,
        string dataType,
        int count,
        string stringFormat,
        string value,
        ByteOrderMode byteOrder,
        WordOrderMode wordOrder,
        bool markAccess = true)
    {
        dataType = WatchDataTypes.NormalizeForArea(area, dataType);
        if (area is MemoryArea.Coils or MemoryArea.DiscreteInputs)
        {
            WriteBit(area, start, ParseBool(value), markAccess);
            return;
        }

        if (dataType == WatchDataTypes.Bool)
        {
            WriteRegister(area, start, ParseBool(value) ? (ushort)1 : (ushort)0, markAccess);
            return;
        }

        if (dataType == WatchDataTypes.String)
        {
            WriteRegisters(area, start, EncodeStringRegisters(value, Math.Clamp(count, 1, 125), WatchStringFormats.Normalize(stringFormat), byteOrder), markAccess);
            return;
        }

        var needed = WatchDataTypes.RegisterCount(dataType);
        var bytes = new byte[needed * 2];
        switch (dataType)
        {
            case WatchDataTypes.Int16:
                WriteInt16(bytes, ParseInt16(value), byteOrder);
                break;
            case WatchDataTypes.UInt16:
                WriteUInt16(bytes, ParseUInt16(value), byteOrder);
                break;
            case WatchDataTypes.Int32:
                WriteInt32(bytes, ParseInt32(value), byteOrder);
                break;
            case WatchDataTypes.UInt32:
                WriteUInt32(bytes, ParseUInt32(value), byteOrder);
                break;
            case WatchDataTypes.Int64:
                WriteInt64(bytes, ParseInt64(value), byteOrder);
                break;
            case WatchDataTypes.UInt64:
                WriteUInt64(bytes, ParseUInt64(value), byteOrder);
                break;
            case WatchDataTypes.Float32:
                WriteInt32(bytes, BitConverter.SingleToInt32Bits(ParseSingle(value)), byteOrder);
                break;
            case WatchDataTypes.Double:
                WriteInt64(bytes, BitConverter.DoubleToInt64Bits(ParseDouble(value)), byteOrder);
                break;
            default:
                throw new InvalidOperationException($"Unsupported watch data type '{dataType}'.");
        }

        WriteRegisters(area, start, BuildRegistersFromBytes(bytes, byteOrder, wordOrder), markAccess);
    }

    private static byte[] BuildRegisterBytes(ushort[] regs, ByteOrderMode byteOrder, WordOrderMode wordOrder)
    {
        var bytes = new byte[regs.Length * 2];
        for (var i = 0; i < regs.Length; i++)
        {
            var targetIndex = wordOrder == WordOrderMode.HighWordFirst ? i : regs.Length - 1 - i;
            if (byteOrder == ByteOrderMode.BigEndian)
            {
                BinaryPrimitives.WriteUInt16BigEndian(bytes.AsSpan(targetIndex * 2, 2), regs[i]);
            }
            else
            {
                BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(targetIndex * 2, 2), regs[i]);
            }
        }

        return bytes;
    }

    private static ushort[] BuildRegistersFromBytes(ReadOnlySpan<byte> bytes, ByteOrderMode byteOrder, WordOrderMode wordOrder)
    {
        if (bytes.Length % 2 != 0)
        {
            throw new ArgumentException("Register data must contain an even number of bytes.", nameof(bytes));
        }

        var regs = new ushort[bytes.Length / 2];
        for (var i = 0; i < regs.Length; i++)
        {
            var sourceIndex = wordOrder == WordOrderMode.HighWordFirst ? i : regs.Length - 1 - i;
            regs[i] = byteOrder == ByteOrderMode.BigEndian
                ? BinaryPrimitives.ReadUInt16BigEndian(bytes.Slice(sourceIndex * 2, 2))
                : BinaryPrimitives.ReadUInt16LittleEndian(bytes.Slice(sourceIndex * 2, 2));
        }

        return regs;
    }

    private static string DecodeStringRegisters(IReadOnlyList<ushort> regs, string stringFormat, ByteOrderMode byteOrder)
    {
        if (stringFormat == WatchStringFormats.AsciiHighBytePerRegister)
        {
            return Encoding.ASCII.GetString([.. regs.Select(x => (byte)(x >> 8))]).TrimEnd('\0');
        }

        if (stringFormat == WatchStringFormats.AsciiLowBytePerRegister)
        {
            return Encoding.ASCII.GetString([.. regs.Select(x => (byte)(x & 0xFF))]).TrimEnd('\0');
        }

        var bytes = BuildStringBytes(regs, byteOrder);
        return stringFormat switch
        {
            WatchStringFormats.Utf8TwoBytesPerRegister => Encoding.UTF8.GetString(bytes).TrimEnd('\0'),
            WatchStringFormats.Latin1TwoCharsPerRegister => Encoding.Latin1.GetString(bytes).TrimEnd('\0'),
            WatchStringFormats.Utf16OneCharPerRegister => (byteOrder == ByteOrderMode.BigEndian ? Encoding.BigEndianUnicode : Encoding.Unicode).GetString(bytes).TrimEnd('\0'),
            _ => Encoding.ASCII.GetString(bytes).TrimEnd('\0')
        };
    }

    private static byte[] BuildStringBytes(IReadOnlyList<ushort> regs, ByteOrderMode byteOrder)
    {
        var bytes = new byte[regs.Count * 2];
        for (var i = 0; i < regs.Count; i++)
        {
            if (byteOrder == ByteOrderMode.BigEndian)
            {
                BinaryPrimitives.WriteUInt16BigEndian(bytes.AsSpan(i * 2, 2), regs[i]);
            }
            else
            {
                BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(i * 2, 2), regs[i]);
            }
        }

        return bytes;
    }

    private static ushort[] EncodeStringRegisters(string value, int registerCount, string stringFormat, ByteOrderMode byteOrder)
    {
        if (stringFormat == WatchStringFormats.AsciiHighBytePerRegister)
        {
            var bytes = EncodeWithCapacity(value, StrictAscii, registerCount);
            return [.. bytes.Select(x => (ushort)(x << 8))];
        }

        if (stringFormat == WatchStringFormats.AsciiLowBytePerRegister)
        {
            var bytes = EncodeWithCapacity(value, StrictAscii, registerCount);
            return [.. bytes.Select(x => (ushort)x)];
        }

        var encoding = stringFormat switch
        {
            WatchStringFormats.Utf8TwoBytesPerRegister => Encoding.UTF8,
            WatchStringFormats.Latin1TwoCharsPerRegister => StrictLatin1,
            WatchStringFormats.Utf16OneCharPerRegister => byteOrder == ByteOrderMode.BigEndian ? Encoding.BigEndianUnicode : Encoding.Unicode,
            _ => StrictAscii
        };
        var packed = EncodeWithCapacity(value, encoding, registerCount * 2);
        var regs = new ushort[registerCount];
        for (var i = 0; i < registerCount; i++)
        {
            regs[i] = byteOrder == ByteOrderMode.BigEndian
                ? BinaryPrimitives.ReadUInt16BigEndian(packed.AsSpan(i * 2, 2))
                : BinaryPrimitives.ReadUInt16LittleEndian(packed.AsSpan(i * 2, 2));
        }

        return regs;
    }

    private static byte[] EncodeWithCapacity(string value, Encoding encoding, int capacity)
    {
        byte[] encoded;
        try
        {
            encoded = encoding.GetBytes(value ?? "");
        }
        catch (EncoderFallbackException ex)
        {
            throw new InvalidOperationException($"The text contains characters that cannot be encoded with {encoding.WebName}.", ex);
        }

        if (encoded.Length > capacity)
        {
            throw new InvalidOperationException($"The text requires {encoded.Length} bytes but the watch has capacity for {capacity} bytes.");
        }

        var result = new byte[capacity];
        Array.Copy(encoded, result, encoded.Length);
        return result;
    }

    private static short ReadInt16(ReadOnlySpan<byte> bytes, ByteOrderMode byteOrder) =>
        byteOrder == ByteOrderMode.BigEndian ? BinaryPrimitives.ReadInt16BigEndian(bytes) : BinaryPrimitives.ReadInt16LittleEndian(bytes);

    private static ushort ReadUInt16(ReadOnlySpan<byte> bytes, ByteOrderMode byteOrder) =>
        byteOrder == ByteOrderMode.BigEndian ? BinaryPrimitives.ReadUInt16BigEndian(bytes) : BinaryPrimitives.ReadUInt16LittleEndian(bytes);

    private static int ReadInt32(ReadOnlySpan<byte> bytes, ByteOrderMode byteOrder) =>
        byteOrder == ByteOrderMode.BigEndian ? BinaryPrimitives.ReadInt32BigEndian(bytes) : BinaryPrimitives.ReadInt32LittleEndian(bytes);

    private static uint ReadUInt32(ReadOnlySpan<byte> bytes, ByteOrderMode byteOrder) =>
        byteOrder == ByteOrderMode.BigEndian ? BinaryPrimitives.ReadUInt32BigEndian(bytes) : BinaryPrimitives.ReadUInt32LittleEndian(bytes);

    private static long ReadInt64(ReadOnlySpan<byte> bytes, ByteOrderMode byteOrder) =>
        byteOrder == ByteOrderMode.BigEndian ? BinaryPrimitives.ReadInt64BigEndian(bytes) : BinaryPrimitives.ReadInt64LittleEndian(bytes);

    private static ulong ReadUInt64(ReadOnlySpan<byte> bytes, ByteOrderMode byteOrder) =>
        byteOrder == ByteOrderMode.BigEndian ? BinaryPrimitives.ReadUInt64BigEndian(bytes) : BinaryPrimitives.ReadUInt64LittleEndian(bytes);

    private static void WriteInt16(Span<byte> bytes, short value, ByteOrderMode byteOrder)
    {
        if (byteOrder == ByteOrderMode.BigEndian)
        {
            BinaryPrimitives.WriteInt16BigEndian(bytes, value);
        }
        else
        {
            BinaryPrimitives.WriteInt16LittleEndian(bytes, value);
        }
    }

    private static void WriteUInt16(Span<byte> bytes, ushort value, ByteOrderMode byteOrder)
    {
        if (byteOrder == ByteOrderMode.BigEndian)
        {
            BinaryPrimitives.WriteUInt16BigEndian(bytes, value);
        }
        else
        {
            BinaryPrimitives.WriteUInt16LittleEndian(bytes, value);
        }
    }

    private static void WriteInt32(Span<byte> bytes, int value, ByteOrderMode byteOrder)
    {
        if (byteOrder == ByteOrderMode.BigEndian)
        {
            BinaryPrimitives.WriteInt32BigEndian(bytes, value);
        }
        else
        {
            BinaryPrimitives.WriteInt32LittleEndian(bytes, value);
        }
    }

    private static void WriteUInt32(Span<byte> bytes, uint value, ByteOrderMode byteOrder)
    {
        if (byteOrder == ByteOrderMode.BigEndian)
        {
            BinaryPrimitives.WriteUInt32BigEndian(bytes, value);
        }
        else
        {
            BinaryPrimitives.WriteUInt32LittleEndian(bytes, value);
        }
    }

    private static void WriteInt64(Span<byte> bytes, long value, ByteOrderMode byteOrder)
    {
        if (byteOrder == ByteOrderMode.BigEndian)
        {
            BinaryPrimitives.WriteInt64BigEndian(bytes, value);
        }
        else
        {
            BinaryPrimitives.WriteInt64LittleEndian(bytes, value);
        }
    }

    private static void WriteUInt64(Span<byte> bytes, ulong value, ByteOrderMode byteOrder)
    {
        if (byteOrder == ByteOrderMode.BigEndian)
        {
            BinaryPrimitives.WriteUInt64BigEndian(bytes, value);
        }
        else
        {
            BinaryPrimitives.WriteUInt64LittleEndian(bytes, value);
        }
    }

    private static bool ParseBool(string value)
    {
        var normalized = value.Trim();
        if (bool.TryParse(normalized, out var result))
        {
            return result;
        }

        return normalized.ToLowerInvariant() switch
        {
            "1" or "on" or "yes" => true,
            "0" or "off" or "no" => false,
            _ => throw new FormatException("Value must be a boolean: true/false, 1/0, on/off or yes/no.")
        };
    }

    private static short ParseInt16(string value)
    {
        return IsHex(value)
            ? unchecked((short)ushort.Parse(TrimHexPrefix(value), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture))
            : short.Parse(value.Trim(), NumberStyles.Integer, CultureInfo.CurrentCulture);
    }

    private static ushort ParseUInt16(string value) => ushort.Parse(TrimHexPrefix(value), IntegerStyle(value), IntegerCulture(value));

    private static int ParseInt32(string value)
    {
        return IsHex(value)
            ? unchecked((int)uint.Parse(TrimHexPrefix(value), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture))
            : int.Parse(value.Trim(), NumberStyles.Integer, CultureInfo.CurrentCulture);
    }

    private static uint ParseUInt32(string value) => uint.Parse(TrimHexPrefix(value), IntegerStyle(value), IntegerCulture(value));

    private static long ParseInt64(string value)
    {
        return IsHex(value)
            ? unchecked((long)ulong.Parse(TrimHexPrefix(value), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture))
            : long.Parse(value.Trim(), NumberStyles.Integer, CultureInfo.CurrentCulture);
    }

    private static ulong ParseUInt64(string value) => ulong.Parse(TrimHexPrefix(value), IntegerStyle(value), IntegerCulture(value));

    private static float ParseSingle(string value)
    {
        var trimmed = value.Trim();
        return float.TryParse(trimmed, NumberStyles.Float, CultureInfo.CurrentCulture, out var current)
            ? current
            : float.Parse(trimmed, NumberStyles.Float, CultureInfo.InvariantCulture);
    }

    private static double ParseDouble(string value)
    {
        var trimmed = value.Trim();
        return double.TryParse(trimmed, NumberStyles.Float, CultureInfo.CurrentCulture, out var current)
            ? current
            : double.Parse(trimmed, NumberStyles.Float, CultureInfo.InvariantCulture);
    }

    private static bool IsHex(string value) => value.Trim().StartsWith("0x", StringComparison.OrdinalIgnoreCase);

    private static string TrimHexPrefix(string value)
    {
        var trimmed = value.Trim();
        return IsHex(trimmed) ? trimmed[2..] : trimmed;
    }

    private static NumberStyles IntegerStyle(string value)
    {
        return IsHex(value) ? NumberStyles.AllowHexSpecifier : NumberStyles.Integer;
    }

    private static CultureInfo IntegerCulture(string value)
    {
        return IsHex(value) ? CultureInfo.InvariantCulture : CultureInfo.CurrentCulture;
    }

    private static readonly Encoding StrictAscii = Encoding.GetEncoding(
        "us-ascii",
        EncoderFallback.ExceptionFallback,
        DecoderFallback.ExceptionFallback);

    private static readonly Encoding StrictLatin1 = Encoding.GetEncoding(
        "iso-8859-1",
        EncoderFallback.ExceptionFallback,
        DecoderFallback.ExceptionFallback);

    private static void CopyArea<T>(T[] source, T[] target)
    {
        Array.Clear(target);
        Array.Copy(source, target, Math.Min(source.Length, target.Length));
    }

    private static void ValidateRange(int size, int start, int count)
    {
        if (start < 0 || count < 1 || start + count > size)
        {
            throw new ModbusException(0x02, "Illegal data address.");
        }
    }

    private void Mark(MemoryArea area, int start, int count, bool write)
    {
        var now = Environment.TickCount64;
        var utcTicks = DateTimeOffset.UtcNow.Ticks;
        var (target, timeTarget) = (area, write) switch
        {
            (MemoryArea.Coils, false) => (_coilReads, _coilReadTimes),
            (MemoryArea.Coils, true) => (_coilWrites, _coilWriteTimes),
            (MemoryArea.DiscreteInputs, false) => (_discreteReads, _discreteReadTimes),
            (MemoryArea.DiscreteInputs, true) => (_discreteWrites, _discreteWriteTimes),
            (MemoryArea.HoldingRegisters, false) => (_holdingReads, _holdingReadTimes),
            (MemoryArea.HoldingRegisters, true) => (_holdingWrites, _holdingWriteTimes),
            (MemoryArea.InputRegisters, false) => (_inputReads, _inputReadTimes),
            (MemoryArea.InputRegisters, true) => (_inputWrites, _inputWriteTimes),
            _ => ([], [])
        };

        var end = Math.Min(start + count, target.Length);
        for (var i = Math.Max(0, start); i < end; i++)
        {
            Interlocked.Exchange(ref target[i], now);
            Interlocked.Exchange(ref timeTarget[i], utcTicks);
        }
    }
}

public sealed class ModbusException(byte code, string message) : Exception(message)
{
    public byte Code { get; } = code;
}
