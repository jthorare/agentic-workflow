using System.Reflection.Emit;

namespace Aw.Architecture.Tests.Rules;

/// <summary>One decoded IL instruction.</summary>
/// <param name="Offset">Where it starts in the method body.</param>
/// <param name="Code">The opcode.</param>
/// <param name="Token">The metadata token of its operand; 0 when the operand is not a token.</param>
/// <param name="Constant">The int an ldc.i4 form pushes; null for every other instruction.</param>
/// <param name="Targets">The offsets a branch or a switch may jump to.</param>
internal sealed record IlInstruction(int Offset, OpCode Code, int Token, int? Constant, IReadOnlyList<int> Targets);
