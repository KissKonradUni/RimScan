using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;

namespace RimScan;

/// <summary>One IL instruction.</summary>
/// <param name="Operand">The number behind the opcode, such as a token or a constant. 0 if there is none, or if it is a switch.</param>
internal readonly record struct Instruction(int Offset, int Size, OpCode Code, long Operand);

/// <summary>The instructions of one method.</summary>
/// <param name="Instructions">In the order of their offsets. They overlap if the method hides code.</param>
/// <param name="JumpTargets">Offsets that can be reached from somewhere else than the instruction before.</param>
/// <param name="Complete">False if some bytes were not valid instructions.</param>
internal sealed record MethodCode(IReadOnlyList<Instruction> Instructions, IReadOnlySet<int> JumpTargets, bool Complete)
{
    public bool Overlaps => Instructions.Zip(Instructions.Skip(1)).Any(pair => pair.First.Offset + pair.First.Size > pair.Second.Offset);
}

/// <summary>Splits the body of a method into instructions.</summary>
internal static class Instructions
{
    /// <summary>All real opcodes. The list of .NET also has a few placeholders, called "Nternal", which are not valid in a method.</summary>
    private static readonly Dictionary<int, OpCode> codes = typeof(OpCodes).GetFields(BindingFlags.Public | BindingFlags.Static)
        .Select(f => (OpCode)f.GetValue(null)!).Where(c => c.OpCodeType != OpCodeType.Nternal).ToDictionary(c => c.Value & 0xFFFF);

    /// <summary>
    /// Reads from the start, from every handler, and from every place that is jumped to. Reading only from top to bottom could
    /// be fooled: a jump over one junk byte is enough to make everything after it look like something else.
    /// </summary>
    /// <param name="handlers">Offsets where exception handlers and filters start.</param>
    public static MethodCode Read(ReadOnlySpan<byte> body, IEnumerable<int> handlers, Budget budget)
    {
        bool complete = true;
        var targets = new HashSet<int>();
        var found = new Dictionary<int, Instruction>();
        var starts = new Queue<int>(handlers.Prepend(0));
        while (starts.TryDequeue(out int offset))
        {
            targets.Add(offset);
            while (offset != body.Length && !found.ContainsKey(offset))
            {
                if (!TryReadOne(body, offset, starts, out Instruction instruction))
                {
                    complete = false;
                    break;
                }
                budget.Spend(instruction.Size);
                found.Add(offset, instruction);
                offset += instruction.Size;
            }
        }
        return new MethodCode(found.Values.OrderBy(i => i.Offset).ToList(), targets, complete);
    }

    /// <param name="jumps">Gets the offsets that this instruction can jump to.</param>
    private static bool TryReadOne(ReadOnlySpan<byte> body, int offset, Queue<int> jumps, out Instruction instruction)
    {
        instruction = default;
        if (offset < 0 || offset >= body.Length)
            return false;

        // Opcodes are one byte, or two if the first one is FE.
        int value = body[offset], start = offset + 1;
        if (value == 0xFE)
        {
            if (start == body.Length)
                return false;
            value = 0xFE00 | body[start++];
        }
        if (!codes.TryGetValue(value, out OpCode code))
            return false;

        ReadOnlySpan<byte> rest = body[start..];
        if (code.OperandType == OperandType.InlineSwitch)
            return TryReadSwitch(rest, offset, start, code, jumps, out instruction);

        int size = OperandSize(code.OperandType);
        if (rest.Length < size)
            return false;
        long operand = size switch
        {
            1 => (sbyte)rest[0],
            2 => BinaryPrimitives.ReadInt16LittleEndian(rest),
            4 => BinaryPrimitives.ReadInt32LittleEndian(rest),
            8 => BinaryPrimitives.ReadInt64LittleEndian(rest),
            _ => 0,
        };
        int end = start + size;
        // Jumps count from the end of the instruction.
        if (code.OperandType is OperandType.InlineBrTarget or OperandType.ShortInlineBrTarget)
            jumps.Enqueue(unchecked(end + (int)operand));
        instruction = new Instruction(offset, end - offset, code, operand);
        return true;
    }

    /// <summary>A switch has a count, and then that many jumps.</summary>
    private static bool TryReadSwitch(ReadOnlySpan<byte> rest, int offset, int start, OpCode code, Queue<int> jumps, out Instruction instruction)
    {
        instruction = default;
        if (rest.Length < 4)
            return false;
        uint count = BinaryPrimitives.ReadUInt32LittleEndian(rest);
        if (count > (rest.Length - 4) / 4)
            return false;
        int end = start + 4 + 4 * (int)count;
        for (int i = 1; i <= count; i++)
            jumps.Enqueue(unchecked(end + BinaryPrimitives.ReadInt32LittleEndian(rest[(4 * i)..])));
        instruction = new Instruction(offset, end - offset, code, 0);
        return true;
    }

    private static int OperandSize(OperandType type) => type switch
    {
        OperandType.InlineNone => 0,
        OperandType.ShortInlineI or OperandType.ShortInlineVar or OperandType.ShortInlineBrTarget => 1,
        OperandType.InlineVar => 2,
        OperandType.InlineI8 or OperandType.InlineR => 8,
        _ => 4,
    };
}
