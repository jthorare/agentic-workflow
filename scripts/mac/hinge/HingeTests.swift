import XCTest

/// Folds and unfolds the iPhone Duo simulator for scripts/ios-capture.sh. simctl has no verb for it; XCUIHinge (Xcode 27.1 and newer) does.
/// The outer screen goes dark when the test that folded the phone ends, so this one test keeps running: it folds to the pose that the file "pose"
/// names and answers in the file "posed" with that name once the phone's active screen has the size of the pose. It ends when its folder is gone.
final class HingeTests: XCTestCase {
    private static let longest: TimeInterval = 3600   // a capture that was killed leaves no test behind for ever

    @MainActor func testHold() throws {
        let hinge = try XCTUnwrap(XCUIDevice.shared.hinge, "this simulator has no hinge: use an iPhone Duo")
        let folder = URL(fileURLWithPath: try XCTUnwrap(ProcessInfo.processInfo.environment["AW_HINGE_DIR"]))
        let end = Date().addingTimeInterval(Self.longest)
        var held = ""
        while Date() < end, FileManager.default.fileExists(atPath: folder.path) {
            if let asked = try? String(contentsOf: folder.appendingPathComponent("pose"), encoding: .utf8).trimmingCharacters(in: .whitespacesAndNewlines), asked != held {
                hinge.angle = asked == "closed" ? 0 : .pi
                wait(for: asked)
                try asked.write(to: folder.appendingPathComponent("posed"), atomically: true, encoding: .utf8)
                held = asked
            }
            pause()
        }
    }

    @MainActor private func wait(for pose: String) {
        let width: CGFloat = pose == "closed" ? 466 : 951
        let end = Date().addingTimeInterval(20)
        while abs(XCUIScreen.main.screenshot().image.size.width - width) > 1 {
            guard Date() < end else { return XCTFail("the phone did not reach the pose \(pose)") }
            pause()
        }
    }

    private func pause() { RunLoop.current.run(until: Date().addingTimeInterval(0.2)) }
}
