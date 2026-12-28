using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Home;

namespace Aw.Sindri.Testing;

/// <summary>The aw-meta owner-answer write in memory (<see cref="IMetaOwnerAnswerer"/>): records each answer and succeeds, or fails with the error a test set.</summary>
public sealed class FakeMetaOwnerAnswerer : IMetaOwnerAnswerer
{
    private readonly List<(string Team, int Number, string Text)> _answers = [];

    /// <summary>Gets the answers written, in order.</summary>
    public IReadOnlyList<(string Team, int Number, string Text)> Answers => _answers;

    /// <summary>Gets or sets the error the next writes fail with; null records them.</summary>
    public Error? Failure { get; set; }

    /// <inheritdoc />
    public ValueTask<Result<string>> Answer(string team, int number, string text, CancellationToken cancellationToken)
    {
        if (MetaQueryRules.TeamProblem(team) is { } refused)
        {
            return ValueTask.FromResult<Result<string>>(SindriErrors.InvalidInput.With(refused));
        }

        if (Failure is { } failure)
        {
            return ValueTask.FromResult<Result<string>>(failure);
        }

        _answers.Add((team, number, text));
        return ValueTask.FromResult<Result<string>>("recorded");
    }
}
