import SwiftUI
import UIKit
import WidgetKit

// Runs inside a booted simulator (simctl spawn) with the widget's own sources: what it reads, what its buttons write, and whether each face fits
// the frame iOS gives it. With a folder as its argument it also leaves a picture of every face there.
@main
@MainActor
enum WidgetTests {
    // The content frame of each family on the iPhone Duo and on the smallest phone iOS 17 runs on, with the widget's margins taken off.
    static let frames: [(WidgetFamily, CGSize, String)] = [
        (.systemSmall, CGSize(width: 123, height: 123), "small"), (.systemMedium, CGSize(width: 297, height: 123), "medium"),
        (.systemMedium, CGSize(width: 332, height: 137), "medium-tall"), (.systemLarge, CGSize(width: 297, height: 313), "large"),
        (.accessoryCircular, CGSize(width: 72, height: 72), "circular"), (.accessoryRectangular, CGSize(width: 157, height: 72), "rectangular"),
    ]

    static func main() throws {
        let snapshot = reads()
        doors()
        choices(snapshot)
        timelines(snapshot)
        faces(snapshot, folder: CommandLine.arguments.dropFirst().first)
        print("Widget passed: file, doors, choices, timelines and \(frames.count) frames")
    }

    // Written by Sindri's own WidgetSnapshotCodec in the C# tests: seven digits of a second, and nulls.
    static let file = #"""
    {"schemaVersion":1,"asOf":"2026-01-01T00:20:00.1234567Z","allComputers":{"computerId":"__all__","computerName":"All Computers (Urgent)","needsYouCount":7,"reviewsWaitingCount":2,
    "activeBoardsCount":3,"needsYou":[{"id":"a","title":"Delete the old table in the production database?","subtitle":null,"urgency":"pulse","highRisk":true,"computerId":"studio","computerName":"studio-mac"},
    {"id":"b","title":"Push the release branch?","urgency":"calm","highRisk":false,"computerId":"work","computerName":"work laptop"},
    {"id":"c","title":"Name the board","highRisk":false,"computerId":"work","computerName":"work laptop"},{"id":"d","title":"Choose a login","highRisk":false,"computerId":"work"},
    {"id":"e","title":"Merge the docs","highRisk":false,"computerId":"work"}],"reviews":[],"boards":[],"isOnline":true,"asOf":"2026-01-01T00:00:00.0000000Z"},
    "computers":[{"computerId":"studio","computerName":"studio-mac","needsYouCount":1,"reviewsWaitingCount":2,"activeBoardsCount":3,"needsYou":[{"id":"a","title":"Delete the old table?","highRisk":true}],
    "reviews":[{"id":"demo/app#42","title":"Fix cache race","subtitle":"demo/app","highRisk":false}],"boards":[],"isOnline":false,"asOf":"2026-01-01T00:20:00Z"},
    {"computerId":"work","computerName":"work laptop","needsYouCount":6,"reviewsWaitingCount":0,"activeBoardsCount":0,"needsYou":[],"reviews":[],"boards":[],"isOnline":true}]}
    """#

    static func reads() -> WidgetSnapshot {
        guard let snapshot = WidgetSnapshot.decode(Data(file.utf8)) else { fatalError("The file was not read") }
        precondition(snapshot.asOf == Date(timeIntervalSince1970: 1_767_226_800))
        precondition(snapshot.allComputers.needsYou.count == 5 && !snapshot.computers[0].isOnline)
        precondition(WidgetSnapshot.decode(Data(file.utf8) + Data(repeating: 32, count: WidgetSnapshot.maxBytes)) == nil, "over the cap")
        precondition(WidgetSnapshot.decode(Data("{}".utf8)) == nil && WidgetSnapshot.decode(Data()) == nil)
        precondition(WidgetSnapshot.decode(Data(file.replacingOccurrences(of: #""schemaVersion":1"#, with: #""schemaVersion":2"#).utf8)) == nil)
        return snapshot
    }

    static func doors() {
        let defaults = UserDefaults(suiteName: "WidgetTests")!
        for place in WidgetDoor.Place.allCases {
            try! WidgetDoor(place, String(repeating: "x", count: 500)).leave(in: defaults)
            let left = try! JSONSerialization.jsonObject(with: defaults.data(forKey: WidgetDoor.key)!) as! [String: String]
            precondition(Set(left.keys) == ["computerId", "door", "expiresAt", "nonce"] && left["door"] == place.rawValue && left["computerId"]!.count == 128)
            let expires = ISO8601DateFormatter().date(from: left["expiresAt"]!)!
            precondition(UUID(uuidString: left["nonce"]!) != nil && expires > .now && expires < .now.addingTimeInterval(5 * 60))
        }
        defaults.removePersistentDomain(forName: "WidgetTests")
        precondition(OpenNeedsYouIntent.openAppWhenRun && AskMateIntent.openAppWhenRun && OpenReviewsIntent.openAppWhenRun && OpenBoardsIntent.openAppWhenRun && RefreshWidgetIntent.openAppWhenRun)
        precondition(!CycleComputerIntent.openAppWhenRun && !SwitchWidgetViewIntent.openAppWhenRun)
    }

    static func choices(_ snapshot: WidgetSnapshot) {
        precondition(snapshot.chosen(nil)?.isAll == true && snapshot.chosen("removed")?.isAll == true)
        precondition(snapshot.after(nil)?.computerId == "studio" && snapshot.after("studio")?.computerId == "work" && snapshot.after("work")?.isAll == true)
        let one = WidgetSnapshot(schemaVersion: 1, asOf: .now, allComputers: snapshot.allComputers, computers: [snapshot.computers[1]])
        precondition(one.chosen(WidgetSnapshot.allComputers)?.computerId == "work" && one.after("work")?.computerId == "work")
        let defaults = UserDefaults(suiteName: "WidgetTests")!
        defaults.set("settings", forKey: WidgetChoice.listKey)
        precondition(WidgetChoice.load(defaults).list == .needsYou)
        defaults.removePersistentDomain(forName: "WidgetTests")
    }

    static func timelines(_ snapshot: WidgetSnapshot) {
        let choice = WidgetChoice(computer: "studio", list: .needsYou), read = Date(timeIntervalSince1970: 1_767_226_800)
        let fresh = SindriTimeline.entries(snapshot, choice, now: read.addingTimeInterval(60))
        precondition(fresh.map(\.isStale) == [false, true], "a second entry says when the rows become old")
        precondition(SindriTimeline.entries(snapshot, choice, now: read.addingTimeInterval(3600)).map(\.isStale) == [true])
        precondition(SindriTimeline.entries(nil, choice, now: read).first?.computer == nil)
    }

    static func faces(_ snapshot: WidgetSnapshot, folder: String?) {
        let now = Date(timeIntervalSince1970: 1_767_226_860)
        let entries: [(String, SindriEntry)] = [
            ("all", SindriEntry(date: now, snapshot: snapshot, choice: .init(computer: nil, list: .needsYou))),
            ("offline", SindriEntry(date: now, snapshot: snapshot, choice: .init(computer: "studio", list: .reviews))),
            ("quiet", SindriEntry(date: now, snapshot: snapshot, choice: .init(computer: "work", list: .boards))),
            ("none", SindriEntry(date: now, snapshot: nil, choice: .init(computer: nil, list: .needsYou))), ("sample", .sample(now)),
        ]
        for (family, size, name) in frames {
            for (state, entry) in entries {
                // .accessibility1 is about 1.6 times the normal body text, just over the 1.5 the app is held to.
                for (text, type) in [("1x", DynamicTypeSize.large), ("1.5x", .accessibility1)] {
                    let needs = UIHostingController(rootView: WidgetFace(entry: entry, family: family).dynamicTypeSize(type)).sizeThatFits(in: size)
                    precondition(needs.width <= size.width + 0.5 && needs.height <= size.height + 0.5, "\(name) \(state) \(text) needs \(needs) and has \(size)")
                    for (look, scheme) in [("light", ColorScheme.light), ("dark", .dark)] where folder != nil {
                        let locked = state == "all" && family != .accessoryCircular
                        draw(face(entry, family, size, type, scheme), to: "\(folder!)/\(name)-\(state)-\(text)-\(look).png")
                        if locked { draw(face(entry, family, size, type, scheme).redacted(reason: .privacy), to: "\(folder!)/\(name)-locked-\(text)-\(look).png") }
                    }
                }
            }
        }
    }

    static func face(_ entry: SindriEntry, _ family: WidgetFamily, _ size: CGSize, _ type: DynamicTypeSize, _ scheme: ColorScheme) -> some View {
        WidgetFace(entry: entry, family: family).frame(width: size.width, height: size.height).padding(16)
            .background(scheme == .dark ? Color(white: 0.11) : .white).dynamicTypeSize(type).environment(\.colorScheme, scheme)
    }

    static func draw(_ view: some View, to path: String) {
        let renderer = ImageRenderer(content: view)
        renderer.scale = 2
        guard let png = renderer.uiImage?.pngData() else { fatalError("\(path) was not drawn") }
        try! png.write(to: URL(fileURLWithPath: path))
    }
}
