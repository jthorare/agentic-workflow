using Aw.Context.Features.SyncSources;

namespace Aw.Context.Tests.SynthesizeConcepts;

[Trait("Lane", "unit")]
public sealed class VectorSumTests
{
    private static readonly float[] _right = [2f, 0f];
    private static readonly float[] _left = [-2f, 0f];
    private static readonly float[] _up = [0f, 2f];

    [Fact]
    public void Unit_is_the_direction_between_the_vectors_at_length_one()
    {
        var sum = new VectorSum(2);
        sum.Add(_right);
        sum.Add(_up);

        var unit = sum.Unit();

        Assert.NotNull(unit);
        Assert.Equal(1f, MathF.Sqrt(unit.Sum(v => v * v)), 4);
        Assert.Equal(unit[0], unit[1], 4);
    }

    [Fact]
    public void Vectors_that_cancel_out_have_no_unit()
    {
        var sum = new VectorSum(2);
        sum.Add(_right);
        sum.Add(_left);

        Assert.Null(sum.Unit());
    }
}
