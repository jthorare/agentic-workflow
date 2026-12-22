using System.Text.Json.Serialization;

namespace Aw.Sindri.Core.Events;

/// <summary>How serious a collision between two worktrees is.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<CollisionSeverity>))]
public enum CollisionSeverity
{
    /// <summary>Both trees edit the same file. They can still merge, one after the other.</summary>
    Warning,

    /// <summary>Both trees edit inside one Terraform root. Two applies on one state must not run side by side.</summary>
    Blocking,
}
