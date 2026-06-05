using ModbusLab.Models;
using System.Buffers.Binary;
using System.Diagnostics;
using System.Net.Sockets;
using System.Text;

namespace ModbusLab;

public sealed partial class ModbusTcpServer
{
    private static string AreaName(MemoryArea area)
    {
        return area switch
        {
            MemoryArea.Coils => "coils",
            MemoryArea.DiscreteInputs => "discrete inputs",
            MemoryArea.HoldingRegisters => "holding",
            MemoryArea.InputRegisters => "input",
            _ => area.ToString()
        };
    }

    public static string DescribeFunction(byte functionCode)
    {
        return functionCode switch
        {
            1 => "01 Read Coils",
            2 => "02 Read Discrete Inputs",
            3 => "03 Read Holding Registers",
            4 => "04 Read Input Registers",
            5 => "05 Write Single Coil",
            6 => "06 Write Single Register",
            15 => "15 Write Multiple Coils",
            16 => "16 Write Multiple Registers",
            22 => "22 Mask Write Register",
            23 => "23 Read/Write Multiple Registers",
            _ => $"{functionCode:00} Unknown"
        };
    }

    private static ushort ReadUInt16(byte[] buffer, int offset)
    {
        return BinaryPrimitives.ReadUInt16BigEndian(buffer.AsSpan(offset, 2));
    }

    private static void RequireLength(byte[] pdu, int length)
    {
        if (pdu.Length != length)
        {
            throw new ModbusException(0x03, "Illegal message length.");
        }
    }

    private static void RequireMinimumLength(byte[] pdu, int length)
    {
        if (pdu.Length < length)
        {
            throw new ModbusException(0x03, "Illegal message length.");
        }
    }

    private static byte[] WriteRangeAck(byte functionCode, int start, int quantity)
    {
        var response = new byte[5];
        response[0] = functionCode;
        BinaryPrimitives.WriteUInt16BigEndian(response.AsSpan(1, 2), (ushort)start);
        BinaryPrimitives.WriteUInt16BigEndian(response.AsSpan(3, 2), (ushort)quantity);
        return response;
    }

    private static byte[] BuildResponse(ushort transactionId, byte unitId, byte[] pdu)
    {
        var response = new byte[7 + pdu.Length];
        BinaryPrimitives.WriteUInt16BigEndian(response.AsSpan(0, 2), transactionId);
        BinaryPrimitives.WriteUInt16BigEndian(response.AsSpan(2, 2), 0);
        BinaryPrimitives.WriteUInt16BigEndian(response.AsSpan(4, 2), (ushort)(pdu.Length + 1));
        response[6] = unitId;
        pdu.CopyTo(response.AsSpan(7));
        return response;
    }

    private static async Task<bool> ReadExactOrClosedAsync(NetworkStream stream, byte[] buffer, CancellationToken token)
    {
        var offset = 0;
        while (offset < buffer.Length)
        {
            var read = await stream.ReadAsync(buffer.AsMemory(offset, buffer.Length - offset), token);
            if (read == 0)
            {
                return false;
            }

            offset += read;
        }

        return true;
    }

    private static string ToHex(byte[] bytes)
    {
        if (bytes.Length == 0)
        {
            return "";
        }

        var sb = new StringBuilder(bytes.Length * 3);
        foreach (var b in bytes)
        {
            if (sb.Length > 0)
            {
                sb.Append(' ');
            }

            sb.Append(b.ToString("X2"));
        }

        return sb.ToString();
    }

    private static double TicksToMs(long ticks)
    {
        return ticks * 1000d / Stopwatch.Frequency;
    }
}

