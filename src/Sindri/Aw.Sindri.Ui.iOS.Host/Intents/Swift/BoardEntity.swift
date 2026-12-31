import AppIntents

struct BoardEntity: AppEntity {
    static let typeDisplayRepresentation: TypeDisplayRepresentation = "Board"
    static let defaultQuery = Boards()
    let computerId: String
    let boardId: String
    let name: String
    var id: String { "\(computerId)/\(boardId)" }
    var displayRepresentation: DisplayRepresentation { DisplayRepresentation(title: "\(name)") }

    func target(_ computer: ComputerEntity?) throws -> String {
        guard computer == nil || computer?.id == computerId else {
            throw IntentFailure("Choose a board on that computer.")
        }
        return computerId
    }
}

struct Boards: EntityStringQuery {
    @IntentParameterDependency<CheckBoardStatusIntent>(\.$computer) var status
    @IntentParameterDependency<AddBoardCardIntent>(\.$computer) var add

    private func list(_ id: String?) async throws -> [BoardEntity] {
        let reply = try await SindriBridge.call(Request(intent: "ListBoards", computerId: id))
        guard let resolved = reply.computerId else { return [] }
        return (reply.items ?? []).map { BoardEntity(computerId: resolved, boardId: $0.id, name: $0.title) }
    }

    func suggestedEntities() async throws -> [BoardEntity] {
        try await list(status?.computer.id ?? add?.computer.id)
    }

    func entities(for identifiers: [String]) async throws -> [BoardEntity] {
        let computers = Set(identifiers.compactMap { $0.split(separator: "/", maxSplits: 1).first.map(String.init) })
        var boards = [BoardEntity]()
        for computer in computers {
            boards += try await list(computer).filter { identifiers.contains($0.id) }
        }
        return boards
    }

    func entities(matching string: String) async throws -> [BoardEntity] {
        try await suggestedEntities().filter { $0.name.localizedCaseInsensitiveContains(string) }
    }
}
