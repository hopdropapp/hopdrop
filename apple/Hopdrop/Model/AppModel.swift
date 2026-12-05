import Foundation
import HopdropCore
import Observation
import SystemConfiguration

/// App state on top of the Rust core.
@Observable
final class AppModel {
    enum Status: Equatable {
        case starting
        case running(id: String)
        case failed(String)
    }

    struct Transfer: Identifiable {
        let id: String
        var direction: Direction
        var peerName: String
        var done: UInt64 = 0
        var total: UInt64 = 0
        var route: Route = .unknown
        var outcome: TransferOutcome?

        var fraction: Double { total == 0 ? 0 : Double(done) / Double(total) }
    }

    struct ReceivedText: Identifiable {
        let id = UUID()
        let from: String
        let text: String
    }

    private(set) var status: Status = .starting
    private(set) var peers: [Peer] = []
    private(set) var offers: [IncomingOffer] = []
    private(set) var transfers: [Transfer] = []
    private(set) var receivedTexts: [ReceivedText] = []
    var receiveFolder: URL = URL.downloadsDirectory.resolvingSymlinksInPath()

    let deviceName: String
    private let profile: String?
    private var node: Node?
    /// Files picked in an open panel stay readable until their transfer ends.
    private var scopedURLs: [String: [URL]] = [:]

    init() {
        // HOPDROP_PROFILE runs a second, separate device on the same Mac for testing.
        profile = ProcessInfo.processInfo.environment["HOPDROP_PROFILE"]
        let computer = SCDynamicStoreCopyComputerName(nil, nil) as String? ?? "Mac"
        deviceName = profile.map { "\(computer) (\($0))" } ?? computer
    }

    func start() async {
        guard node == nil else { return }
        let dataDir = URL.applicationSupportDirectory.appending(path: profile.map { "Hopdrop-\($0)" } ?? "Hopdrop")
        let config = NodeConfig(
            deviceName: deviceName,
            deviceKind: .mac,
            dataDir: dataDir.path(percentEncoded: false),
            relayFallback: true
        )
        let events = CoreEvents { [weak self] event in
            Task { @MainActor in self?.handle(event) }
        }
        do {
            let node = try await startNode(config: config, listener: events)
            self.node = node
            status = .running(id: node.id())
            peers = node.peers()
        } catch {
            status = .failed(error.localizedDescription)
        }
    }

    // MARK: Sending

    func send(files urls: [URL], to peer: Peer, scoped: Bool) {
        let accessible = scoped ? urls.filter { $0.startAccessingSecurityScopedResource() } : urls
        let items = accessible.map { SendItem.path(path: $0.path(percentEncoded: false)) }
        if let id = start(items, to: peer), scoped {
            scopedURLs[id] = accessible
        } else if scoped {
            accessible.forEach { $0.stopAccessingSecurityScopedResource() }
        }
    }

    func send(text: String, to peer: Peer) {
        let trimmed = text.trimmingCharacters(in: .whitespacesAndNewlines)
        guard !trimmed.isEmpty else { return }
        _ = start([.text(text: text)], to: peer)
    }

    private func start(_ items: [SendItem], to peer: Peer) -> String? {
        guard let node, !items.isEmpty else { return nil }
        do {
            let id = try node.send(peerId: peer.id, items: items)
            transfers.insert(Transfer(id: id, direction: .outgoing, peerName: peer.name), at: 0)
            return id
        } catch {
            status = .failed(error.localizedDescription)
            return nil
        }
    }

    func cancel(_ transfer: Transfer) {
        try? node?.cancel(transferId: transfer.id)
    }

    // MARK: Receiving

    func answer(_ offer: IncomingOffer, accept: Bool) {
        offers.removeAll { $0.transferId == offer.transferId }
        try? node?.respond(
            transferId: offer.transferId,
            accept: accept,
            folder: accept ? receiveFolder.path(percentEncoded: false) : nil
        )
        guard accept else { return }
        for text in offer.texts {
            receivedTexts.insert(ReceivedText(from: offer.from.name, text: text), at: 0)
        }
        if !offer.files.isEmpty {
            transfers.insert(
                Transfer(id: offer.transferId, direction: .incoming, peerName: offer.from.name, total: offer.totalBytes),
                at: 0
            )
        }
    }

    // MARK: Core events

    private func handle(_ event: CoreEvent) {
        switch event {
        case .peerFound(let peer):
            peers.removeAll { $0.id == peer.id }
            peers.append(peer)
            peers.sort { $0.name.localizedStandardCompare($1.name) == .orderedAscending }
        case .peerLost(let id):
            peers.removeAll { $0.id == id }
        case .offer(let offer):
            offers.append(offer)
        case .progress(let p):
            guard let i = transfers.firstIndex(where: { $0.id == p.transferId }) else { return }
            transfers[i].done = p.doneBytes
            transfers[i].total = p.totalBytes
            transfers[i].route = p.route
        case .finished(let id, _, let outcome):
            offers.removeAll { $0.transferId == id }
            if let i = transfers.firstIndex(where: { $0.id == id }) {
                transfers[i].outcome = outcome
                if case .completed = outcome { transfers[i].done = transfers[i].total }
            }
            scopedURLs.removeValue(forKey: id)?.forEach { $0.stopAccessingSecurityScopedResource() }
        }
    }
}
