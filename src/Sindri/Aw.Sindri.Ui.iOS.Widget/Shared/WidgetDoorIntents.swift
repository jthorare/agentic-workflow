import AppIntents
import Foundation

// Compiled into the app and into the widget. With openAppWhenRun iOS opens the app and runs the intent there, which it can only do when the app
// has the intent too.

enum WidgetGroup {
    // "group.<the app's bundle id>". The widget's own id is the app's with ".widget" behind it.
    static var id: String {
        let bundle = Bundle.main.bundleIdentifier ?? ""
        return "group." + (Bundle.main.bundleURL.pathExtension == "appex" ? String(bundle.dropLast(".widget".count)) : bundle)
    }

    static var defaults: UserDefaults? { UserDefaults(suiteName: id) }
}

// What the app reads in WidgetDoor.cs. A computer's id, one door of this list, a deadline and a nonce: no text a person or an agent wrote.
struct WidgetDoor: Encodable {
    enum Place: String, Encodable, CaseIterable {
        case needsYou = "needs-you", mate, reviews, boards, refresh
    }

    static let key = "widget.door"
    static let left = Notification.Name("SindriWidgetDoor")

    let computerId: String
    let door: Place
    let expiresAt: Date
    let nonce: UUID

    init(_ door: Place, _ computerId: String, now: Date = .now) {
        (self.computerId, self.door, nonce) = (String(computerId.prefix(128)), door, UUID())
        expiresAt = now.addingTimeInterval(4 * 60)
    }

    func encoded() throws -> Data {
        let encoder = JSONEncoder()
        encoder.dateEncodingStrategy = .iso8601
        return try encoder.encode(self)
    }

    @MainActor func leave(in defaults: UserDefaults? = WidgetGroup.defaults) throws {
        defaults?.set(try encoded(), forKey: Self.key)
        // The app may be in front already, and then nothing else tells it.
        NotificationCenter.default.post(name: Self.left, object: nil)
    }
}

struct OpenNeedsYouIntent: AppIntent {
    static let title: LocalizedStringResource = "Open Needs You"
    static let authenticationPolicy: IntentAuthenticationPolicy = .requiresAuthentication
    static let openAppWhenRun = true
    static let isDiscoverable = false
    @Parameter(title: "Computer") var computerId: String

    init() {}
    init(computerId: String) { self.computerId = computerId }

    @MainActor func perform() async throws -> some IntentResult {
        try WidgetDoor(.needsYou, computerId).leave()
        return .result()
    }
}

struct AskMateIntent: AppIntent {
    static let title: LocalizedStringResource = "Ask Mate"
    static let authenticationPolicy: IntentAuthenticationPolicy = .requiresAuthentication
    static let openAppWhenRun = true
    static let isDiscoverable = false
    @Parameter(title: "Computer") var computerId: String

    init() {}
    init(computerId: String) { self.computerId = computerId }

    @MainActor func perform() async throws -> some IntentResult {
        try WidgetDoor(.mate, computerId).leave()
        return .result()
    }
}

struct OpenReviewsIntent: AppIntent {
    static let title: LocalizedStringResource = "Open Reviews"
    static let authenticationPolicy: IntentAuthenticationPolicy = .requiresAuthentication
    static let openAppWhenRun = true
    static let isDiscoverable = false
    @Parameter(title: "Computer") var computerId: String

    init() {}
    init(computerId: String) { self.computerId = computerId }

    @MainActor func perform() async throws -> some IntentResult {
        try WidgetDoor(.reviews, computerId).leave()
        return .result()
    }
}

struct OpenBoardsIntent: AppIntent {
    static let title: LocalizedStringResource = "Open Boards"
    static let authenticationPolicy: IntentAuthenticationPolicy = .requiresAuthentication
    static let openAppWhenRun = true
    static let isDiscoverable = false
    @Parameter(title: "Computer") var computerId: String

    init() {}
    init(computerId: String) { self.computerId = computerId }

    @MainActor func perform() async throws -> some IntentResult {
        try WidgetDoor(.boards, computerId).leave()
        return .result()
    }
}

struct RefreshWidgetIntent: AppIntent {
    static let title: LocalizedStringResource = "Refresh Sindri's widgets"
    static let authenticationPolicy: IntentAuthenticationPolicy = .requiresAuthentication
    static let openAppWhenRun = true
    static let isDiscoverable = false

    init() {}

    @MainActor func perform() async throws -> some IntentResult {
        try WidgetDoor(.refresh, "__all__").leave()
        return .result()
    }
}
