import Foundation
#if canImport(UIKit)
import UIKit
import OSLog
#endif

public typealias Invoke = @convention(c) (UnsafePointer<UInt8>, Int32, UnsafeMutablePointer<Int32>) -> UnsafeMutablePointer<UInt8>?
public typealias Release = @convention(c) (UnsafeMutablePointer<UInt8>) -> Void

@_cdecl("sindri_intents_register")
public func register(_ invoke: @escaping Invoke, _ release: @escaping Release) {
    SindriBridge.install(invoke, release)
}

struct Request: Encodable, Sendable {
    let intent: String
    var computerId: String?
    var text: String?
    var rowId: String?
    var board: String?
    var title: String?
    var handsOff: Bool?
    var tab: String?
    var targetId: String?
}

struct Reply: Decodable, Sendable {
    struct Item: Decodable, Sendable {
        let id: String
        let title: String
    }
    let ok: Bool
    let spoken: String
    let requiresForeground: Bool?
    let computerId: String?
    let targetTab: String?
    let targetId: String?
    let items: [Item]?
}

struct IntentFailure: LocalizedError {
    var errorDescription: String?
    init(_ message: String = "Open Sindri and try again.") { errorDescription = message }
}

enum SindriBridge {
    private static let queue = DispatchQueue(label: "Sindri.AppIntents", qos: .userInitiated)
    // Only the serial queue reads or replaces the pair, including during startup.
    private nonisolated(unsafe) static var callbacks: (Invoke, Release)?
    private static let limit = 64 * 1024

    static func install(_ invoke: @escaping Invoke, _ release: @escaping Release) {
        queue.sync { callbacks = (invoke, release) }
    }

    @MainActor private static func requireUnlocked() throws {
        #if canImport(UIKit)
        guard UIApplication.shared.isProtectedDataAvailable else { throw IntentFailure("Unlock your phone first.") }
        #endif
    }

    static func call(_ request: Request) async throws -> Reply {
        try await requireUnlocked()
        let data = try JSONEncoder().encode(request)
        guard data.count <= limit else { throw IntentFailure("Try a shorter message.") }
        #if canImport(UIKit)
        let started = ContinuousClock.now
        defer {
            let log = Logger(subsystem: (Bundle.main.bundleIdentifier ?? "Sindri") + ".intents", category: "siri")
            let elapsed = started.duration(to: .now)
            log.info("\(request.intent, privacy: .public) took \(elapsed.description, privacy: .public)")
        }
        #endif
        let reply: Reply = try await withCheckedThrowingContinuation { continuation in
            queue.async {
                continuation.resume(with: Result { try invoke(data) })
            }
        }
        try await requireUnlocked()
        guard reply.ok else { throw IntentFailure(reply.spoken) }
        return reply
    }

    private static func invoke(_ data: Data) throws -> Reply {
        guard let (invoke, release) = callbacks else { throw IntentFailure() }
        var length: Int32 = 0
        let bytes = data.withUnsafeBytes { raw in
            invoke(raw.bindMemory(to: UInt8.self).baseAddress!, Int32(data.count), &length)
        }
        guard let bytes else { throw IntentFailure() }
        defer { release(bytes) }
        guard length > 0, length <= limit else { throw IntentFailure() }
        return try JSONDecoder().decode(Reply.self, from: Data(bytes: bytes, count: Int(length)))
    }
}
