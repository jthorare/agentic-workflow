using System.Reflection;
using Aw.Sindri.Core.Text;
using Aw.Sindri.Host.Mcp;

namespace Aw.Sindri.Tests.Mcp;

/// <summary>Every fence plan is a set of fields.</summary>
public sealed class FencePlanTests
{
    [Fact, Trait("Lane", "unit")]
    public void No_plan_names_a_field_twice()
    {
        var plans = typeof(FencePlan)
            .GetProperties(BindingFlags.Static | BindingFlags.NonPublic)
            .Where(static property => property.PropertyType == typeof(FencePlan))
            .Select(static property => (property.Name, Plan: (FencePlan)property.GetValue(obj: null)!))
            .ToArray();

        Assert.NotEmpty(plans);
        Assert.Empty(plans.SelectMany(static plan => plan.Plan.Fields
            .GroupBy(static field => field.Path, StringComparer.Ordinal)
            .Where(static same => same.Skip(1).Any())
            .Select(same => plan.Name + ": " + same.Key)));
    }
}
