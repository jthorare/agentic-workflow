namespace Aw.Meta.Features.LaneModel;

// What a model switch will act on, once every refusal has been checked. Resume is the line typed after the switch; null means none.
internal sealed record ModelPlan(string Team, string Lane, string Model, string? Resume)
{
    internal string Session => Team + "-" + Lane;

    internal string ModelLine => "/model " + Model;
}
