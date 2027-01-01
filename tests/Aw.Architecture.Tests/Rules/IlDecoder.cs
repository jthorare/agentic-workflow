using System.Buffers.Binary;
using System.Reflection;
using System.Reflection.Emit;

namespace Aw.Architecture.Tests.Rules;

/// <summary>Decodes a method body into its instructions, so an operand's bytes are never taken for an opcode.</summary>
internal static class IlDecoder
{
    private const byte TwoBytePrefix = 0xFE;

    private static readonly Dictionary<ushort, OpCode> _codes = typeof(OpCodes).GetFields(BindingFlags.Public | BindingFlags.Static)
        .Select(static f => (OpCode)f.GetValue(obj: null)!).ToDictionary(static c => unchecked((ushort)c.Value));

    private static readonly Dictionary<OperandType, int> _sizes = new()
    {
        [OperandType.InlineNone] = 0,
        [OperandType.ShortInlineBrTarget] = 1,
        [OperandType.ShortInlineI] = 1,
        [OperandType.ShortInlineVar] = 1,
        [OperandType.InlineVar] = 2,
        [OperandType.InlineI8] = 8,
        [OperandType.InlineR] = 8,
    };

    /// <summary>Decodes a method body.</summary>
    /// <param name="il">The bytes of the body.</param>
    /// <returns>Its instructions, in order.</returns>
    public static IReadOnlyList<IlInstruction> Decode(byte[] il)
    {
        var found = new List<IlInstruction>();
        for (var at = 0; at < il.Length;)
        {
            var start = at;
            var value = il[at] == TwoBytePrefix ? BinaryPrimitives.ReadUInt16BigEndian(il.AsSpan(at)) : il[at];
            var code = _codes[value];
            at += code.Size;
            var operand = il.AsSpan(at);
            at += OperandSize(code.OperandType, operand);
            found.Add(new IlInstruction(start, code, IsToken(code.OperandType) ? BinaryPrimitives.ReadInt32LittleEndian(operand) : 0, Constant(code, operand), Targets(code.OperandType, operand, at)));
        }

        return found;
    }

    // Every operand that is not listed (a token, an int, a float or a long branch) takes 4 bytes.
    private static int OperandSize(OperandType type, ReadOnlySpan<byte> operand) =>
        type == OperandType.InlineSwitch ? 4 + (4 * BinaryPrimitives.ReadInt32LittleEndian(operand)) : _sizes.GetValueOrDefault(type, 4);

    private static bool IsToken(OperandType type) =>
        type is OperandType.InlineMethod or OperandType.InlineField or OperandType.InlineType or OperandType.InlineTok or OperandType.InlineString or OperandType.InlineSig;

    // ldc.i4.m1 to ldc.i4.8 are one run of opcodes, 0x15 to 0x1E.
    private static int? Constant(OpCode code, ReadOnlySpan<byte> operand)
    {
        if (code == OpCodes.Ldc_I4)
        {
            return BinaryPrimitives.ReadInt32LittleEndian(operand);
        }

        if (code == OpCodes.Ldc_I4_S)
        {
            return unchecked((sbyte)operand[0]);
        }

        return code.Value >= OpCodes.Ldc_I4_M1.Value && code.Value <= OpCodes.Ldc_I4_8.Value ? code.Value - OpCodes.Ldc_I4_0.Value : null;
    }

    private static int[] Targets(OperandType type, ReadOnlySpan<byte> operand, int next)
    {
        if (type == OperandType.ShortInlineBrTarget)
        {
            return [next + unchecked((sbyte)operand[0])];
        }

        if (type == OperandType.InlineBrTarget)
        {
            return [next + BinaryPrimitives.ReadInt32LittleEndian(operand)];
        }

        if (type != OperandType.InlineSwitch)
        {
            return [];
        }

        var targets = new int[BinaryPrimitives.ReadInt32LittleEndian(operand)];
        for (var i = 0; i < targets.Length; i++)
        {
            targets[i] = next + BinaryPrimitives.ReadInt32LittleEndian(operand[(4 * (i + 1))..]);
        }

        return targets;
    }
}
