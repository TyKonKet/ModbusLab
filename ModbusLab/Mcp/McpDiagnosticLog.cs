namespace ModbusLab.Mcp;

public sealed record McpDiagnosticEntry(DateTimeOffset Timestamp, string Operation, bool Success, string Message);

public static class McpDiagnosticLog
{
    private const int MaxEntries = 200;
    private static readonly Lock Sync = new();
    private static readonly List<McpDiagnosticEntry> Entries = [];

    public static void Add(string operation, bool success, string message)
    {
        lock (Sync)
        {
            Entries.Insert(0, new McpDiagnosticEntry(DateTimeOffset.Now, operation, success, message));
            if (Entries.Count > MaxEntries)
            {
                Entries.RemoveRange(MaxEntries, Entries.Count - MaxEntries);
            }
        }
    }

    public static IReadOnlyList<McpDiagnosticEntry> Snapshot()
    {
        lock (Sync)
        {
            return [.. Entries];
        }
    }
}
