import Foundation

// Exercise the same registration function, unmanaged allocation and serialized
// invocation as the iOS app, with no Keychain, network or simulator dependency.
@main
enum BridgeTests {
    nonisolated(unsafe) static var calls = 0
    nonisolated(unsafe) static var freed = 0

    static func main() async throws {
        let read = Request(intent: "CheckNeedsYou", computerId: "studio")
        await expectFailure(read)
        installCallbacks()
        let answer = try await SindriBridge.call(read)
        precondition(answer.spoken == "Check café" && answer.requiresForeground == true && answer.targetTab == "mate")
        await expectFailure(Request(intent: "Oversize", computerId: "studio"))
        await expectFailure(Request(intent: "Malformed", computerId: "studio"))
        await expectFailure(Request(intent: "TellMate", text: String(repeating: "é", count: 32768)))
        precondition(calls == 3 && freed == 3)
        print("Native bridge passed: UTF-8, registration, bounds, malformed reply and release")
    }

    nonisolated static func installCallbacks() {
        register({ input, length, count in
            BridgeTests.calls += 1
            let json = String(decoding: UnsafeBufferPointer(start: input, count: Int(length)), as: UTF8.self)
            precondition(json.contains("\"computerId\":\"studio\""))
            let result = Array(#"{"ok":true,"spoken":"Check café","requiresForeground":true,"targetTab":"mate"}"#.utf8)
            let bytes = UnsafeMutablePointer<UInt8>.allocate(capacity: result.count)
            result.withUnsafeBufferPointer { bytes.initialize(from: $0.baseAddress!, count: result.count) }
            count.pointee = json.contains("Oversize") ? 65537 : json.contains("Malformed") ? 1 : Int32(result.count)
            return bytes
        }, { pointer in
            pointer.deallocate()
            BridgeTests.freed += 1
        })
    }

    static func expectFailure(_ request: Request) async {
        do {
            _ = try await SindriBridge.call(request)
            fatalError("Expected request to fail")
        } catch {}
    }
}
