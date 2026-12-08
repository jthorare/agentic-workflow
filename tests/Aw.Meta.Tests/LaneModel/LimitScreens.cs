namespace Aw.Meta.Tests.LaneModel;

/// <summary>What a lane's pane shows around a per-model usage limit, as Claude Code prints it.</summary>
internal static class LimitScreens
{
    internal const string Rule = "────────────────────";

    /// <summary>The menu Claude Code opens when a per-model limit hits.</summary>
    internal const string Menu =
        "You've hit your Fable limit · resets Dec 11, 4am\n" +
        "\n" +
        "  What do you want to do?\n" +
        "\n" +
        "  ❯ 1. Stop and wait for limit to reset\n" +
        "    2. Wait here, then continue automatically at Dec 11, 4am\n" +
        "    3. Add funds to continue with usage credits\n" +
        "\n" +
        "  Enter to confirm · Esc to cancel";

    /// <summary>The pane once Escape closed the menu: the limit message and an empty input box.</summary>
    internal const string Limited = "You've hit your Fable limit · resets Dec 11, 4am\n" + Rule + "\n❯ \n" + Rule + "\n";

    /// <summary>The pane after `/model claude-opus-5-5`, as Claude Code 2.1.339 printed it.</summary>
    internal const string Confirmed = "❯ /model claude-opus-5-5\n  ⎿  Set model to Opus 5.5 and saved as your default for new sessions\n" + Rule + "\n❯ \n" + Rule + "\n";

    /// <summary>The confirmation line of an earlier switch, still on screen.</summary>
    internal const string EarlierConfirmation = "  ⎿  Set model to Opus 5.5 and saved as your default for new sessions\n" + Rule + "\n❯ \n" + Rule + "\n";

    /// <summary>The confirm Claude Code shows after /model in a session with history, as the live run printed it.</summary>
    internal const string SwitchConfirm =
        "❯ /model claude-opus-5-5\n" +
        "  Your next response will be slower and use more tokens\n" +
        "  This conversation is cached for the current model. Switching to Opus 5.5 means the full history gets re-read.\n" +
        "\n" +
        "  ❯ 1. Yes, switch to Opus 5.5\n" +
        "    2. No, go back\n" +
        "\n" +
        "  Enter to confirm · Esc to cancel";
}
