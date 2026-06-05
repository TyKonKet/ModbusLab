using ModbusLab.Models;

namespace ModbusLab.Runtime;
internal readonly record struct RequestBlockInfo(MemoryArea Area, string Access, byte FunctionCode, int Start, int Count);

