import Foundation
import HopdropCore

/// A device as the stage shows it.
struct StageDevice: Identifiable, Equatable {
    enum Ring { case near, far }
    enum Icon { case phone, tablet, laptop, desktop, mini }
    enum Reach { case lan, direct, relay, offline }

    var id: String
    var name: String
    var detail: String
    var icon: Icon
    var ring: Ring
    /// Position on the ring in degrees, 0 = right, 90 = bottom.
    var angle: Double
    var reach: Reach
    /// 0…1 while something is flying to or from this device.
    var progress: Double?
    var speed: String?
}

/// One line of the flight log.
struct LogEntry: Identifiable, Equatable {
    enum Way { case out, `in` }
    var id: String
    var title: String
    var detail: String
    var when: String
    var way: Way
}

/// The batch in the pocket, or one waiting on the shelf.
struct Batch: Identifiable, Equatable {
    var id: String
    var name: String
    var meta: String
    var kinds: [String]
    var sentTo: Int
}

/// A transfer the dock keeps visible whatever else is on screen.
struct LiveTransfer: Identifiable, Equatable {
    var id: String
    var title: String
    var detail: String
    var fraction: Double
    var outgoing: Bool
}

/// Everything the main window draws.
struct ScreenData: Equatable {
    var deviceName: String
    var visible: Bool
    var devices: [StageDevice]
    var log: [LogEntry]
    var pocket: Batch?
    var shelf: [Batch]
    var live: [LiveTransfer]

    var subtitle: String {
        let flying = live.count
        let around = devices.filter { $0.reach != .offline }.count
        let a = flying > 0 ? "\(flying) in flight · " : ""
        return a + "\(around) device\(around == 1 ? "" : "s") around"
    }

    /// Average progress of everything you are sending, or nil when idle.
    var sending: Double? {
        let flowing = devices.compactMap(\.progress)
        return flowing.isEmpty ? nil : flowing.reduce(0, +) / Double(flowing.count)
    }
}

extension ScreenData {
    /// The devices and history from the design, for looking at the UI
    /// without other devices around.
    static let demo = ScreenData(
        deviceName: "MacBook Pro",
        visible: true,
        devices: [
            StageDevice(id: "iphone", name: "My iPhone", detail: "iPhone · Wi-Fi", icon: .phone, ring: .near, angle: -145, reach: .lan),
            StageDevice(id: "pixel", name: "Pixel 9", detail: "Android · Wi-Fi", icon: .phone, ring: .near, angle: -35, reach: .lan),
            StageDevice(id: "desk", name: "DESKTOP-7K2", detail: "Windows · Wi-Fi", icon: .desktop, ring: .near, angle: 35, reach: .lan),
            StageDevice(id: "tab", name: "Galaxy Tab", detail: "LocalSend · Wi-Fi", icon: .tablet, ring: .near, angle: 145, reach: .lan),
            StageDevice(id: "mini", name: "Studio Mac mini", detail: "Office", icon: .mini, ring: .far, angle: -70, reach: .direct,
                        progress: 0.38, speed: "38 MB/s"),
            StageDevice(id: "homepc", name: "Home PC", detail: "Behind 2 NATs · Relay", icon: .desktop, ring: .far, angle: -10, reach: .relay),
            StageDevice(id: "ipad", name: "Old iPad", detail: "Seen 3 days ago · Offline", icon: .tablet, ring: .far, angle: 190, reach: .offline),
        ],
        log: [
            LogEntry(id: "1", title: "Holiday.zip", detail: "to My iPhone · LAN · 1.1 GB", when: "2 min", way: .out),
            LogEntry(id: "2", title: "Scan 0412.pdf", detail: "from Home PC · Relay → Direct", when: "Yesterday", way: .in),
            LogEntry(id: "3", title: "3 photos", detail: "from Pixel 9 · LAN", when: "Mon", way: .in),
        ],
        pocket: Batch(id: "launch", name: "Launch kit", meta: "3 files · 1.4 GB", kinds: ["MOV", "PDF", "DOC"], sentTo: 0),
        shelf: [Batch(id: "pa", name: "Project Assets", meta: "212 files · 3.2 GB", kinds: ["AI", "PNG", "ZIP"], sentTo: 1)],
        live: [LiveTransfer(id: "t1", title: "Studio Mac mini", detail: "Project Assets · 38 MB/s · Direct", fraction: 0.38, outgoing: true)]
    )
}

extension AppModel {
    /// The main window's view of live core state.
    var screen: ScreenData {
        let near = peers.enumerated().map { i, peer in
            let step = 360.0 / Double(max(peers.count, 4))
            return StageDevice(
                id: peer.id, name: peer.name, detail: "\(peer.kind.label) · Wi-Fi", icon: peer.kind.stageIcon,
                ring: .near, angle: -145 + Double(i) * step, reach: .lan,
                progress: transfers.first { $0.peerName == peer.name && $0.outcome == nil }.map(\.fraction)
            )
        }
        let live = transfers.filter { $0.outcome == nil }.map {
            LiveTransfer(id: $0.id, title: $0.peerName, detail: $0.route.label, fraction: $0.fraction, outgoing: $0.direction == .outgoing)
        }
        let log = transfers.filter { $0.outcome != nil }.prefix(6).map {
            LogEntry(id: $0.id, title: $0.direction == .outgoing ? "To \($0.peerName)" : "From \($0.peerName)",
                     detail: ByteCountFormatter.string(fromByteCount: Int64($0.total), countStyle: .file),
                     when: "Now", way: $0.direction == .outgoing ? .out : .in)
        }
        return ScreenData(deviceName: "This Mac", visible: true, devices: near, log: Array(log),
                          pocket: nil, shelf: [], live: live)
    }
}

extension DeviceKind {
    var label: String {
        switch self {
        case .mac: "Mac"
        case .iphone: "iPhone"
        case .ipad: "iPad"
        case .androidPhone: "Android"
        case .androidTablet: "Android tablet"
        case .windowsPc: "Windows"
        case .linux: "Linux"
        case .unknown: "Device"
        }
    }

    var stageIcon: StageDevice.Icon {
        switch self {
        case .mac: .laptop
        case .iphone, .androidPhone: .phone
        case .ipad, .androidTablet: .tablet
        case .windowsPc, .linux: .desktop
        case .unknown: .laptop
        }
    }
}
