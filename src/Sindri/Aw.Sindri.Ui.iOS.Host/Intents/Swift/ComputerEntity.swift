import AppIntents

struct ComputerEntity: AppEntity {
    static let typeDisplayRepresentation: TypeDisplayRepresentation = "Computer"
    static let defaultQuery = Computers()
    let id: String
    let name: String
    var displayRepresentation: DisplayRepresentation { DisplayRepresentation(title: "\(name)") }
}

struct Computers: EntityStringQuery {
    func suggestedEntities() async throws -> [ComputerEntity] {
        let reply = try await SindriBridge.call(Request(intent: "ListComputers"))
        return (reply.items ?? []).map { ComputerEntity(id: $0.id, name: $0.title) }
    }

    func entities(for identifiers: [String]) async throws -> [ComputerEntity] {
        try await suggestedEntities().filter { identifiers.contains($0.id) }
    }

    func entities(matching string: String) async throws -> [ComputerEntity] {
        try await suggestedEntities().filter { $0.name.localizedCaseInsensitiveContains(string) }
    }
}
