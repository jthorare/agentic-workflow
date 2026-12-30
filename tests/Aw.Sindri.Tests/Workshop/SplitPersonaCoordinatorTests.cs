using System.Text;
using Aw.Kernel.Json;
using Aw.Kernel.Testing;
using Aw.Sindri.Core.Workshop.Personas;

namespace Aw.Sindri.Tests.Workshop;

/// <summary>Split Personas coordinator: isolated side-by-side cookie and web-storage partitions.</summary>
[Lane(TestLane.Unit)]
public sealed class SplitPersonaCoordinatorTests
{
    [Fact]
    public void Side_by_side_personas_isolate_cookies_and_web_storage_completely()
    {
        var coordinator = new SplitPersonaCoordinator();
        var adminId = PersonaId.From("admin");
        var buyerId = PersonaId.From("buyer");

        Assert.True(coordinator.AddPersona(new PersonaPartition(adminId, "Admin", "partition-admin", "admin")).IsSuccess);
        Assert.True(coordinator.AddPersona(new PersonaPartition(buyerId, "Buyer", "partition-buyer", "customer")).IsSuccess);

        Assert.True(coordinator.SetCookie(adminId, "session", "tok-admin").IsSuccess);
        Assert.True(coordinator.SetCookie(buyerId, "session", "tok-buyer").IsSuccess);
        Assert.True(coordinator.SetStorageItem(adminId, "theme", "dark").IsSuccess);
        Assert.True(coordinator.SetStorageItem(buyerId, "cart", "2").IsSuccess);

        Assert.Equal("tok-admin", coordinator.GetCookie(adminId, "session"));
        Assert.Equal("tok-admin", coordinator.GetCookie(adminId, " session "));
        Assert.Null(coordinator.GetCookie(adminId, "   "));
        Assert.Equal("tok-buyer", coordinator.GetCookie(buyerId, "session"));
        Assert.Equal("dark", coordinator.GetStorageItem(adminId, " theme "));
        Assert.Null(coordinator.GetStorageItem(adminId, " "));
        Assert.Null(coordinator.GetStorageItem(buyerId, "theme"));
        Assert.Equal("2", coordinator.GetStorageItem(buyerId, "cart"));
        Assert.Null(coordinator.GetStorageItem(adminId, "cart"));

        Assert.True(coordinator.ClearSession(adminId).IsSuccess);
        Assert.Null(coordinator.GetCookie(adminId, "session"));
        Assert.Equal("tok-buyer", coordinator.GetCookie(buyerId, "session"));
        Assert.Equal("2", coordinator.GetStorageItem(buyerId, "cart"));
    }

    [Fact]
    public void Duplicate_ids_and_shared_storage_keys_are_refused()
    {
        var coordinator = new SplitPersonaCoordinator(maxPersonas: 2);
        var first = PersonaId.From("p1");
        Assert.True(coordinator.AddPersona(new PersonaPartition(first, "User A", "store-a")).IsSuccess);

        var dupId = coordinator.AddPersona(new PersonaPartition(first, "User A2", "store-b"));
        Assert.True(dupId.IsError);
        Assert.Equal(PersonaErrors.DuplicateId.Code, dupId.Error.Code);

        var dupKey = coordinator.AddPersona(new PersonaPartition(PersonaId.From("p2"), "User B", "STORE-A"));
        Assert.True(dupKey.IsError);
        Assert.Equal(PersonaErrors.DuplicateStorageKey.Code, dupKey.Error.Code);

        Assert.True(coordinator.AddPersona(new PersonaPartition(PersonaId.From("p2"), "User B", "store-b")).IsSuccess);
        var overCap = coordinator.AddPersona(new PersonaPartition(PersonaId.From("p3"), "User C", "store-c"));
        Assert.True(overCap.IsError);
        Assert.Equal(PersonaErrors.Invalid.Code, overCap.Error.Code);
    }

    [Fact]
    public void Selecting_and_removing_personas_updates_active_focus_without_affecting_siblings()
    {
        var coordinator = new SplitPersonaCoordinator();
        var p1 = PersonaId.From("p1");
        var p2 = PersonaId.From("p2");

        Assert.True(coordinator.AddPersona(new PersonaPartition(p1, "First", "key-1")).IsSuccess);
        Assert.True(coordinator.AddPersona(new PersonaPartition(p2, "Second", "key-2")).IsSuccess);
        Assert.Equal(p1, coordinator.ActivePersonaId);

        Assert.True(coordinator.SelectPersona(p2).IsSuccess);
        Assert.Equal(p2, coordinator.ActivePersonaId);

        Assert.True(coordinator.RemovePersona(p2));
        Assert.Equal(p1, coordinator.ActivePersonaId);
        _ = Assert.Single(coordinator.ListSessions());
    }

    [Fact]
    public void Persona_id_round_trips_through_json_and_rejects_invalid_values()
    {
        var id = PersonaId.From("persona-qa-1");
        var options = AwJson.CreateOptions(ChaosMultiverseJsonContext.Default);
        var bytes = AwJson.Serialize(id, options);

        Assert.Equal("\"persona-qa-1\"", Encoding.UTF8.GetString(bytes));
        Assert.Equal(id, AwJson.Deserialize<PersonaId>(bytes, options).Value);
        Assert.False(PersonaId.TryFrom("bad id", out _));
    }
}
