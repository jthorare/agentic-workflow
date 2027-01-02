using Aw.Sindri.Contracts.Http;

namespace Aw.Sindri.Contracts.Home.Http;

/// <summary>One todo, with its open conflict when it has one, in the same wire shape the list serves.</summary>
/// <param name="AsOf">How fresh the views are.</param>
/// <param name="Todo">The todo.</param>
public sealed record GetTodoResponse(AsOf AsOf, TodoItem Todo);
