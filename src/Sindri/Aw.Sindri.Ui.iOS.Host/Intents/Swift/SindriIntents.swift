import AppIntents

private extension AppIntent {
    func confirm(_ prompt: IntentDialog) async throws {
        if #available(iOS 18, *) {
            try await requestConfirmation(dialog: prompt)
        } else {
            try await requestConfirmation(result: .result(dialog: prompt))
        }
    }
}

// Only ask to open the app after the server has classified a write. A cancelled
// continuation must never leave a navigation request for the next app launch.
private extension ForegroundContinuableIntent {
    func send(_ request: Request) async throws -> IntentDialog {
        let reply = try await SindriBridge.call(request)
        if reply.requiresForeground == true {
            try await requestToContinueInForeground("\(reply.spoken)")
            _ = try await SindriBridge.call(Request(intent: "OpenSindri", computerId: reply.computerId,
                                                    tab: reply.targetTab, targetId: reply.targetId))
        }
        return "\(reply.spoken)"
    }
}

struct TellMateIntent: ForegroundContinuableIntent {
    static let title: LocalizedStringResource = "Tell Mate"
    static let authenticationPolicy: IntentAuthenticationPolicy = .requiresLocalDeviceAuthentication
    @Parameter(title: "Computer") var computer: ComputerEntity?
    @Parameter(title: "Message") var message: String

    func perform() async throws -> some IntentResult & ProvidesDialog {
        try await confirm("Send “\(message)” to Mate?")
        return .result(dialog: try await send(Request(intent: "TellMate", computerId: computer?.id, text: message)))
    }
}

struct CheckNeedsYouIntent: AppIntent {
    static let title: LocalizedStringResource = "Check Needs You"
    static let authenticationPolicy: IntentAuthenticationPolicy = .requiresLocalDeviceAuthentication
    @Parameter(title: "Computer") var computer: ComputerEntity?

    func perform() async throws -> some IntentResult & ProvidesDialog {
        let reply = try await SindriBridge.call(Request(intent: "CheckNeedsYou", computerId: computer?.id))
        return .result(dialog: "\(reply.spoken)")
    }
}

struct AnswerNeedsYouIntent: ForegroundContinuableIntent {
    static let title: LocalizedStringResource = "Answer Needs You"
    static let authenticationPolicy: IntentAuthenticationPolicy = .requiresLocalDeviceAuthentication
    @Parameter(title: "Computer") var computer: ComputerEntity?
    @Parameter(title: "Answer") var answer: String

    func perform() async throws -> some IntentResult & ProvidesDialog {
        let inbox = try await SindriBridge.call(Request(intent: "CheckNeedsYou", computerId: computer?.id))
        guard let items = inbox.items, let first = items.first else { return .result(dialog: "\(inbox.spoken)") }
        let item: Reply.Item
        if items.count > 1 {
            let options = items.enumerated().map { "\($0.offset + 1). \($0.element.title)" }
            let selection = try await $answer.requestDisambiguation(among: options, dialog: "Which item?")
            guard let index = options.firstIndex(of: selection) else { throw IntentFailure() }
            item = items[index]
        } else {
            item = first
        }
        try await confirm("Reply “\(answer)” to “\(item.title)”?")
        return .result(dialog: try await send(Request(intent: "AnswerNeedsYou", computerId: inbox.computerId,
                                                       text: answer, rowId: item.id)))
    }
}

struct CheckReviewsIntent: AppIntent {
    static let title: LocalizedStringResource = "Check Reviews"
    static let authenticationPolicy: IntentAuthenticationPolicy = .requiresLocalDeviceAuthentication
    @Parameter(title: "Computer") var computer: ComputerEntity?

    func perform() async throws -> some IntentResult & ProvidesDialog {
        let reply = try await SindriBridge.call(Request(intent: "CheckReviews", computerId: computer?.id))
        return .result(dialog: "\(reply.spoken)")
    }
}

struct CheckBoardStatusIntent: AppIntent {
    static let title: LocalizedStringResource = "Check Board Status"
    static let authenticationPolicy: IntentAuthenticationPolicy = .requiresLocalDeviceAuthentication
    @Parameter(title: "Computer") var computer: ComputerEntity?
    @Parameter(title: "Board") var board: BoardEntity?

    func perform() async throws -> some IntentResult & ProvidesDialog {
        let target = try board?.target(computer) ?? computer?.id
        let reply = try await SindriBridge.call(Request(intent: "CheckBoardStatus", computerId: target, board: board?.boardId))
        return .result(dialog: "\(reply.spoken)")
    }
}

struct AddBoardCardIntent: ForegroundContinuableIntent {
    static let title: LocalizedStringResource = "Add Board Card"
    static let authenticationPolicy: IntentAuthenticationPolicy = .requiresLocalDeviceAuthentication
    @Parameter(title: "Computer") var computer: ComputerEntity?
    @Parameter(title: "Board") var board: BoardEntity
    @Parameter(title: "Card title") var cardTitle: String

    func perform() async throws -> some IntentResult & ProvidesDialog {
        let target = try board.target(computer)
        try await confirm("Add “\(cardTitle)” to \(board.name)?")
        // Asking for a normal card forces the dispatcher to foreground any board with automation.
        return .result(dialog: try await send(Request(intent: "AddBoardCard", computerId: target,
                                                       board: board.boardId, title: cardTitle, handsOff: false)))
    }
}

struct StartAgentIntent: AppIntent {
    static let title: LocalizedStringResource = "Start Agent"
    static let authenticationPolicy: IntentAuthenticationPolicy = .requiresLocalDeviceAuthentication
    static let openAppWhenRun = true
    @Parameter(title: "Computer") var computer: ComputerEntity?

    func perform() async throws -> some IntentResult & ProvidesDialog {
        try await confirm("Open Sindri to start an agent?")
        let reply = try await SindriBridge.call(Request(intent: "StartAgent", computerId: computer?.id))
        return .result(dialog: "\(reply.spoken)")
    }
}

struct OpenSindriIntent: AppIntent {
    static let title: LocalizedStringResource = "Open Sindri"
    static let authenticationPolicy: IntentAuthenticationPolicy = .requiresLocalDeviceAuthentication
    static let openAppWhenRun = true
    @Parameter(title: "Computer") var computer: ComputerEntity?

    func perform() async throws -> some IntentResult & ProvidesDialog {
        let reply = try await SindriBridge.call(Request(intent: "OpenSindri", computerId: computer?.id))
        return .result(dialog: "\(reply.spoken)")
    }
}
