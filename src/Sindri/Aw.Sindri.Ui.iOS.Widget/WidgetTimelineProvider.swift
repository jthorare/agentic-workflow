import WidgetKit

struct SindriEntry: TimelineEntry {
    let date: Date
    let computer: WidgetSnapshot.Computer?
    var list = WidgetList.needsYou
    var canCycle = false
    var readAt: Date?
    var isSample = false

    var isStale: Bool { readAt.map { date.timeIntervalSince($0) > WidgetSnapshot.staleAfter } ?? false }

    init(date: Date, snapshot: WidgetSnapshot?, choice: WidgetChoice) {
        self.date = date
        computer = snapshot?.chosen(choice.computer)
        list = choice.list
        canCycle = (snapshot?.choices.count ?? 0) > 1
        readAt = computer?.asOf ?? snapshot?.asOf
    }

    // The gallery and the first frame: made-up work, drawn as grey bars by iOS where it is a placeholder.
    static func sample(_ date: Date = .now) -> SindriEntry {
        let waits = ["Fix the login timeout", "Push the release branch?", "Choose a name for the board", "Delete the old table?"].enumerated().map {
            WidgetSnapshot.Item(id: "\($0.offset)", title: $0.element, subtitle: "demo", urgency: $0.offset == 0 ? "pulse" : "calm", highRisk: false)
        }
        let computer = WidgetSnapshot.Computer(computerId: "sample", computerName: "studio-mac", needsYouCount: 4, reviewsWaitingCount: 2, activeBoardsCount: 3,
                                               needsYou: waits, reviews: [], boards: [], isOnline: true, asOf: date)
        var entry = SindriEntry(date: date, snapshot: WidgetSnapshot(schemaVersion: 1, asOf: date, allComputers: computer, computers: [computer]),
                                choice: WidgetChoice(computer: nil, list: .needsYou))
        entry.isSample = true
        return entry
    }
}

struct SindriTimeline: TimelineProvider {
    func placeholder(in context: Context) -> SindriEntry { .sample() }

    func getSnapshot(in context: Context, completion: @escaping (SindriEntry) -> Void) {
        completion(context.isPreview ? .sample() : SindriEntry(date: .now, snapshot: .load(), choice: .load()))
    }

    func getTimeline(in context: Context, completion: @escaping (Timeline<SindriEntry>) -> Void) {
        let snapshot = WidgetSnapshot.load(), choice = WidgetChoice.load()
        completion(Timeline(entries: Self.entries(snapshot, choice, now: .now), policy: .after(.now.addingTimeInterval(WidgetSnapshot.staleAfter))))
    }

    // The second entry is the moment the rows become old, so the widget says so without being asked again.
    static func entries(_ snapshot: WidgetSnapshot?, _ choice: WidgetChoice, now: Date) -> [SindriEntry] {
        let first = SindriEntry(date: now, snapshot: snapshot, choice: choice)
        guard let readAt = first.readAt, !first.isStale else { return [first] }
        return [first, SindriEntry(date: readAt.addingTimeInterval(WidgetSnapshot.staleAfter + 1), snapshot: snapshot, choice: choice)]
    }
}
