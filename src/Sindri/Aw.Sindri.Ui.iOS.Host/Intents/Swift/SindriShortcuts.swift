import AppIntents

struct SindriShortcuts: AppShortcutsProvider {
    static var appShortcuts: [AppShortcut] {
        AppShortcut(intent: TellMateIntent(), phrases: ["Tell Mate in \(.applicationName)"],
                    shortTitle: "Tell Mate", systemImageName: "message")
        AppShortcut(intent: CheckNeedsYouIntent(), phrases: ["What needs me in \(.applicationName)"],
                    shortTitle: "Check Needs You", systemImageName: "tray")
        AppShortcut(intent: CheckReviewsIntent(), phrases: ["Check reviews in \(.applicationName)"],
                    shortTitle: "Check Reviews", systemImageName: "checklist")
        AppShortcut(intent: CheckBoardStatusIntent(), phrases: ["Check boards in \(.applicationName)"],
                    shortTitle: "Check Boards", systemImageName: "rectangle.split.3x1")
        AppShortcut(intent: AddBoardCardIntent(), phrases: ["Add a card in \(.applicationName)"],
                    shortTitle: "Add Card", systemImageName: "plus.rectangle")
        AppShortcut(intent: StartAgentIntent(), phrases: ["Start an agent in \(.applicationName)"],
                    shortTitle: "Start Agent", systemImageName: "play.circle")
    }
}
