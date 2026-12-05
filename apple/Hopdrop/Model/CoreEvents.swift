import HopdropCore

/// Something the core reported.
nonisolated enum CoreEvent: Sendable {
    case peerFound(Peer)
    case peerLost(id: String)
    case offer(IncomingOffer)
    case progress(Progress)
    case finished(transferID: String, direction: Direction, outcome: TransferOutcome)
    case pairRequested(PairRequest)
    case paired(Peer)
}

/// Receives callbacks from the core on its own threads and forwards them.
nonisolated final class CoreEvents: NodeListener {
    private let sink: @Sendable (CoreEvent) -> Void

    init(sink: @escaping @Sendable (CoreEvent) -> Void) {
        self.sink = sink
    }

    func peerFound(peer: Peer) { sink(.peerFound(peer)) }
    func peerLost(peerId: String) { sink(.peerLost(id: peerId)) }
    func offerReceived(offer: IncomingOffer) { sink(.offer(offer)) }
    func progress(progress: Progress) { sink(.progress(progress)) }
    func finished(transferId: String, direction: Direction, outcome: TransferOutcome) {
        sink(.finished(transferID: transferId, direction: direction, outcome: outcome))
    }
    func pairRequested(request: PairRequest) { sink(.pairRequested(request)) }
    func paired(peer: Peer) { sink(.paired(peer)) }
}
