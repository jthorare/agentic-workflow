namespace Aw.Sindri.Core.Graph.Templates;

/// <summary>
/// The 'board-auto-fill' starter: every 5 minutes counts busy cards on a board and moves the oldest non-hands-off Backlog card forward when busy count is below target concurrency.
/// Uses default board column names so it validates and runs out of the box once the board ID is filled in; busy columns, target column and concurrency cap are editable per board.
/// </summary>
internal static class BoardAutoFill
{
    internal const string Name = "board-auto-fill";

    internal const string Description =
        "Every 5 minutes, count busy cards on a board and move the oldest waiting Backlog card forward when there is room, skipping hands-off cards. "
        + "Before you turn it on, put your board ID in place of REPLACE_BOARD_ID in 'busy' and 'backlog', and adjust the busy columns, target column and concurrency cap.";

    internal const string Json =
        """{"version":1,"name":"Auto-fill a board","concurrency":"one-per-workflow","nodes":[ """
        + """{"id":"tick","type":"schedule","title":"Every 5 minutes","config":{"cron":"*/5 * * * *","timezone":"@machine-timezone@"}}, """
        + """{"id":"busy","type":"board_list_cards","title":"Count busy cards","config":{"board":"REPLACE_BOARD_ID","columns":["In Progress"]}}, """
        + """{"id":"backlog","type":"board_list_cards","title":"Find next Backlog card","config":{"board":"REPLACE_BOARD_ID","column":"Backlog"}}, """
        + """{"id":"room","type":"condition","title":"Room for another card?","config":{"when":"busy.count < 3 and exists(backlog.firstCardId)"}}, """
        + """{"id":"move","type":"board_card_move","title":"Move next card forward","config":{"cardId":"{{backlog.firstCardId}}","column":"In Progress"}} """
        + """],"edges":[ {"from":"tick","to":"busy"}, {"from":"busy","to":"backlog"}, {"from":"backlog","to":"room"}, {"from":"room","output":"true","to":"move"} ]}""";
}
