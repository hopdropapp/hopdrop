import Foundation
import HopdropCore

/// Mirrors the Rust core into the window.
extension Store {
    /// Seats for live devices: the near ring first, then the far one.
    private static let liveSlots: [(Ring, Double)] =
        CrowdLayout.nearSlots.map { (.near, $0) } + CrowdLayout.farSlots.map { (.far, $0) }

    /// Copies peers, transfers and requests from the core.
    func sync() {
        guard !demo else { return }

        // Devices: everyone found on the network in a stable order, then paired
        // devices that aren't here, on the far ring: the core finds those
        // through the DHT when something goes to them.
        var next: [String: Device] = [:]
        for (i, peer) in model.peers.enumerated() {
            let slot = Self.liveSlots[i % Self.liveSlots.count]
            next[peer.id] = Device(id: peer.id, name: peer.name, icon: peer.kind.icon, ring: slot.0, angle: slot.1,
                                   kind: peer.localSend ? String(localized: "LocalSend · \(peer.kind.label)") : peer.kind.label,
                                   reach: .lan, paired: peer.paired, localSend: peer.localSend)
        }
        let away = model.pairedDevices.filter { next[$0.id] == nil }
        for (i, peer) in away.enumerated() {
            let angle = CrowdLayout.farSlots[(i + 3) % CrowdLayout.farSlots.count]
            next[peer.id] = Device(id: peer.id, name: peer.name, icon: peer.kind.icon, ring: .far, angle: angle,
                                   kind: String(localized: "Far away · \(peer.kind.label)"), reach: .direct, paired: true)
        }
        // Keep devices that are mid-transfer on the ring after they vanish.
        for f in flights where !f.done && next[f.deviceID] == nil {
            if var d = devices[f.deviceID] {
                d.reach = .offline
                next[d.id] = d
            }
        }
        devices = next
        ringIDs = model.peers.map(\.id) + away.map(\.id)
            + next.keys.filter { id in !model.peers.contains { $0.id == id } && !away.contains { $0.id == id } }.sorted()
        crowded = ringIDs.count > 10

        // Flights.
        var seen = Set(flights.map(\.id))
        var updated: [Flight] = []
        for t in model.transfers.reversed() where !clearedFlights.contains(t.id) {
            var f = flights.first { $0.id == t.id } ?? Flight(
                id: t.id, deviceID: t.peerID, outgoing: t.direction == .outgoing, title: t.title,
                meta: t.total > 0 ? Format.bytes(Int64(t.total)) : "", batch: nil, progress: 0, reach: .lan
            )
            // Once landed it stays full: a note has no bytes, so the core keeps reporting 0.
            f.progress = f.done && f.failure == nil ? 100 : t.fraction * 100
            f.rate = t.rate
            switch t.route {
            case .relay: f.reach = .relay
            case .direct: f.reach = .direct
            case .lan, .unknown: f.reach = .lan
            }
            f.asking = (t.direction == .outgoing && !t.started && t.outcome == nil) ? 1 : 0
            if t.total > 0 { f.meta = (f.batch?.meta ?? Format.bytes(Int64(t.total))) }
            if let outcome = t.outcome, !f.done {
                f.done = true
                switch outcome {
                case .completed(let saved):
                    f.progress = 100
                    if !f.outgoing {
                        var b = f.batch ?? Batch(id: f.id, name: f.title, exts: [])
                        b.urls = saved.map { URL(filePath: $0) }
                        f.batch = b
                    }
                    record(f)
                    chime(f.outgoing ? .land : .received)
                    say(f.outgoing ? "\(f.title) landed on \(name(of: f.deviceID))" : "\(f.title) arrived from \(name(of: f.deviceID))")
                case .declined:
                    f.failure = String(localized: "Declined", comment: "A transfer the other side said no to")
                    unmark(f)
                    chime(.fail)
                    say("\(name(of: f.deviceID)) declined \(f.title)")
                case .cancelled:
                    f.failure = String(localized: "Cancelled", comment: "A transfer that was stopped")
                    f.cancelled = true
                case .failed(let message):
                    // The core's sentences have translations in the catalog.
                    f.failure = Bundle.main.localizedString(forKey: message, value: message, table: nil)
                    unmark(f)
                    chime(.fail)
                    say("\(f.title) failed: \(message)")
                }
            }
            seen.remove(t.id)
            updated.append(f)
        }
        // Cancelled locally: the core forgets nothing, so only keep what it knows.
        flights = Array(updated.filter { !$0.cancelled }.suffix(8))
        _ = seen

        // Requests. Paired devices skip the question when the setting says so.
        if settings.autoAcceptPaired {
            for offer in model.offers where offer.from.paired && offer.transferId != knock?.id {
                let folder = settings.defaultFolder
                liveAnswer(knock(for: offer), accept: true, folder: folder, open: false)
                chime(.accept)
                if !offer.files.isEmpty { say("Receiving from \(offer.from.name) into \(folder.label)") }
            }
        }
        if let offer = model.offers.first {
            if knock?.id != offer.transferId {
                knock = knock(for: offer)
                keepVisitor = true
                lane = .incoming
                chime(.knock)
            }
        } else if knock != nil {
            knock = nil
        }

        syncPairing()

        // The invite card opened before the core was up: ask for the code now.
        if case .running = model.status, liveInvite == nil, !inviteBusy, lane == .invite || lane == .me,
           inviteFailedAt.timeIntervalSinceNow < -30 {
            refreshInvite()
        }

        // Texts that arrived.
        for text in model.receivedTexts where !history.contains(where: { $0.id == text.id.uuidString }) {
            history.insert(HistoryEntry(id: text.id.uuidString, outgoing: false, isText: true,
                                        title: "“\(text.text.prefix(24))\(text.text.count > 24 ? "…" : "")”", text: text.text,
                                        deviceName: text.from, detail: String(localized: "text", comment: "Size column of a text item"),
                                        how: Reach.lan.route, date: .now), at: 0)
            say("Text from \(text.from). Click it in History to copy.")
        }
    }

    /// The request card for an offer.
    private func knock(for offer: IncomingOffer) -> Knock {
        // Notes show what they say, so you know what you're accepting.
        let notes = offer.texts.prefix(3).map { text in
            let line = text.split(whereSeparator: \.isNewline).joined(separator: " ")
            return Knock.Item(name: "“" + (line.count > 60 ? line.prefix(60) + "…" : line) + "”",
                              detail: String(localized: "text", comment: "Size column of a text item"), isText: true)
        }
        let items = offer.files.prefix(5).map { Knock.Item(name: $0.path, detail: Format.bytes(Int64($0.size))) } + notes
        let count = offer.files.count + offer.texts.count
        let summary = !offer.files.isEmpty
            ? String(localized: "\(count) items · \(Format.bytes(Int64(offer.totalBytes)))")
            : offer.texts.count == 1 ? String(localized: "a note", comment: "Request card: what someone is sending")
            : String(localized: "\(offer.texts.count) notes")
        return Knock(id: offer.transferId, deviceName: offer.from.name, owner: nil, icon: offer.from.kind.icon,
                     items: items, summary: summary,
                     // Only worth checking with someone not paired yet.
                     safetyNumber: offer.from.paired ? nil : offer.safetyNumber, texts: offer.texts)
    }

    /// Starts a real transfer. Returns its id.
    func liveSend(_ b: Batch, to d: Device) -> String? {
        guard let peer = model.peers.first(where: { $0.id == d.id }) ?? model.pairedDevices.first(where: { $0.id == d.id }) else {
            say("\(d.name) isn’t reachable right now")
            return nil
        }
        let id: String?
        switch b.kind {
        case .text: id = model.send(text: b.text ?? "", to: peer, title: b.name)
        case .files: id = model.send(files: b.urls, to: peer, scoped: b.scoped, title: b.name)
        }
        guard let id else {
            say("Couldn’t start sending to \(d.name)")
            return nil
        }
        flights.append(Flight(id: id, deviceID: d.id, outgoing: true, title: b.name, meta: b.meta, batch: b,
                              progress: 0, reach: d.reach, asking: 1))
        return id
    }

    /// Answers an offer. `open` shows the transfer's detail card once it starts.
    func liveAnswer(_ k: Knock, accept: Bool, folder: SavedFolder?, open: Bool = true) {
        guard let offer = model.offers.first(where: { $0.transferId == k.id }) else { return }
        var url = folder?.url
        if let bookmark = folder?.bookmark {
            var stale = false
            if let resolved = try? URL(resolvingBookmarkData: bookmark, options: .withSecurityScope, bookmarkDataIsStale: &stale) {
                _ = resolved.startAccessingSecurityScopedResource()
                url = resolved
            }
        }
        model.answer(offer, accept: accept, folder: url)
        if accept, let folder {
            let fileItems = k.items.filter { !$0.isText }
            if !fileItems.isEmpty {
                flights.append(Flight(id: k.id, deviceID: offer.from.id, outgoing: false,
                                      title: fileItems.count == 1 ? fileItems[0].name : String(localized: "\(offer.files.count) files"),
                                      meta: Format.bytes(Int64(offer.totalBytes)), batch: nil, progress: 0,
                                      reach: .lan, folder: folder.label))
                if open { openDetail(k.id) }
            }
        }
    }

    // MARK: History on disk

    private var historyURL: URL {
        URL.applicationSupportDirectory.appending(path: "Hopdrop/history.json")
    }

    func loadHistory() {
        history = (try? Data(contentsOf: historyURL)).flatMap { try? JSONDecoder().decode([HistoryEntry].self, from: $0) } ?? []
    }

    func saveHistory() {
        let url = historyURL
        try? FileManager.default.createDirectory(at: url.deletingLastPathComponent(), withIntermediateDirectories: true)
        try? JSONEncoder().encode(Array(history.prefix(500))).write(to: url, options: .atomic)
    }
}

extension DeviceKind {
    var icon: DeviceIcon {
        switch self {
        case .mac: .laptop
        case .iphone, .androidPhone: .phone
        case .ipad, .androidTablet: .tablet
        case .windowsPc, .linux: .desktop
        case .unknown: .laptop
        }
    }

    var label: String {
        switch self {
        case .mac: "Mac"
        case .iphone: "iPhone"
        case .ipad: "iPad"
        case .androidPhone: "Android"
        case .androidTablet: String(localized: "Android tablet")
        case .windowsPc: "Windows"
        case .linux: "Linux"
        case .unknown: String(localized: "Device", comment: "Kind of a device whose type is unknown")
        }
    }
}
