import Foundation

// The file the app writes (WidgetSnapshot.cs). Nothing in it is a credential.
struct WidgetSnapshot: Decodable {
    static let allComputers = "__all__"
    static let maxBytes = 64 * 1024
    static let staleAfter: TimeInterval = 15 * 60

    struct Item: Decodable {
        let id: String
        let title: String
        var subtitle: String?
        var urgency: String?
        var highRisk: Bool?
        var computerId: String?
        var computerName: String?
    }

    struct Computer: Decodable {
        let computerId: String
        let computerName: String
        let needsYouCount: Int
        let reviewsWaitingCount: Int
        let activeBoardsCount: Int
        let needsYou: [Item]
        let reviews: [Item]
        let boards: [Item]
        let isOnline: Bool
        var asOf: Date?

        var isAll: Bool { computerId == WidgetSnapshot.allComputers }
        var shownName: String { isAll ? "All computers" : computerName }

        func items(_ list: WidgetList) -> [Item] {
            switch list {
            case .needsYou: needsYou
            case .reviews: reviews
            case .boards: boards
            }
        }

        func count(_ list: WidgetList) -> Int {
            switch list {
            case .needsYou: needsYouCount
            case .reviews: reviewsWaitingCount
            case .boards: activeBoardsCount
            }
        }
    }

    let schemaVersion: Int
    let asOf: Date
    let allComputers: Computer
    let computers: [Computer]

    // With one computer, "All computers" says the same thing twice.
    var choices: [Computer] { computers.count > 1 ? [allComputers] + computers : computers }

    // A computer that was removed is no longer in the file, so a kept choice of it falls back by itself.
    func chosen(_ id: String?) -> Computer? { choices.first { $0.computerId == id } ?? choices.first }

    func after(_ id: String?) -> Computer? {
        guard let now = chosen(id), let index = choices.firstIndex(where: { $0.computerId == now.computerId }) else { return nil }
        return choices[(index + 1) % choices.count]
    }

    static func decode(_ data: Data) -> WidgetSnapshot? {
        guard data.count <= maxBytes else { return nil }
        let decoder = JSONDecoder()
        decoder.dateDecodingStrategy = .custom { decoder in
            let text = try decoder.singleValueContainer().decode(String.self)
            // .NET writes 7 digits of a second, and Foundation's reader takes 3.
            let whole = text.replacingOccurrences(of: #"\.\d+"#, with: "", options: .regularExpression)
            guard let date = ISO8601DateFormatter().date(from: whole) else {
                throw DecodingError.dataCorrupted(.init(codingPath: decoder.codingPath, debugDescription: "not a date"))
            }
            return date
        }
        guard let read = try? decoder.decode(WidgetSnapshot.self, from: data), read.schemaVersion == 1 else { return nil }
        return read
    }

    static func load() -> WidgetSnapshot? {
        guard let folder = FileManager.default.containerURL(forSecurityApplicationGroupIdentifier: WidgetGroup.id),
              let file = try? FileHandle(forReadingFrom: folder.appendingPathComponent("widget-snapshot.json")) else { return nil }
        defer { try? file.close() }
        guard let data = try? file.read(upToCount: maxBytes + 1) else { return nil }
        return decode(data)
    }
}

enum WidgetList: String, CaseIterable {
    case needsYou = "needs-you", reviews, boards

    var title: String {
        switch self {
        case .needsYou: "Needs You"
        case .reviews: "Reviews"
        case .boards: "Boards"
        }
    }

    var symbol: String {
        switch self {
        case .needsYou: "tray.full"
        case .reviews: "checklist"
        case .boards: "rectangle.split.3x1"
        }
    }

    var nothing: String {
        switch self {
        case .needsYou: "Nothing needs you"
        case .reviews: "No reviews wait for you"
        case .boards: "No boards"
        }
    }
}

// What the person chose in the widget. Every widget shows the same choice.
struct WidgetChoice {
    static let computerKey = "widget.selectedComputerId"
    static let listKey = "widget.selectedView"
    var computer: String?
    var list: WidgetList

    static func load(_ defaults: UserDefaults? = WidgetGroup.defaults) -> WidgetChoice {
        WidgetChoice(computer: defaults?.string(forKey: computerKey),
                     list: defaults?.string(forKey: listKey).flatMap(WidgetList.init) ?? .needsYou)
    }
}
