using ModbusLab.Models;
using ModbusLab.Runtime;
using System.Buffers.Binary;

namespace ModbusLab;

public sealed partial class ModbusTcpServer
{    private byte[] HandleRequest(ModbusRequestInfo request, out string summary)
    {
        summary = request.Summary;
        return request.FunctionCode switch
        {
            1 => ReadBits(request, MemoryArea.Coils, out summary),
            2 => ReadBits(request, MemoryArea.DiscreteInputs, out summary),
            3 => ReadRegisters(request, MemoryArea.HoldingRegisters, out summary),
            4 => ReadRegisters(request, MemoryArea.InputRegisters, out summary),
            5 => WriteSingleCoil(request, out summary),
            6 => WriteSingleRegister(request, out summary),
            15 => WriteMultipleCoils(request, out summary),
            16 => WriteMultipleRegisters(request, out summary),
            22 => MaskWriteRegister(request, out summary),
            23 => ReadWriteMultipleRegisters(request, out summary),
            _ => throw new ModbusException(0x01, "Illegal function.")
        };
    }

    private byte[] ReadBits(ModbusRequestInfo request, MemoryArea area, out string summary)
    {
        RequireLength(request.Pdu, 5);
        var start = ReadUInt16(request.Pdu, 1);
        var quantity = ReadUInt16(request.Pdu, 3);
        if (quantity is < 1 or > 2000)
        {
            throw new ModbusException(0x03, "Illegal quantity.");
        }

        var values = _store.ReadBits(area, start, quantity);
        var byteCount = (quantity + 7) / 8;
        var response = new byte[2 + byteCount];
        response[0] = request.FunctionCode;
        response[1] = (byte)byteCount;
        for (var i = 0; i < values.Length; i++)
        {
            if (values[i])
            {
                response[2 + i / 8] |= (byte)(1 << (i % 8));
            }
        }

        summary = $"{DescribeFunction(request.FunctionCode)} {AreaName(area)} {DisplayRange(area, start, quantity)}";
        return response;
    }

    private byte[] ReadRegisters(ModbusRequestInfo request, MemoryArea area, out string summary)
    {
        RequireLength(request.Pdu, 5);
        var start = ReadUInt16(request.Pdu, 1);
        var quantity = ReadUInt16(request.Pdu, 3);
        if (quantity is < 1 or > 125)
        {
            throw new ModbusException(0x03, "Illegal quantity.");
        }

        var values = _store.ReadRegisters(area, start, quantity);
        var response = new byte[2 + quantity * 2];
        response[0] = request.FunctionCode;
        response[1] = (byte)(quantity * 2);
        for (var i = 0; i < values.Length; i++)
        {
            BinaryPrimitives.WriteUInt16BigEndian(response.AsSpan(2 + i * 2, 2), ToWireRegister(values[i]));
        }

        summary = $"{DescribeFunction(request.FunctionCode)} {AreaName(area)} {DisplayRange(area, start, quantity)}";
        return response;
    }

    private byte[] WriteSingleCoil(ModbusRequestInfo request, out string summary)
    {
        RequireLength(request.Pdu, 5);
        var address = ReadUInt16(request.Pdu, 1);
        var raw = ReadUInt16(request.Pdu, 3);
        if (raw != 0xFF00 && raw != 0x0000)
        {
            throw new ModbusException(0x03, "Illegal coil value.");
        }

        HandleWrite(() => _store.WriteBit(MemoryArea.Coils, address, raw == 0xFF00));
        ApplyWriteReactions(MemoryArea.Coils, address, [raw == 0xFF00 ? (ushort)1 : (ushort)0]);
        summary = $"{DescribeFunction(request.FunctionCode)} coil {DisplayAddress(MemoryArea.Coils, address)} = {(raw == 0xFF00 ? 1 : 0)}";
        return [.. request.Pdu];
    }

    private byte[] WriteSingleRegister(ModbusRequestInfo request, out string summary)
    {
        RequireLength(request.Pdu, 5);
        var address = ReadUInt16(request.Pdu, 1);
        var value = FromWireRegister(ReadUInt16(request.Pdu, 3));
        HandleWrite(() => _store.WriteRegister(MemoryArea.HoldingRegisters, address, value));
        ApplyWriteReactions(MemoryArea.HoldingRegisters, address, [value]);
        summary = $"{DescribeFunction(request.FunctionCode)} holding {DisplayAddress(MemoryArea.HoldingRegisters, address)} = {value}";
        return [.. request.Pdu];
    }

    private byte[] WriteMultipleCoils(ModbusRequestInfo request, out string summary)
    {
        RequireMinimumLength(request.Pdu, 6);
        var start = ReadUInt16(request.Pdu, 1);
        var quantity = ReadUInt16(request.Pdu, 3);
        var byteCount = request.Pdu[5];
        if (quantity is < 1 or > 1968 || byteCount != (quantity + 7) / 8 || request.Pdu.Length < 6 + byteCount)
        {
            throw new ModbusException(0x03, "Illegal coil payload.");
        }

        var values = new bool[quantity];
        for (var i = 0; i < quantity; i++)
        {
            values[i] = (request.Pdu[6 + i / 8] & (1 << (i % 8))) != 0;
        }

        HandleWrite(() => _store.WriteBits(MemoryArea.Coils, start, values));
        ApplyWriteReactions(MemoryArea.Coils, start, [.. values.Select(x => x ? (ushort)1 : (ushort)0)]);
        summary = $"{DescribeFunction(request.FunctionCode)} coils {DisplayRange(MemoryArea.Coils, start, quantity)}";
        return WriteRangeAck(request.FunctionCode, start, quantity);
    }

    private byte[] WriteMultipleRegisters(ModbusRequestInfo request, out string summary)
    {
        RequireMinimumLength(request.Pdu, 6);
        var start = ReadUInt16(request.Pdu, 1);
        var quantity = ReadUInt16(request.Pdu, 3);
        var byteCount = request.Pdu[5];
        if (quantity is < 1 or > 123 || byteCount != quantity * 2 || request.Pdu.Length < 6 + byteCount)
        {
            throw new ModbusException(0x03, "Illegal register payload.");
        }

        var values = new ushort[quantity];
        for (var i = 0; i < quantity; i++)
        {
            values[i] = FromWireRegister(ReadUInt16(request.Pdu, 6 + i * 2));
        }

        HandleWrite(() => _store.WriteRegisters(MemoryArea.HoldingRegisters, start, values));
        ApplyWriteReactions(MemoryArea.HoldingRegisters, start, values);
        summary = $"{DescribeFunction(request.FunctionCode)} holding {DisplayRange(MemoryArea.HoldingRegisters, start, quantity)}";
        return WriteRangeAck(request.FunctionCode, start, quantity);
    }

    private byte[] MaskWriteRegister(ModbusRequestInfo request, out string summary)
    {
        RequireLength(request.Pdu, 7);
        var address = ReadUInt16(request.Pdu, 1);
        var andMask = FromWireRegister(ReadUInt16(request.Pdu, 3));
        var orMask = FromWireRegister(ReadUInt16(request.Pdu, 5));
        HandleWrite(() => _store.MaskWriteRegister(address, andMask, orMask));
        var maskedValue = Convert.ToUInt16(_store.GetValue(MemoryArea.HoldingRegisters, address));
        ApplyWriteReactions(MemoryArea.HoldingRegisters, address, [maskedValue]);
        summary = $"{DescribeFunction(request.FunctionCode)} holding {DisplayAddress(MemoryArea.HoldingRegisters, address)} AND=0x{andMask:X4} OR=0x{orMask:X4}";
        return [.. request.Pdu];
    }

    private byte[] ReadWriteMultipleRegisters(ModbusRequestInfo request, out string summary)
    {
        RequireMinimumLength(request.Pdu, 10);
        var readStart = ReadUInt16(request.Pdu, 1);
        var readQuantity = ReadUInt16(request.Pdu, 3);
        var writeStart = ReadUInt16(request.Pdu, 5);
        var writeQuantity = ReadUInt16(request.Pdu, 7);
        var byteCount = request.Pdu[9];
        if (readQuantity is < 1 or > 125 || writeQuantity is < 1 or > 121 || byteCount != writeQuantity * 2 || request.Pdu.Length < 10 + byteCount)
        {
            throw new ModbusException(0x03, "Illegal read/write payload.");
        }

        var writeValues = new ushort[writeQuantity];
        for (var i = 0; i < writeQuantity; i++)
        {
            writeValues[i] = FromWireRegister(ReadUInt16(request.Pdu, 10 + i * 2));
        }

        HandleWrite(() => _store.WriteRegisters(MemoryArea.HoldingRegisters, writeStart, writeValues));
        ApplyWriteReactions(MemoryArea.HoldingRegisters, writeStart, writeValues);
        var readValues = _store.ReadRegisters(MemoryArea.HoldingRegisters, readStart, readQuantity);
        var response = new byte[2 + readQuantity * 2];
        response[0] = request.FunctionCode;
        response[1] = (byte)(readQuantity * 2);
        for (var i = 0; i < readValues.Length; i++)
        {
            BinaryPrimitives.WriteUInt16BigEndian(response.AsSpan(2 + i * 2, 2), ToWireRegister(readValues[i]));
        }

        summary = $"{DescribeFunction(request.FunctionCode)} read {DisplayRange(MemoryArea.HoldingRegisters, readStart, readQuantity)}, write {DisplayRange(MemoryArea.HoldingRegisters, writeStart, writeQuantity)}";
        return response;
    }

    private void HandleWrite(Action write)
    {
        switch (_profile.WriteMode)
        {
            case ModbusWriteMode.Normal:
                write();
                break;
            case ModbusWriteMode.ReadOnlyException:
                throw new ModbusException(0x04, "Writes disabled by server mode.");
            case ModbusWriteMode.IgnoreWrites:
            case ModbusWriteMode.LogOnly:
                break;
        }
    }

    private ushort FromWireRegister(ushort value)
    {
        return _profile.ByteOrder == ByteOrderMode.LittleEndian
            ? BinaryPrimitives.ReverseEndianness(value)
            : value;
    }

    private ushort ToWireRegister(ushort value)
    {
        return _profile.ByteOrder == ByteOrderMode.LittleEndian
            ? BinaryPrimitives.ReverseEndianness(value)
            : value;
    }

    private FaultRule? MatchFault(ModbusRequestInfo request)
    {
        foreach (var rule in _profile.FaultRules)
        {
            if (!rule.Enabled)
            {
                continue;
            }

            if (rule.FunctionCode != 0 && rule.FunctionCode != request.FunctionCode)
            {
                continue;
            }

            var start = request.StartAddress;
            if (start < rule.StartAddress || start > rule.EndAddress)
            {
                continue;
            }

            rule.HitCount++;
            rule.LastHit = DateTimeOffset.Now;
            return rule;
        }

        return null;
    }
}

