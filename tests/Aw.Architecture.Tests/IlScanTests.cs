using System.Reflection;
using System.Reflection.Emit;
using System.Runtime.Loader;
using Aw.Architecture.Tests.Rules;

namespace Aw.Architecture.Tests;

/// <summary>The decoded IL scan reads the same calls from a Debug body (nops) as from a Release body, and refuses what it cannot read.</summary>
[Trait("Lane", "integration")]
public sealed class IlScanTests
{
    private static readonly MethodInfo _bool = typeof(Task).GetMethod(nameof(Task.ConfigureAwait), [typeof(bool)])!;
    private static readonly MethodInfo _options = typeof(Task).GetMethod(nameof(Task.ConfigureAwait), [typeof(ConfigureAwaitOptions)])!;

    [Theory]
    [InlineData(false)]   // as a Release build writes it
    [InlineData(true)]    // as a Debug build writes it
    public void A_constant_argument_is_read_with_and_without_nops(bool nops)
    {
        Assert.Equal((true, false), Argument(_bool, il => il.Emit(OpCodes.Ldc_I4_1), nops));
        Assert.Equal((true, false), Argument(_bool, il => il.Emit(OpCodes.Ldc_I4_S, (sbyte)1), nops));
        Assert.Equal((false, false), Argument(_bool, il => il.Emit(OpCodes.Ldc_I4_0), nops));
        Assert.Equal((false, true), Argument(_options, il => il.Emit(OpCodes.Ldc_I4_3), nops));    // ContinueOnCapturedContext | SuppressThrowing
        Assert.Equal((false, false), Argument(_options, il => il.Emit(OpCodes.Ldc_I4_2), nops));   // SuppressThrowing
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void An_argument_another_path_replaces_is_not_a_constant(bool nops) =>
        Assert.Equal((false, false), Argument(_bool, EmitTwoPaths, nops));

    [Fact]
    public void An_opcode_byte_inside_an_operand_is_not_a_call()
    {
        // 0x0A000028: the bytes 28 00 00 0A are a call with a MemberRef token, here they are the constant of an ldc.i4
        var method = Method(il =>
        {
            il.Emit(OpCodes.Ldc_I4, 0x0A000028);
            il.Emit(OpCodes.Pop);
        });
        Assert.Empty(IlScan.Calls(method));
    }

    // cond ? true : false, the way a compiler may join the two paths: the jump lands on the call, past the last constant.
    private static void EmitTwoPaths(ILGenerator il)
    {
        var (other, join) = (il.DefineLabel(), il.DefineLabel());
        il.Emit(OpCodes.Ldc_I4_0);
        il.Emit(OpCodes.Brtrue_S, other);
        il.Emit(OpCodes.Ldc_I4_0);
        il.Emit(OpCodes.Br_S, join);
        il.MarkLabel(other);
        il.Emit(OpCodes.Ldc_I4_1);
        il.MarkLabel(join);
    }

    private static (bool True, bool Captures) Argument(MethodInfo configureAwait, Action<ILGenerator> push, bool nops)
    {
        var call = Assert.Single(IlScan.Calls(Method(il =>
        {
            il.Emit(OpCodes.Ldnull);
            push(il);
            if (nops)
            {
                il.Emit(OpCodes.Nop);
                il.Emit(OpCodes.Nop);
            }

            il.Emit(OpCodes.Callvirt, configureAwait);
            il.Emit(OpCodes.Pop);
        })));
        Assert.True(call.ConfiguresAwait);
        return (!call.TakesOptions && call.ConstantTrueArgument, call.TakesOptions && call.CapturesContextOption);
    }

    // A real method in a real assembly image, so its tokens resolve as those of a built assembly do.
    private static MethodInfo Method(Action<ILGenerator> body)
    {
        var assembly = new PersistedAssemblyBuilder(new AssemblyName("IlScanFixture"), typeof(object).Assembly);
        var type = assembly.DefineDynamicModule("IlScanFixture").DefineType("Holder", TypeAttributes.Public);
        var il = type.DefineMethod("Run", MethodAttributes.Public | MethodAttributes.Static, typeof(void), []).GetILGenerator();
        body(il);
        il.Emit(OpCodes.Ret);
        _ = type.CreateType();
        using var image = new MemoryStream();
        assembly.Save(image);
        image.Position = 0;
        return new AssemblyLoadContext(name: null, isCollectible: true).LoadFromStream(image).GetType("Holder", throwOnError: true)!.GetMethod("Run")!;
    }
}
