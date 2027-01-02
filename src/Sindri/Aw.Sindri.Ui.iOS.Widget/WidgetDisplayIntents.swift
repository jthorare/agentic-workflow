import AppIntents

// These run inside the widget and change only what it shows. iOS draws the widget again when they end.

struct CycleComputerIntent: AppIntent {
    static let title: LocalizedStringResource = "Show the next computer"
    static let isDiscoverable = false

    init() {}

    func perform() async throws -> some IntentResult {
        let defaults = WidgetGroup.defaults
        if let next = WidgetSnapshot.load()?.after(defaults?.string(forKey: WidgetChoice.computerKey)) {
            defaults?.set(next.computerId, forKey: WidgetChoice.computerKey)
        }
        return .result()
    }
}

struct SwitchWidgetViewIntent: AppIntent {
    static let title: LocalizedStringResource = "Show another list"
    static let isDiscoverable = false
    @Parameter(title: "List") var list: String

    init() {}
    init(_ list: WidgetList) { self.list = list.rawValue }

    func perform() async throws -> some IntentResult {
        if let chosen = WidgetList(rawValue: list) {
            WidgetGroup.defaults?.set(chosen.rawValue, forKey: WidgetChoice.listKey)
        }
        return .result()
    }
}
