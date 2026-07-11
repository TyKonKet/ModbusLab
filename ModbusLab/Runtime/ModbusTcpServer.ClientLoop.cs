using ModbusLab.Runtime;
using System.Diagnostics;

namespace ModbusLab;

public sealed partial class ModbusTcpServer
{
    private async Task AcceptLoopAsync(CancellationToken token)
    {
        Debug.Assert(_listener is not null);
        while (!token.IsCancellationRequested)
        {
            try
            {
                var tcpClient = await _listener.AcceptTcpClientAsync(token);
                tcpClient.NoDelay = true;
                var endpoint = tcpClient.Client.RemoteEndPoint?.ToString() ?? Guid.NewGuid().ToString("N");
                var client = new ClientRuntime(endpoint, tcpClient);
                _clients[endpoint] = client;
                Interlocked.Increment(ref _totalConnections);
                _ = Task.Run(() => HandleClientAsync(client, token), token);
            }
            catch (OperationCanceledException)
            {
                break;
            }
            catch (Exception ex)
            {
                LastError = ex.Message;
                await Task.Delay(250, CancellationToken.None);
            }
        }
    }

    private async Task HandleClientAsync(ClientRuntime client, CancellationToken serverToken)
    {
        using var linkedCts = CancellationTokenSource.CreateLinkedTokenSource(serverToken, client.Cancellation.Token);
        var token = linkedCts.Token;
        try
        {
            await using var stream = client.TcpClient.GetStream();
            while (!token.IsCancellationRequested)
            {
                var header = new byte[7];
                if (!await ReadExactOrClosedAsync(stream, header, token))
                {
                    break;
                }

                var transactionId = ReadUInt16(header, 0);
                var protocolId = ReadUInt16(header, 2);
                var length = ReadUInt16(header, 4);
                var unitId = header[6];
                if (protocolId != 0 || length < 1)
                {
                    throw new ModbusException(0x03, "Invalid MBAP header.");
                }

                var pdu = new byte[length - 1];
                if (!await ReadExactOrClosedAsync(stream, pdu, token))
                {
                    break;
                }

                var requestBytes = new byte[header.Length + pdu.Length];
                header.CopyTo(requestBytes, 0);
                pdu.CopyTo(requestBytes, header.Length);
                Interlocked.Add(ref _bytesIn, requestBytes.Length);
                client.AddBytesIn(requestBytes.Length);
                await ApplyThrottleAsync(token);

                var sw = Stopwatch.StartNew();
                byte[] responsePdu;
                string summary;
                var isError = false;
                try
                {
                    if (_profile.ResponseDelayMs > 0)
                    {
                        await Task.Delay(_profile.ResponseDelayMs, token);
                    }

                    var request = ModbusRequestInfo.Parse(unitId, pdu);
                    TrackBlocks(request, client.Key, requestBytes.Length);
                    if (_profile.UnitId.HasValue && _profile.UnitId.Value != unitId)
                    {
                        throw new ModbusException(0x0B, "Unit ID not served.");
                    }

                    if (MatchFault(request) is { } fault)
                    {
                        if (fault.DelayMs > 0)
                        {
                            await Task.Delay(fault.DelayMs, token);
                        }

                        if (fault.DropConnection)
                        {
                            client.Close();
                            break;
                        }

                        if (fault.ExceptionCode > 0)
                        {
                            throw new ModbusException((byte)fault.ExceptionCode, "Fault rule exception.");
                        }
                    }

                    responsePdu = HandleRequest(request, out summary);
                }
                catch (ModbusException ex)
                {
                    var fc = pdu.Length > 0 ? pdu[0] : (byte)0;
                    responsePdu = [unchecked((byte)(fc | 0x80)), ex.Code];
                    summary = $"{DescribeFunction(fc)} -> exception {ex.Code:00}";
                    isError = true;
                    Interlocked.Increment(ref _errorCount);
                }
                catch (Exception ex)
                {
                    var fc = pdu.Length > 0 ? pdu[0] : (byte)0;
                    responsePdu = [unchecked((byte)(fc | 0x80)), 0x04];
                    summary = $"{DescribeFunction(fc)} -> server failure: {ex.Message}";
                    isError = true;
                    Interlocked.Increment(ref _errorCount);
                    Interlocked.Increment(ref _exceptionCount);
                }

                sw.Stop();
                var response = BuildResponse(transactionId, unitId, responsePdu);
                await stream.WriteAsync(response, token);
                Interlocked.Add(ref _bytesOut, response.Length);
                client.AddBytesOut(response.Length);
                Interlocked.Increment(ref _requestCount);
                Interlocked.Add(ref _totalLatencyTicks, sw.ElapsedTicks);
                Interlocked.Exchange(ref _lastLatencyTicks, sw.ElapsedTicks);
                var functionCode = pdu.Length > 0 ? pdu[0] : (byte)0;
                _functionCounts.AddOrUpdate(functionCode, 1, (_, current) => current + 1);
                client.AddRequest(summary, isError, sw.Elapsed);
                AddLog(client.Key, unitId, functionCode, summary, requestBytes, response, isError);
            }
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception ex)
        {
            client.LastSummary = ex.Message;
            Interlocked.Increment(ref _errorCount);
        }
        finally
        {
            client.Active = false;
            client.DisconnectedAt = DateTimeOffset.Now;
        }
    }
}

