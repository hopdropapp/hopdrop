import Foundation

/// The design's scenario: a handful of devices, one transfer under way, and
/// events from the prototype bar (a knock, two NATs, a crowded network).
extension Store {
    static let demoDevices: [Device] = [
        Device(id: "iphone", name: "My iPhone", icon: .phone, ring: .near, angle: -145, kind: "iPhone", reach: .lan, paired: true),
        Device(id: "pixel", name: "Pixel 9", icon: .phone, ring: .near, angle: -35, kind: "Android", reach: .lan),
        Device(id: "desk", name: "DESKTOP-7K2", icon: .desktop, ring: .near, angle: 35, kind: "Windows", reach: .lan),
        Device(id: "tab", name: "Galaxy Tab", icon: .tablet, ring: .near, angle: 145, kind: "LocalSend", reach: .lan, localSend: true),
        Device(id: "mini", name: "Studio Mac mini", icon: .mini, ring: .far, angle: -70, kind: "Office", reach: .direct, paired: true),
        Device(id: "homepc", name: "Home PC", icon: .desktop, ring: .far, angle: -10, kind: "Behind 2 NATs", reach: .relay, paired: true),
        Device(id: "ipad", name: "Old iPad", icon: .tablet, ring: .far, angle: 190, kind: "Seen 3 days ago", reach: .offline, paired: true),
        Device(id: "sam", name: "Sam’s ThinkPad", icon: .laptop, ring: .far, angle: 75, kind: "Paired by code", reach: .direct, paired: true),
        Device(id: "lina", name: "Lina’s MacBook Air", icon: .laptop, ring: .far, angle: 140, kind: "Via code", reach: .direct, paired: true, owner: "Lina"),
    ]

    static let crowdDevices: [Device] = {
        func n(_ id: String, _ name: String, _ icon: DeviceIcon, _ kind: String, ls: Bool = false, recent: Bool = false) -> Device {
            Device(id: id, name: name, icon: icon, ring: .near, angle: 0, kind: kind, reach: .lan, localSend: ls,
                   stranger: !recent, recent: recent)
        }
        func lina(_ id: String, _ name: String, _ icon: DeviceIcon) -> Device {
            Device(id: id, name: name, icon: icon, ring: .far, angle: 0, kind: "Via code", reach: .direct, paired: true, owner: "Lina")
        }
        return [
            n("ana", "Ana’s MacBook Air", .laptop, "Mac", recent: true),
            n("kenji", "Kenji’s Pixel 8", .phone, "Android", recent: true),
            lina("lina2", "Lina’s iPhone", .phone), lina("lina3", "Lina’s iPad mini", .tablet), lina("lina4", "Lina’s MacBook Air", .laptop),
            n("x1", "Reception iMac", .desktop, "Mac"), n("x2", "Meeting room iPad", .tablet, "iPad"),
            n("x3", "DEV-LINUX-04", .desktop, "LocalSend", ls: true), n("x4", "Jordan’s Galaxy S24", .phone, "LocalSend", ls: true),
            n("x5", "Priya’s iPhone", .phone, "iPhone"), n("x6", "HR-LAPTOP-2", .laptop, "Windows"),
            n("x7", "Tom’s MacBook Pro", .laptop, "Mac"), n("x8", "Design iPad Pro", .tablet, "iPad"),
            n("x9", "QA Pixel 7", .phone, "Android"), n("x10", "Marco’s Surface", .laptop, "Windows"),
            n("x11", "FRONT-DESK-PC", .desktop, "LocalSend", ls: true), n("x12", "Lab Mac Studio", .mini, "Mac"),
            n("x13", "Mia’s iPhone 15", .phone, "iPhone"), n("x14", "build-server", .desktop, "LocalSend", ls: true),
            n("x15", "Chen’s ThinkPad", .laptop, "Windows"), n("x16", "Wei’s Xiaomi 14", .phone, "LocalSend", ls: true),
            Device(id: "oldmac", name: "MacBook (2019)", icon: .laptop, ring: .far, angle: 0, kind: "Seen 2 weeks ago", reach: .offline, paired: true),
            Device(id: "oldpx", name: "Pixel 4a", icon: .phone, ring: .near, angle: 0, kind: "Seen last month", reach: .offline, paired: true),
        ]
    }()

    func seedDemo() {
        devices = Dictionary(uniqueKeysWithValues: Self.demoDevices.map { ($0.id, $0) })
        ringIDs = ["iphone", "pixel", "desk", "tab", "mini", "homepc", "ipad"]
        pins = []
        samState = .none
        linaPaired = false
        knock = nil
        lane = .log
        pocket = Batch(id: "b0", name: "Launch kit", files: 3, bytes: 1_400_000_000, exts: ["MOV", "PSD", "DOC"])
        let assets = Batch(id: "pa", name: "Project Assets", files: 212, bytes: 3_200_000_000, exts: ["AI", "PNG", "ZIP"], sentTo: ["mini"])
        shelf = [assets]
        flights = [Flight(id: "t1", deviceID: "mini", outgoing: true, title: "Project Assets", meta: "212 files · 3.2 GB",
                          batch: assets, progress: 38, reach: .direct)]
        detailID = "t1"
        let now = Date.now
        let cal = Calendar.current
        func daysAgo(_ n: Int) -> Date { cal.date(byAdding: .day, value: -n, to: now) ?? now }
        history = [
            HistoryEntry(id: "h1", outgoing: true, isText: false, title: "Holiday.zip", deviceName: "My iPhone", detail: "1.1 GB",
                         how: "LAN", date: now.addingTimeInterval(-120)),
            HistoryEntry(id: "h2", outgoing: false, isText: true, title: "“Door code is 4417”", text: "Door code is 4417",
                         deviceName: "Pixel 9", detail: "text", how: "LAN", date: now.addingTimeInterval(-3600)),
            HistoryEntry(id: "h3", outgoing: false, isText: false, title: "Scan 0412.pdf", deviceName: "Home PC", detail: "3 MB",
                         folder: "Downloads", how: "Relay → Direct", date: daysAgo(1)),
            HistoryEntry(id: "h4", outgoing: true, isText: false, title: "Signed contract", deviceName: "DESKTOP-7K2", detail: "6 MB",
                         how: "LAN", date: daysAgo(1)),
            HistoryEntry(id: "h5", outgoing: false, isText: false, title: "3 photos", deviceName: "Pixel 9", detail: "14 MB",
                         folder: "Desktop", how: "LAN", date: daysAgo(4)),
            HistoryEntry(id: "h6", outgoing: true, isText: true, title: "“meet at gate B12”", text: "meet at gate B12",
                         deviceName: "My iPhone", detail: "text", how: "Direct", date: daysAgo(4)),
            HistoryEntry(id: "h7", outgoing: false, isText: false, title: "Invoice-Nov.pdf", deviceName: "Galaxy Tab", detail: "1 MB",
                         folder: "Documents", how: "LocalSend", date: daysAgo(7)),
        ]
        startTicking()
    }

    /// Advances the simulated transfers every 0.4 s while any is flowing.
    func startTicking() {
        guard demo, tickTask == nil || tickTask?.isCancelled == true else { return }
        tickTask = Task { [weak self] in
            while !Task.isCancelled {
                try? await Task.sleep(for: .milliseconds(400))
                guard let self, self.demo else { return }
                if !self.tick() {
                    self.tickTask = nil
                    return
                }
            }
        }
    }

    /// One step of the simulation. Returns false when nothing is left to move.
    private func tick() -> Bool {
        guard flights.contains(where: { !$0.done && !$0.paused }) else {
            return flights.contains { !$0.done }
        }
        var message: String?
        flights = flights.map { f in
            guard !f.done, !f.paused else { return f }
            var t = f
            t.ticks += 1
            if t.asking > 0 {
                if t.asking == 1 { message = "\(name(of: t.deviceID)) accepted" }
                t.asking -= 1
                return t
            }
            if t.reach == .relay && t.ticks > 12 {
                t.reach = .direct
                message = "Hole punched. \(name(of: t.deviceID)) is now direct"
            }
            let step = t.reach == .lan ? 5 : t.reach == .direct ? 2.2 : 0.7
            t.progress = min(100, t.progress + step)
            if t.progress >= 100 {
                t.done = true
                chime(t.outgoing ? .land : .received)
                message = t.outgoing ? "\(t.title) landed on \(name(of: t.deviceID))" : "\(t.title) arrived from \(name(of: t.deviceID))"
                record(t)
            }
            return t
        }
        if let message { say(.verbatim(message)) }
        return true
    }

    // MARK: Prototype events

    /// Lina knocks, wanting to send two things.
    func startIncoming() {
        quickOpen = false
        cmdOpen = false
        query = ""
        flipped = false
        if knock != nil { lane = .incoming; return }
        if flights.contains(where: { $0.deviceID == "lina" && !$0.done }) { return }
        knock = Knock(id: "lina", deviceName: "Lina’s MacBook Air", owner: "Lina", icon: .laptop,
                      items: [.init(name: "Wedding Photos", detail: "1,204 files · 18.6 GB"), .init(name: "Edit notes.txt", detail: "4 KB")],
                      summary: "2 items · first time · direct P2P", safetyNumber: "482 913")
        keepVisitor = true
        lane = .incoming
        chime(.knock)
    }

    /// Sends to the PC behind two NATs: starts on the relay, then punches through.
    func sendAcrossNATs() {
        if pocket == nil {
            activate(Batch(id: "trip", name: "Trip photos", files: 48, bytes: 620_000_000, exts: ["JPG", "HEIC", "MOV"]))
        }
        send(to: "homepc")
    }

    func toggleCrowd() {
        crowded.toggle()
        if crowded {
            for d in Self.crowdDevices { devices[d.id] = d }
        } else {
            for d in Self.crowdDevices { devices.removeValue(forKey: d.id) }
            for d in Self.demoDevices { devices[d.id] = d }
        }
        lane = .log
        crowdFilter = nil
        crowdQuery = ""
    }

    func resetDemo() {
        tickTask?.cancel()
        tickTask = nil
        crowded = false
        toast = nil
        confirm = nil
        flipped = false
        seedDemo()
    }

    func prototypeConnected() {
        samState = .asking
    }
}

// MARK: - A crowded ring

/// Where things go when there are more devices than seats.
struct CrowdLayout {
    struct Group: Identifiable {
        var owner: String
        var ids: [String]
        var ring: Ring
        var angle: Double
        var id: String { owner }
    }

    /// Seated single devices, with their ring and angle set.
    var seated: [Device] = []
    var groups: [Group] = []
    /// Online devices without a seat.
    var rest: [String] = []
    var offline: [String] = []

    static let nearSlots: [Double] = [-145, -35, 35, 145]
    static let farSlots: [Double] = [-128, -52, -12, 28, 152, 192]
    static let moreAngle = 58.0
    static let offAngle = 122.0
    static let addAngle = 90.0
}

extension Store {
    /// All the ids that exist on the orbit or in the list.
    var everyoneIDs: [String] {
        let base = ringIDs + (crowded ? Self.crowdDevices.map(\.id) : [])
        return base.uniqued().filter { devices[$0] != nil }
    }

    /// Picks who sits on the ring: busy and pinned devices first, then your
    /// own, then recent ones. Strangers only sit if pinned or busy.
    func crowdLayout() -> CrowdLayout {
        var out = CrowdLayout()
        let ids = everyoneIDs
        let live = ids.filter { devices[$0]?.reach != .offline }
        out.offline = ids.filter { devices[$0]?.reach == .offline }
        func busy(_ id: String) -> Bool { lastFlight(for: id).map { !$0.done } ?? false }
        func pinned(_ id: String) -> Bool { pins.contains(id) }

        var owners: [String: [String]] = [:]
        for id in live {
            if let o = devices[id]?.owner, !busy(id), !pinned(id) { owners[o, default: []].append(id) }
        }
        struct Unit { var ids: [String]; var group: String?; var ring: Ring }
        var units: [Unit] = []
        for id in live {
            let o = devices[id]?.owner
            if let o, let list = owners[o], list.count > 1, list.contains(id) { continue }
            units.append(Unit(ids: [id], group: nil, ring: devices[id]?.ring ?? .near))
        }
        for (o, list) in owners.sorted(by: { $0.key < $1.key }) where list.count > 1 {
            let ring: Ring = list.allSatisfy { devices[$0]?.ring == .far } ? .far : .near
            units.append(Unit(ids: list, group: o, ring: ring))
        }
        func score(_ u: Unit) -> Int {
            u.ids.map { id in
                let d = devices[id]!
                return (busy(id) ? 1000 : 0) + (pinned(id) ? 500 : 0) + (d.paired ? 200 : 0)
                    + (d.recent || lastFlight(for: id) != nil ? 100 : 0)
            }.max() ?? 0
        }
        func seatable(_ u: Unit) -> Bool {
            u.ids.contains { id in devices[id]?.stranger == false || pinned(id) || lastFlight(for: id) != nil }
        }
        func pick(_ ring: Ring, _ cap: Int) -> [Unit] {
            Array(units.filter { $0.ring == ring && seatable($0) }.sorted { score($0) > score($1) }.prefix(cap))
                .sorted { (ids.firstIndex(of: $0.ids[0]) ?? 0) < (ids.firstIndex(of: $1.ids[0]) ?? 0) }
        }
        let near = pick(.near, 4), far = pick(.far, 6)
        let seatedIDs = Set((near + far).flatMap(\.ids))
        func place(_ list: [Unit], _ ring: Ring, _ angles: [Double]) {
            for (i, u) in list.enumerated() {
                let a = angles[i % angles.count]
                if let g = u.group {
                    out.groups.append(.init(owner: g, ids: u.ids, ring: ring, angle: a))
                } else if var d = devices[u.ids[0]] {
                    d.ring = ring
                    d.angle = a
                    out.seated.append(d)
                }
            }
        }
        place(near, .near, CrowdLayout.nearSlots)
        place(far, .far, CrowdLayout.farSlots)
        out.rest = live.filter { !seatedIDs.contains($0) }
        return out
    }

    /// Sections of the All devices list.
    func crowdSections() -> [(title: String, ids: [String])] {
        let q = crowdQuery.trimmingCharacters(in: .whitespaces).lowercased()
        let all = everyoneIDs
        func match(_ id: String) -> Bool {
            guard let d = devices[id] else { return false }
            if !q.isEmpty && !d.name.lowercased().contains(q) { return false }
            switch crowdFilter {
            case nil: return true
            case "off": return d.reach == .offline
            case let f?: return d.owner == String(f.dropFirst(6))
            }
        }
        func on(_ id: String) -> Bool { devices[id]?.reach != .offline }
        let sections: [(String, [String])] = [
            (String(localized: "Pinned", comment: "Section of the full device list"), all.filter { pins.contains($0) }),
            (String(localized: "Paired", comment: "Section of the full device list"), all.filter { !pins.contains($0) && devices[$0]!.paired && on($0) }),
            (String(localized: "Recent", comment: "Section of the full device list"), all.filter { !pins.contains($0) && !devices[$0]!.paired && !devices[$0]!.stranger && on($0) }),
            (String(localized: "Nearby", comment: "Section of the full device list"), all.filter { !pins.contains($0) && devices[$0]!.stranger && on($0) }),
            (String(localized: "Offline", comment: "Section of the full device list"), all.filter { !pins.contains($0) && !on($0) }),
        ]
        return sections.map { ($0.0, $0.1.filter(match)) }.filter { !$0.1.isEmpty }
    }
}
