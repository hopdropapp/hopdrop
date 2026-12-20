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
    /// Someone used one of our codes and waits for a yes or no.
    private(set) var pairRequests: [PairRequest] = []
    private(set) var pairedDevices: [Peer] = []
    var receiveFolder: URL = URL.downloadsDirectory.resolvingSymlinksInPath()
    /// What the node runs with. Change it through `update(_:)`.
    private(set) var settings = NetworkSettings(
        visibility: .everyone, localOnly: false, relayFallback: true, relayUrls: [], bypassVpn: false, portMapping: true,
        localSend: true, congestion: .bbr, circuitBreaker: true, uploadLimit: 0
    )

    let deviceName: String
    private let profile: String?
    private var node: Node?
    private var starting = false
    /// Files picked in an open panel stay readable until their transfer ends.
    private var scopedURLs: [String: [URL]] = [:]

    init() {
        // HOPDROP_PROFILE runs a second, separate device on the same Mac for testing.
        profile = ProcessInfo.processInfo.environment["HOPDROP_PROFILE"]
        let computer = SCDynamicStoreCopyComputerName(nil, nil) as String? ?? "Mac"
        deviceName = profile.map { "\(computer) (\($0))" } ?? computer
    }

    func start() async {
        guard node == nil, !starting else { return }
        starting = true
        let dataDir = URL.applicationSupportDirectory.appending(path: profile.map { "Hopdrop-\($0)" } ?? "Hopdrop")
        let startedWith = settings
        let config = NodeConfig(
            deviceName: deviceName,
            deviceKind: .mac,
            dataDir: dataDir.path(percentEncoded: false),
            settings: startedWith
        )
        let events = CoreEvents { [weak self] event in
            Task { @MainActor in self?.handle(event) }
        }
        do {
            let node = try await startNode(config: config, listener: events)
            self.node = node
            starting = false
            status = .running(id: node.id())
            peers = node.peers()
            pairedDevices = node.pairedDevices()
            revision += 1
            // Settings changed while it was starting (say, Hidden right after
            // launch): the node runs with what it was given, so hand it the rest now.
            if settings != startedWith {
                let latest = settings
                settings = startedWith
                await update(latest)
            }
        } catch {
            starting = false
            status = .failed(error.localizedDescription)
        }
    }

    // MARK: Sending

    @discardableResult
    func send(files urls: [URL], to peer: Peer, scoped: Bool, title: String? = nil) -> String? {
        let accessible = scoped ? urls.filter { $0.startAccessingSecurityScopedResource() } : urls
        let items = accessible.map { SendItem.path(path: $0.path(percentEncoded: false)) }
        let name = title ?? (urls.count == 1 ? urls[0].lastPathComponent : String(localized: "\(urls.count) items"))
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
        return start([.text(text: text)], to: peer, title: title ?? String(localized: "Text", comment: "Title of a transfer that carries a text snippet"))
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

    func pause(id: String) {
        try? node?.pause(transferId: id)
    }

    func resume(id: String) {
        try? node?.resume(transferId: id)
    }

    /// Sets the start-up settings before the node runs.
    func prepare(_ settings: NetworkSettings) {
        guard node == nil else { return }
        self.settings = settings
    }

    /// Applies new settings: at once where the core can, else by restarting
    /// the node.
    func update(_ new: NetworkSettings) async {
        let old = settings
        settings = new
        guard let node else { return }
        // Relay fallback applies at once; other relays take a new endpoint.
        let needsRestart = old.localOnly != new.localOnly || old.relayUrls != new.relayUrls
            || old.bypassVpn != new.bypassVpn || old.portMapping != new.portMapping
            || old.congestion != new.congestion || old.circuitBreaker != new.circuitBreaker
            || (new.congestion == .brutal && old.uploadLimit != new.uploadLimit)
        if needsRestart {
            self.node = nil
            await node.shutdown()
            peers = []
            status = .starting
            revision += 1
            await start()
        } else {
            await node.applySettings(settings: new)
        }
    }

    // MARK: Pairing

    func createInvite() async throws -> Invite {
        guard let node else { throw CoreError.Unavailable(message: String(localized: "Hopdrop isn’t running")) }
        return try await node.createInvite()
    }

    /// The safety number for a code being redeemed, once the other device is
    /// known: at once for links and hd1 codes, after the lookup for words.
    func codeSafetyNumber(for code: String) -> String? {
        node?.codeSafetyNumber(code: code)
    }

    func cancelInvites() {
        node?.cancelInvites()
    }

    /// Uses someone's words, link or hd1 code; returns once they answer.
    func redeem(_ code: String) async throws -> Peer {
        guard let node else { throw CoreError.Unavailable(message: String(localized: "Hopdrop isn’t running")) }
        return try await node.redeemCode(code: code)
    }

    /// The paired device a code belongs to, if it is one.
    func pairedDevice(forCode code: String) async throws -> Peer? {
        guard let node else { throw CoreError.Unavailable(message: String(localized: "Hopdrop isn’t running")) }
        return try await node.pairedDeviceForCode(code: code)
    }

    func replyCode(for code: String) throws -> String {
        guard let node else { throw CoreError.Unavailable(message: String(localized: "Hopdrop isn’t running")) }
        return try node.replyCode(code: code)
    }

    func acceptReply(_ reply: String) throws {
        try node?.acceptReplyCode(reply: reply)
    }

    func answer(_ request: PairRequest, accept: Bool) {
        pairRequests.removeAll { $0.requestId == request.requestId }
        revision += 1
        try? node?.answerPairing(requestId: request.requestId, accept: accept)
    }

    func forget(_ peerID: String) {
        _ = node?.forgetDevice(peerId: peerID)
        pairedDevices.removeAll { $0.id == peerID }
        revision += 1
    }

    func safetyNumber(for peerID: String) -> String? {
        try? node?.safetyNumber(peerId: peerID)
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
            let title = offer.files.count == 1 ? offer.files[0].path : String(localized: "\(offer.files.count) files")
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
        case .pairRequested(let request):
            pairRequests.append(request)
        case .paired(let peer):
            pairedDevices.removeAll { $0.id == peer.id }
            pairedDevices.append(peer)
            if let i = peers.firstIndex(where: { $0.id == peer.id }) { peers[i].paired = true }
        case .unpaired(let id):
            pairedDevices.removeAll { $0.id == id }
            if let i = peers.firstIndex(where: { $0.id == id }) { peers[i].paired = false }
        }
    }
}
