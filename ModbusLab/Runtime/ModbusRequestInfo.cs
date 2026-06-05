using System.Buffers.Binary;

namespace ModbusLab.Runtime;
public sealed class ModbusRequestInfo
{
    public byte UnitId { get; private init; }
    public byte FunctionCode { get; private init; }
    public byte[] Pdu { get; private init; } = [];
    public int StartAddress { get; private init; }
    public int Quantity { get; private init; }
    public string Summary { get; private init; } = "";

    public static ModbusRequestInfo Parse(byte unitId, byte[] pdu)
    {
        if (pdu.Length == 0)
        {
            throw new ModbusException(0x03, "Empty PDU.");
        }

        var fc = pdu[0];
        var start = pdu.Length >= 3 ? BinaryPrimitives.ReadUInt16BigEndian(pdu.AsSpan(1, 2)) : 0;
        var quantity = pdu.Length >= 5 ? BinaryPrimitives.ReadUInt16BigEndian(pdu.AsSpan(3, 2)) : 1;
        return new ModbusRequestInfo
        {
            UnitId = unitId,
            FunctionCode = fc,
            Pdu = pdu,
            StartAddress = start,
            Quantity = quantity,
            Summary = $"{ModbusTcpServer.DescribeFunction(fc)} @{start} x{quantity}"
        };
    }
}

