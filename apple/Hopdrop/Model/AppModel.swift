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
        var peerID: String
        var peerName: String
        var title: String
        var files: [String] = []
        var done: UInt64 = 0
        var total: UInt64 = 0
        var route: Route = .unknown
        var outcome: TransferOutcome?
        /// Bytes per second, smoothed.
        var rate: Double = 0
        var lastSample: Date?
        /// Whether the receiver has accepted (outgoing) and bytes are moving.
        var started = false

        var fraction: Double { total == 0 ? 0 : Double(done) / Double(total) }
    }

    struct ReceivedText: Identifiable {
        let id = UUID()
        let from: String
        let text: String
    }

    /// Bumped on every change the window cares about.
    private(set) var revision = 0

    private(set) var status: Status = .starting
    private(set) var peers: [Peer] = []
    private(set) var offers: [IncomingOffer] = []
    private(set) var transfers: [Transfer] = []
    private(set) var receivedTexts: [ReceivedText] = []
    var receiveFolder: URL = URL.downloadsDirectory.resolvingSymlinksInPath()
    var relayFallback = true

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
            relayFallback: relayFallback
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

    @discardableResult
    func send(files urls: [URL], to peer: Peer, scoped: Bool, title: String? = nil) -> String? {
        let accessible = scoped ? urls.filter { $0.startAccessingSecurityScopedResource() } : urls
        let items = accessible.map { SendItem.path(path: $0.path(percentEncoded: false)) }
        let name = title ?? (urls.count == 1 ? urls[0].lastPathComponent : "\(urls.count) items")
        let id = start(items, to: peer, title: name)
        if let id, scoped {
            scopedURLs[id] = accessible
        } else if scoped {
            accessible.forEach { $0.stopAccessingSecurityScopedResource() }
        }
        return id
    }

    @discardableResult
    func send(text: String, to peer: Peer, title: String? = nil) -> String? {
        let trimmed = text.trimmingCharacters(in: .whitespacesAndNewlines)
        guard !trimmed.isEmpty else { return nil }
        return start([.text(text: text)], to: peer, title: title ?? "Text")
    }

    private func start(_ items: [SendItem], to peer: Peer, title: String) -> String? {
        guard let node, !items.isEmpty else { return nil }
        do {
            let id = try node.send(peerId: peer.id, items: items)
            transfers.insert(Transfer(id: id, direction: .outgoing, peerID: peer.id, peerName: peer.name, title: title), at: 0)
            revision += 1
            return id
        } catch {
            status = .failed(error.localizedDescription)
            return nil
        }
    }

    func cancel(_ transfer: Transfer) {
        cancel(id: transfer.id)
    }

    func cancel(id: String) {
        try? node?.cancel(transferId: id)
    }

    /// Restarts the node, for settings that only apply at start.
    func restart(relayFallback: Bool) async {
        guard let node else { return }
        self.node = nil
        await node.shutdown()
        peers = []
        self.relayFallback = relayFallback
        status = .starting
        revision += 1
        await start()
    }

    // MARK: Receiving

    func answer(_ offer: IncomingOffer, accept: Bool, folder: URL? = nil) {
        offers.removeAll { $0.transferId == offer.transferId }
        revision += 1
        let target = folder ?? receiveFolder
        try? node?.respond(
            transferId: offer.transferId,
            accept: accept,
            folder: accept ? target.path(percentEncoded: false) : nil
        )
        guard accept else { return }
        for text in offer.texts {
            receivedTexts.insert(ReceivedText(from: offer.from.name, text: text), at: 0)
        }
        if !offer.files.isEmpty {
            let title = offer.files.count == 1 ? offer.files[0].path : "\(offer.files.count) files"
            transfers.insert(
                Transfer(id: offer.transferId, direction: .incoming, peerID: offer.from.id, peerName: offer.from.name,
                         title: title, files: offer.files.map(\.path), total: offer.totalBytes, started: true),
                at: 0
            )
        }
    }

    // MARK: Core events

    private func handle(_ event: CoreEvent) {
        revision += 1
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
            let now = Date.now
            if let last = transfers[i].lastSample, p.doneBytes >= transfers[i].done {
                let dt = now.timeIntervalSince(last)
                if dt > 0.05 {
                    let sample = Double(p.doneBytes - transfers[i].done) / dt
                    transfers[i].rate = transfers[i].rate == 0 ? sample : transfers[i].rate * 0.7 + sample * 0.3
                }
            }
            transfers[i].lastSample = now
            transfers[i].started = true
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
