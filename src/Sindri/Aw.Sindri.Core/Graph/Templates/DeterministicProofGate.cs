namespace Aw.Sindri.Core.Graph.Templates;

/// <summary>The workflow of a proof column: the board's own command proves the pull request's head, and only a result that needs eyes asks the owner. No step calls a model.</summary>
internal static class DeterministicProofGate
{
    internal const string Name = "deterministic-proof-gate";

    internal const string Title = "Deterministic proof gate";

    internal const string Description =
        "Proves a board card without a model: runs the proof command you set on the board (sindri board settings <board> --proof-runner-cmd ...) "
            + "on a clean checkout of the pull request's head, and asks you only when the result needs a look. Bind it to a column.";

    internal const string Json =
        """{"version":1,"name":"Deterministic proof gate","nodes":[ {"id":"start","type":"manual","title":"A card enters the column","config":{}}, {"id":"read_card","type":"board_card","title":"Read the card","config":{"cardId":"{{trigger.payload.cardId}}"}}, {"id":"pin_head","type":"pr_head","title":"Pin the pull request's head","config":{"pull":"{{read_card.primaryPr}}"}}, {"id":"prove","type":"proof_evaluate","title":"Run the board's proof command","config":{"cardId":"{{read_card.cardId}}","head":"{{pin_head.head}}","run":true}}, {"id":"ask_subjective","type":"ask_owner","title":"Does it look right?","config":{"question":"The proof passed at {{pin_head.head}}. Does the result of {{read_card.cardId}} look right to you?","choices":["approve","reject"],"humanOnly":true,"observed":"{{prove.headline}}: {{prove.before}} -> {{prove.after}}","timeout":"24h","default":"reject"}}, {"id":"approved","type":"condition","title":"Did you approve it?","config":{"when":"ask_subjective.answer == \"approve\""}}, {"id":"proven","type":"run_outcome","title":"Proven","config":{"kind":"done","text":"Proven at {{pin_head.head}}: {{prove.headline}}."}}, {"id":"looked_at","type":"run_outcome","title":"Proven and approved","config":{"kind":"done","text":"Proven at {{pin_head.head}} and approved.","by":"{{ask_subjective.answeredBy}}"}}, {"id":"rejected","type":"run_outcome","title":"Not approved","config":{"kind":"stopped","text":"The proof passed at {{pin_head.head}}, and the result was not approved."}}, {"id":"unproven","type":"run_outcome","title":"Not proven","config":{"kind":"stopped","text":"Not proven at {{pin_head.head}}: {{prove.reason}}"}} ],"edges":[ {"from":"start","to":"read_card"}, {"from":"read_card","to":"pin_head"}, {"from":"pin_head","to":"prove"}, {"from":"prove","output":"proven","to":"proven"}, {"from":"prove","output":"needs_subjective","to":"ask_subjective"}, {"from":"prove","output":"unproven","to":"unproven"}, {"from":"ask_subjective","output":"answered","to":"approved"}, {"from":"ask_subjective","output":"timeout","to":"rejected"}, {"from":"approved","output":"true","to":"looked_at"}, {"from":"approved","output":"false","to":"rejected"} ]}""";
}
