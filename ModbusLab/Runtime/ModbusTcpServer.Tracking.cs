using ModbusLab.Models;
using ModbusLab.Runtime;

namespace ModbusLab;

public sealed partial class ModbusTcpServer
{
    private const int MaxLogCapacity = 500;
    private const int LogPayloadSampleInterval = 32;

    private void TrackBlocks(ModbusRequestInfo request, string client, int requestBytes)
    {
        foreach (var block in GetRequestBlocks(request))
        {
            var key = $"{client}|{block.Area}|{block.Access}|{block.FunctionCode}|{block.Start}|{block.Count}";
            var runtime = _blocks.GetOrAdd(key, _ => new BlockAccessRuntime(client, block.Area, block.Access, block.FunctionCode, block.Start, block.Count));
            runtime.Record(requestBytes);
        }
    }

    private static IEnumerable<RequestBlockInfo> GetRequestBlocks(ModbusRequestInfo request)
    {
        var pdu = request.Pdu;
        switch (request.FunctionCode)
        {
            case 1 when pdu.Length >= 5:
                yield return new RequestBlockInfo(MemoryArea.Coils, "Read", request.FunctionCode, ReadUInt16(pdu, 1), ReadUInt16(pdu, 3));
                break;
            case 2 when pdu.Length >= 5:
                yield return new RequestBlockInfo(MemoryArea.DiscreteInputs, "Read", request.FunctionCode, ReadUInt16(pdu, 1), ReadUInt16(pdu, 3));
                break;
            case 3 when pdu.Length >= 5:
                yield return new RequestBlockInfo(MemoryArea.HoldingRegisters, "Read", request.FunctionCode, ReadUInt16(pdu, 1), ReadUInt16(pdu, 3));
                break;
            case 4 when pdu.Length >= 5:
                yield return new RequestBlockInfo(MemoryArea.InputRegisters, "Read", request.FunctionCode, ReadUInt16(pdu, 1), ReadUInt16(pdu, 3));
                break;
            case 5 when pdu.Length >= 5:
                yield return new RequestBlockInfo(MemoryArea.Coils, "Write", request.FunctionCode, ReadUInt16(pdu, 1), 1);
                break;
            case 6 when pdu.Length >= 5:
                yield return new RequestBlockInfo(MemoryArea.HoldingRegisters, "Write", request.FunctionCode, ReadUInt16(pdu, 1), 1);
                break;
            case 15 when pdu.Length >= 5:
                yield return new RequestBlockInfo(MemoryArea.Coils, "Write", request.FunctionCode, ReadUInt16(pdu, 1), ReadUInt16(pdu, 3));
                break;
            case 16 when pdu.Length >= 5:
                yield return new RequestBlockInfo(MemoryArea.HoldingRegisters, "Write", request.FunctionCode, ReadUInt16(pdu, 1), ReadUInt16(pdu, 3));
                break;
            case 22 when pdu.Length >= 7:
                yield return new RequestBlockInfo(MemoryArea.HoldingRegisters, "Write", request.FunctionCode, ReadUInt16(pdu, 1), 1);
                break;
            case 23 when pdu.Length >= 10:
                yield return new RequestBlockInfo(MemoryArea.HoldingRegisters, "Read", request.FunctionCode, ReadUInt16(pdu, 1), ReadUInt16(pdu, 3));
                yield return new RequestBlockInfo(MemoryArea.HoldingRegisters, "Write", request.FunctionCode, ReadUInt16(pdu, 5), ReadUInt16(pdu, 7));
                break;
        }
    }

    private async Task ApplyThrottleAsync(CancellationToken token)
    {
        var maxRps = _profile.MaxRequestsPerSecond;
        if (maxRps <= 0)
        {
            return;
        }

        var now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        int delay;
        lock (_throttleSync)
        {
            if (_throttleSecond != now)
            {
                _throttleSecond = now;
                _throttleCount = 0;
            }

            _throttleCount++;
            delay = _throttleCount > maxRps ? 1000 : 0;
        }

        if (delay > 0)
        {
            await Task.Delay(delay, token);
        }
    }

    private void AddLog(string client, byte unitId, byte functionCode, string summary, byte[] request, byte[] response, bool isError)
    {
        lock (_logSync)
        {
            var now = DateTimeOffset.Now;
            var existing = _logs.FirstOrDefault(x =>
                x.Client == client &&
                x.UnitId == unitId &&
                x.FunctionCode == functionCode &&
                x.Summary == summary &&
                x.IsError == isError);

            if (existing is not null)
            {
                existing.Count++;
                existing.LastTimestamp = now;
                existing.IsError = isError;
                if (existing.Count % LogPayloadSampleInterval == 0)
                {
                    existing.RequestHex = ToHex(request);
                    existing.ResponseHex = ToHex(response);
                }

                return;
            }

            _logs.Insert(0, new ModbusLogEntry
            {
                FirstTimestamp = now,
                LastTimestamp = now,
                Client = client,
                UnitId = unitId,
                FunctionCode = functionCode,
                Summary = summary,
                RequestHex = ToHex(request),
                ResponseHex = ToHex(response),
                IsError = isError,
                Count = 1
            });

            var capacity = Math.Clamp(_profile.LogCapacity, 100, MaxLogCapacity);
            while (_logs.Count > capacity)
            {
                var oldest = 0;
                for (var i = 1; i < _logs.Count; i++)
                {
                    if (_logs[i].LastTimestamp < _logs[oldest].LastTimestamp)
                    {
                        oldest = i;
                    }
                }

                _logs.RemoveAt(oldest);
            }
        }
    }

    private string DisplayRange(MemoryArea area, int start, int count)
    {
        if (count == 1)
        {
            return DisplayAddress(area, start);
        }

        return $"{DisplayAddress(area, start)}..{DisplayAddress(area, start + count - 1)}";
    }

    private string DisplayAddress(MemoryArea area, int address)
    {
        var baseAddress = _profile.AddressBase + address;
        if (!_profile.ShowClassicAddresses)
        {
            return baseAddress.ToString();
        }

        var classic = area switch
        {
            MemoryArea.Coils => 1 + address,
            MemoryArea.DiscreteInputs => 10001 + address,
            MemoryArea.InputRegisters => 30001 + address,
            MemoryArea.HoldingRegisters => 40001 + address,
            _ => baseAddress
        };
        return $"{baseAddress} ({classic})";
    }
}

