import AppKit
import HopdropCore
import Observation
import SwiftUI

// MARK: - What the window shows

/// How a device is reached right now.
enum Reach: String, Codable {
    case lan, direct, relay, offline

    var label: String {
        switch self {
        case .lan: String(localized: "LAN", comment: "How a transfer went: over the local network")
        case .direct: String(localized: "Direct", comment: "How a device is reached: a direct connection, no relay")
        case .relay: String(localized: "Relay", comment: "How a device is reached: through a public relay")
        case .offline: String(localized: "Offline", comment: "A device that can’t be reached right now")
        }
    }

    var route: String {
        switch self {
        case .lan: String(localized: "LAN", comment: "How a transfer went: over the local network")
        case .direct: String(localized: "Direct", comment: "How a device is reached: a direct connection, no relay")
        case .relay: String(localized: "Relay", comment: "How a device is reached: through a public relay")
        case .offline: String(localized: "Offline", comment: "A device that can’t be reached right now")
        }
    }
}

enum DeviceIcon: String, Codable {
    case phone, tablet, laptop, desktop, mini

    var symbol: String {
        switch self {
        case .phone: "iphone"
        case .tablet: "ipad"
        case .laptop: "laptopcomputer"
        case .desktop: "desktopcomputer"
        case .mini: "macmini"
        }
    }
}

enum Ring { case near, far }

/// A device Hopdrop knows about.
struct Device: Identifiable, Equatable {
    var id: String
    var name: String
    var icon: DeviceIcon
    var ring: Ring
    /// Position on the ring in degrees, 0 = right, 90 = bottom.
    var angle: Double
    /// What it is, or where: "iPhone", "Office", "Behind 2 NATs".
    var kind: String
    var reach: Reach
    var paired = false
    var localSend = false
    /// Someone else's device that happens to be on the network.
    var stranger = false
    var recent = false
    /// Devices of one person are grouped on a crowded ring.
    var owner: String?
}

/// Files or a piece of text waiting to be sent: in the pocket, or on the shelf.
struct Batch: Identifiable, Equatable {
    enum Kind { case files, text }

    var id: String
    var kind: Kind = .files
    var name: String
    var files = 1
    var bytes: Int64 = 0
    /// Up to three file types, for the fanned cards.
    var exts: [String]
    var text: String?
    var urls: [URL] = []
    /// Whether `urls` came from an open panel and need security-scoped access.
    var scoped = false
    /// Devices this batch went to.
    var sentTo: [String] = []
    var note: String?

    var meta: String {
        if let note { return note }
        if kind == .text { return String(localized: "\(text?.count ?? 0) characters · text") }
        return String(localized: "\(files) files · \(Format.bytes(bytes))")
    }

    var size: String { kind == .text ? String(localized: "text", comment: "Size column of a text item") : Format.bytes(bytes) }
}

/// Something flying to or from a device.
struct Flight: Identifiable, Equatable {
    var id: String
    var deviceID: String
    var outgoing: Bool
    var title: String
    var meta: String
    var batch: Batch?
    /// 0…100.
    var progress: Double
    var reach: Reach
    var paused = false
    var done = false {
        didSet { if done && !oldValue { doneAt = .now } }
    }
    /// When it finished, landed or not.
    private(set) var doneAt: Date?
    /// Set when it ended without landing.
    var failure: String?
    /// Stopped on this Mac; set together with `failure`.
    var cancelled = false
    /// Demo: ticks left until the other side accepts. Live: 1 while waiting.
    var asking = 0
    var folder: String?
    var ticks = 0
    /// Live speed in bytes per second.
    var rate: Double?

    var flowing: Bool { !done && !paused && asking == 0 }

    /// A short word for how it ended badly: Declined, Cancelled or Failed.
    var failureTitle: String? {
        guard let failure else { return nil }
        let declined = String(localized: "Declined", comment: "A transfer the other side said no to")
        let cancelled = String(localized: "Cancelled", comment: "A transfer that was stopped")
        return failure == declined || failure == cancelled ? failure
            : String(localized: "Failed", comment: "A transfer that ended with an error")
    }

    /// The reason, when it says more than the title.
    var failureDetail: String? {
        failure == failureTitle ? nil : failure
    }
}

/// One record in History.
struct HistoryEntry: Identifiable, Codable, Equatable {
    var id: String
    var outgoing: Bool
    var isText: Bool
    var title: String
    var text: String?
    var deviceName: String
    var detail: String
    var folder: String?
    var how: String
    var date: Date
    /// Files on disk, for Open and Show in Finder.
    var paths: [String] = []
}

/// Someone asking to send you something.
struct Knock: Equatable {
    struct Item: Identifiable, Equatable {
        var id = UUID()
        var name: String
        var detail: String
        /// A note rather than a file.
        var isText = false
    }

    var id: String
    var deviceName: String
    var owner: String?
    var icon: DeviceIcon
    var items: [Item]
    var summary: String
    var safetyNumber: String?
    var texts: [String] = []
}

/// What the card beside the orbit shows.
enum Lane: Equatable {
    case log, history, crowd, me, invite, incoming, detail
}

/// A question asked before something is removed.
enum Confirmation: Equatable {
    case pocket(name: String)
    case shelfItem(id: String, name: String)
    case shelfAll(count: Int)
    case historyItem(id: String, name: String, isText: Bool)
    case historyAll(count: Int)
    case forgetDevice(id: String, name: String)
    /// The batch already went to this device: send a second copy?
    case sendAgain(deviceID: String, deviceName: String, batchID: String, batchName: String)
    /// Restart now in the language just picked.
    case relaunch(language: String)

    var title: String {
        switch self {
        case .pocket(let name):
            String(localized: "Remove “\(name.trimmingCharacters(in: CharacterSet(charactersIn: "“”")))” from your pocket?")
        case .shelfItem(_, let name):
            String(localized: "Remove “\(name.trimmingCharacters(in: CharacterSet(charactersIn: "“”")))” from the shelf?")
        case .shelfAll: String(localized: "Clear the shelf?")
        case .historyItem(_, let name, _):
            String(localized: "Remove “\(name.trimmingCharacters(in: CharacterSet(charactersIn: "“”")))” from history?")
        case .historyAll: String(localized: "Clear all history?")
        case .forgetDevice(_, let name): String(localized: "Forget \(name)?")
        case .sendAgain(_, let device, _, let batch):
            String(localized: "Send “\(batch.trimmingCharacters(in: CharacterSet(charactersIn: "“”")))” to \(device) again?")
        case .relaunch(let language): String(localized: "Restart in \(language)?")
        }
    }

    var body: String {
        switch self {
        case .pocket, .shelfItem: String(localized: "Anything already sent keeps going. You can still find it in History.")
        case .shelfAll(let n):
            String(localized: "\(n) batches will be removed. Transfers keep going and History keeps them.")
        case .historyItem(_, _, let isText):
            isText ? String(localized: "Only the record goes. This can’t be undone.")
                : String(localized: "Only the record goes. The file stays where it was saved. This can’t be undone.")
        case .historyAll(let n):
            String(localized: "\(n) records will be removed. Received files stay where they are. This can’t be undone.")
        case .forgetDevice:
            String(localized: "It will have to ask before sending, and you’ll need a new code to reach it from afar. Pair again any time.")
        case .sendAgain:
            String(localized: "It already went there. Sending again makes a second copy on their side.")
        case .relaunch:
            String(localized: "Hopdrop opens again right away. Anything in flight stops and can be sent again.")
        }
    }

    var symbol: String {
        switch self {
        case .relaunch: "globe"
        case .sendAgain: "arrow.clockwise"
        default: "trash"
        }
    }

    /// Removes or forgets something, so the dialog warns; sending again doesn't.
    var destructive: Bool {
        if case .sendAgain = self { return false }
        return true
    }

    var action: String {
        switch self {
        case .pocket, .shelfItem, .historyItem: String(localized: "Remove", comment: "Button that removes an item from the shelf or history")
        case .shelfAll: String(localized: "Clear shelf")
        case .historyAll: String(localized: "Clear history")
        case .forgetDevice: String(localized: "Forget", comment: "Button that unpairs a device")
        case .relaunch: String(localized: "Restart")
        case .sendAgain: String(localized: "Send again")
        }
    }
}

enum Format {
    static func bytes(_ n: Int64) -> String {
        ByteCountFormatter.string(fromByteCount: n, countStyle: .file)
    }

    static func rate(_ bytesPerSecond: Double) -> String {
        bytes(Int64(bytesPerSecond)) + "/s"
    }

    /// "2 min", "1 h", "Yesterday", "Mon", "Nov 28".
    static func when(_ date: Date, now: Date = .now) -> String {
        let s = now.timeIntervalSince(date)
        if s < 60 { return String(localized: "now", comment: "History time of something that just happened") }
        if s < 3600 { return String(localized: "\(Int(s / 60)) min", comment: "Minutes ago, short") }
        let cal = Calendar.current
        if cal.isDateInToday(date) { return String(localized: "\(Int(s / 3600)) h", comment: "Hours ago, short") }
        if cal.isDateInYesterday(date) { return String(localized: "Yesterday") }
        if s < 6 * 86400 { return date.formatted(.dateTime.weekday(.abbreviated)) }
        return date.formatted(.dateTime.month(.abbreviated).day())
    }
}

// MARK: - The store

/// Everything the window and the menu bar show, and every action on it.
///
/// In demo mode the store plays the design's scenario: fixed devices and
/// simulated transfers. Otherwise it mirrors the Rust core through `AppModel`.
@Observable
final class Store {
    let look: LookSettings
    let settings: AppSettings
    let model: AppModel
    private(set) var demo: Bool

    // Orbit
    var devices: [String: Device] = [:]
    /// Devices on the ring, in order.
    var ringIDs: [String] = []
    var crowded = false
    var pins: [String] = []
    var crowdQuery = ""
    /// nil, "off", or "owner:<name>".
    var crowdFilter: String?

    // Lane
    var lane: Lane = .log
    var detailID: String?
    var meTab = 0
    var invTab = 0
    var rxInput = "" {
        didSet {
            if rxInput != oldValue {
                rxReply = false
                alreadyPaired = nil
            }
        }
    }
    var rxReply = false
    var replyInput = ""
    var copied: String?
    var inviteExpiry = Date.now.addingTimeInterval(582)

    // Pocket and shelf
    var pocket: Batch?
    var shelf: [Batch] = []
    var textOpen = false
    var textDraft = ""
    var shelfOpen = false
    /// Where the shelf's "all" tile sits in the window, so the shelf popover
    /// grows out of it and shrinks back into it.
    var shelfTileFrame: CGRect = .zero
    var nudge = 0
    private var batchCounter = 1

    // History
    var history: [HistoryEntry] = [] { didSet { if !demo { saveHistory() } } }
    var historyTab = 0

    /// Updates from GitHub releases (Settings › About).
    let updates = Updates()

    // Flights
    var flights: [Flight] = []
    /// Finished transfers taken out of the dock; History still has them.
    @ObservationIgnored var clearedFlights: Set<String> = []
    @ObservationIgnored private var sweepTask: Task<Void, Never>?

    // Visitors
    var knock: Knock?
    var keepVisitor = true
    var inFolder: SavedFolder?
    var samState: SamState = .none
    var linaPaired = false

    // Live codes
    /// This Mac's open invite: words, link and manual code from the core.
    var liveInvite: Invite?
    var inviteBusy = false
    /// When making an invite last failed, so it isn't retried in a loop.
    @ObservationIgnored var inviteFailedAt = Date.distantPast
    /// Waiting on a code we entered: the lookup, then their yes or no.
    var redeeming = false
    /// Finding out whether the code is a device paired already, before using it.
    var checkingCode = false
    /// The paired device the code turned out to be: nothing to do, so the app says so.
    var alreadyPaired: String?
    /// While redeeming: the digits the other screen shows, once they are known.
    var redeemSafetyNumber: String?
    /// Our reply to someone's hd1 code.
    var liveReply: String?
    /// Pairing requests already put in front of the person.
    @ObservationIgnored var seenPairRequests: Set<String> = []
    /// A device to hand the pocket to once its pairing lands.
    @ObservationIgnored var sendAfterPairing: String?

    enum SamState { case none, asking, paired }

    // Chrome
    var toast: String?
    var confirm: Confirmation?
    var visOpen = false
    /// Width of the visibility button, so the pills can line up under it.
    var visButtonWidth: CGFloat = 160
    var flipped = false
    var settingsTab = 0
    var query = "" { didSet { if query != oldValue { cmdIndex = 0 } } }
    var cmdOpen = false
    /// Where the ⌘K list is in the window, so a click outside it can close it.
    @ObservationIgnored var cmdListFrame: CGRect = .zero
    var cmdIndex = 0
    /// Bumped to move keyboard focus into the search field.
    var focusSearch = 0
    var quickOpen = false

    private var toastTask: Task<Void, Never>?
    private var copyTask: Task<Void, Never>?
    var tickTask: Task<Void, Never>?
    @ObservationIgnored private var lastCoreSettings: NetworkSettings

    init(look: LookSettings, settings: AppSettings, model: AppModel, demo: Bool) {
        self.look = look
        self.settings = settings
        self.model = model
        self.demo = demo
        self.lastCoreSettings = settings.coreSettings
        if demo { seedDemo() } else { loadHistory() }
        updates.say = { [weak self] in self?.say($0) }
        followModel()
        followCoreSettings()
        if !demo { sync() }
        sweepTask = Task { [weak self] in
            while !Task.isCancelled {
                try? await Task.sleep(for: .seconds(5))
                self?.sweepLanded()
            }
        }
    }

    /// Mirrors core events into the store even while no window is open.
    private func followModel() {
        withObservationTracking {
            _ = model.revision
        } onChange: { [weak self] in
            Task { @MainActor [weak self] in
                guard let self else { return }
                self.followModel()
                if !self.demo { self.sync() }
            }
        }
    }

    /// Pushes setting changes (from the window or menu bar) to the core.
    private func followCoreSettings() {
        let current = withObservationTracking {
            settings.coreSettings
        } onChange: { [weak self] in
            Task { @MainActor [weak self] in
                self?.followCoreSettings()
            }
        }
        guard current != lastCoreSettings else { return }
        lastCoreSettings = current
        guard !demo else { return }
        Task { await model.update(current) }
    }

    var traits: StyleTraits { look.style.traits }
    var verb: String { traits.verb }
    var verbLower: String { traits.verb.lowercased() }

    /// Switches between the design's scenario and the live core.
    func setDemo(_ on: Bool) {
        guard on != demo else { return }
        demo = on
        tickTask?.cancel()
        flights = []
        pocket = nil
        shelf = []
        knock = nil
        lane = .log
        crowded = false
        if on {
            seedDemo()
        } else {
            devices = [:]
            ringIDs = []
            loadHistory()
            sync()
        }
    }

    // MARK: Messages

    /// "Relay · n0 public", or "Relay · yours" with relays of your own.
    var relayLabel: String {
        settings.relayURLs.isEmpty ? String(localized: "Relay · n0 public") : String(localized: "Relay · yours")
    }

    /// Plays a sound in the current style's timbre.
    func chime(_ cue: Cue) {
        Sound.style = look.style
        Sound.play(cue)
    }

    func say(_ text: LocalizedStringResource) {
        toastTask?.cancel()
        toast = String(localized: text)
        toastTask = Task { [weak self] in
            try? await Task.sleep(for: .seconds(3.2))
            guard !Task.isCancelled else { return }
            self?.toast = nil
        }
    }

    /// Puts text on the clipboard and flips the button to "Copied ✓".
    func copy(_ text: String, key: String, message: String) {
        NSPasteboard.general.clearContents()
        NSPasteboard.general.setString(text, forType: .string)
        copied = key
        chime(.copy)
        say(.verbatim(message))
        copyTask?.cancel()
        copyTask = Task { [weak self] in
            try? await Task.sleep(for: .seconds(1.6))
            guard !Task.isCancelled else { return }
            self?.copied = nil
        }
    }

    func copyLabel(_ key: String) -> String {
        copied == key ? String(localized: "Copied ✓") : String(localized: "Copy", comment: "Button that copies text")
    }

    // MARK: Lookups

    func device(_ id: String) -> Device? { devices[id] }
    func name(of id: String) -> String { devices[id]?.name ?? String(localized: "Unknown device") }

    func lastFlight(for id: String) -> Flight? { flights.last { $0.deviceID == id } }

    var liveFlights: [Flight] { flights.filter { !$0.done } }

    /// Average progress of everything flowing, 0…100, or nil when nothing is.
    var totalProgress: Double? {
        let f = liveFlights.filter { $0.asking == 0 }
        guard !f.isEmpty else { return nil }
        return f.map(\.progress).reduce(0, +) / Double(f.count)
    }

    var detailFlight: Flight? { flights.first { $0.id == detailID } }

    /// The lane to actually show, falling back to the log when its subject is gone.
    var shownLane: Lane {
        if lane == .detail && detailFlight == nil { return .log }
        if lane == .incoming && knock == nil { return .log }
        return lane
    }

    func isBlocked(_ d: Device) -> Bool {
        (settings.reach == .localOnly && d.ring == .far)
            || (settings.reach == .everywhere && !settings.relayFallback && d.reach == .relay)
    }

    func isUnavailable(_ d: Device) -> Bool {
        d.reach == .offline || (d.localSend && !settings.localSend) || isBlocked(d)
    }

    var visibleCount: Int { ringIDs.filter { devices[$0]?.reach != .offline }.count }

    /// The window subtitle: "1 in flight · 6 devices around".
    var subtitle: String {
        var parts: [String] = []
        if settings.reach == .localOnly {
            parts.append(String(localized: "This Wi‑Fi only"))
        } else if liveFlights.contains(where: { $0.reach == .relay }) {
            parts.append(String(localized: "Using public relay"))
        } else if !settings.relayFallback {
            parts.append(String(localized: "Direct only"))
        }
        if !liveFlights.isEmpty { parts.append(String(localized: "\(liveFlights.count) in flight")) }
        let n = visibleCount
        parts.append(String(localized: "\(n) devices around"))
        return parts.joined(separator: " · ")
    }

    var deviceName: String { demo ? "MacBook Pro" : model.deviceName }

    // MARK: Lanes

    func open(_ lane: Lane) {
        self.lane = lane
        flipped = false
        cmdOpen = false
        query = ""
        quickOpen = false
    }

    func toggle(_ lane: Lane) { self.lane = self.lane == lane ? .log : lane }
    func closeLane() { lane = .log }

    func openDetail(_ id: String) {
        detailID = id
        open(.detail)
    }

    // MARK: Pocket

    /// Makes a batch the pocket; whatever was in the pocket moves to the shelf.
    func activate(_ batch: Batch) {
        let all = ([pocket].compactMap { $0 } + shelf)
        let found = all.first { $0.id == batch.id } ?? batch
        pocket = found
        shelf = Array(all.filter { $0.id != found.id }.prefix(12))
    }

    private func nextKey(_ prefix: String) -> String {
        batchCounter += 1
        return "\(prefix)\(batchCounter)"
    }

    /// Files from an open panel, a drop or the clipboard.
    func addFiles(_ urls: [URL], scoped: Bool = false, note: String? = nil) {
        guard !urls.isEmpty else { return }
        let stats = FileStats(urls)
        if var p = pocket, p.kind == .files, p.sentTo.isEmpty, note == nil {
            p.urls += urls
            p.files += stats.count
            p.bytes += stats.bytes
            p.exts = Array((p.exts + stats.exts).filter { !$0.isEmpty }.uniqued().prefix(3))
            p.scoped = p.scoped || scoped
            pocket = p
            say("Added \(stats.count) files to \(p.name)")
            return
        }
        let name = urls.count == 1 ? urls[0].lastPathComponent : stats.name
        let b = Batch(id: nextKey("f"), name: name, files: stats.count, bytes: stats.bytes, exts: stats.exts,
                      urls: urls, scoped: scoped, note: note)
        let old = pocket
        activate(b)
        flipped = false
        textOpen = false
        if let old { say("New batch: \(b.name). \(old.name) moved to the shelf.") }
    }

    func chooseFiles() {
        if let p = pocket, p.kind == .text, p.sentTo.isEmpty {
            textDraft = p.text ?? ""
            textOpen = true
            return
        }
        Platform.chooseFiles { [weak self] urls in self?.addFiles(urls, scoped: true) }
    }

    func emptyPocket() {
        if let p = pocket {
            say("\(p.name) moved to the shelf")
            shelf = Array(([p] + shelf).prefix(12))
        }
        pocket = nil
    }

    func openText() {
        textOpen = true
        textDraft = ""
        shelfOpen = false
    }

    func putText() {
        let t = textDraft.trimmingCharacters(in: .whitespacesAndNewlines)
        guard !t.isEmpty else { return }
        let b = textBatch(t)
        textOpen = false
        if let p = pocket, p.kind == .text, p.sentTo.isEmpty {
            pocket = Batch(id: p.id, kind: .text, name: b.name, exts: b.exts, text: t, note: b.note)
            say("Text updated")
            return
        }
        let old = pocket
        activate(b)
        if let old {
            say("Text is in your pocket. \(old.name) moved to the shelf")
        } else {
            say("Text is in your pocket")
        }
    }

    /// A text batch, maybe pasted from the clipboard.
    func textBatch(_ t: String, fromClipboard: Bool = false) -> Batch {
        let short = t.count > 24 ? String(t.prefix(24)) + "…" : t
        let isLink = URL(string: t).map { $0.scheme?.hasPrefix("http") == true } ?? false
        let note: String? = switch (isLink, fromClipboard) {
        case (true, true): String(localized: "Link from the clipboard")
        case (true, false): String(localized: "Link · \(t.count) characters")
        case (false, true): String(localized: "Text from the clipboard · \(t.count) characters")
        case (false, false): nil
        }
        return Batch(id: nextKey("x"), kind: .text, name: "“\(short)”", exts: [isLink ? "URL" : "Aa", "", ""], text: t,
                     note: note)
    }

    /// ⌘V: files, an image or text from the clipboard go into the pocket.
    func paste() {
        let old = pocket
        switch Platform.readPasteboard() {
        case .files(let urls):
            addFiles(urls)
        case .image(let url):
            addFiles([url], note: String(localized: "Image from the clipboard · \(Format.bytes(FileStats([url]).bytes))"))
            pocket?.name = String(localized: "Pasted image")
        case .text(let t):
            activate(textBatch(t, fromClipboard: true))
        case .nothing:
            return say("The clipboard is empty")
        }
        flipped = false
        textOpen = false
        if let old {
            say("Pasted into your pocket. \(old.name) moved to the shelf")
        } else {
            say("Pasted into your pocket")
        }
    }

    // MARK: Shelf

    func pickFromShelf(_ b: Batch) {
        activate(b)
        shelfOpen = false
        say("\(b.name) is back in your pocket")
    }

    func batch(withID id: String) -> Batch? {
        if pocket?.id == id { return pocket }
        if let b = shelf.first(where: { $0.id == id }) { return b }
        return flights.first { $0.id == id }?.batch
    }

    // MARK: Sending

    /// Sends the pocket (or `batch`) to a device.
    func send(to id: String, batch override: Batch? = nil, again: Bool = false) {
        guard let d = devices[id] else { return }
        quickOpen = false
        cmdOpen = false
        query = ""
        flipped = false
        if d.reach == .offline {
            return say("\(d.name) is offline. Hopdrop will retry when it shows up again.")
        }
        if d.localSend && !settings.localSend { return say("Turn on LocalSend compatibility to reach \(d.name)") }
        if settings.reach == .localOnly && d.ring == .far {
            return say("\(d.name) is outside this network. Switch Reach to Everywhere.")
        }
        if settings.reach == .everywhere && !settings.relayFallback && d.reach == .relay {
            return say("\(d.name) can only be reached through a relay. Turn on Relay fallback.")
        }
        guard let b = override ?? pocket else {
            if let running = flights.first(where: { $0.deviceID == id && !$0.done }) {
                return openDetail(running.id)
            }
            nudge += 1
            return say("Your pocket is empty. Add files first.")
        }
        let known = ([pocket].compactMap { $0 } + shelf).first { $0.id == b.id }
        // Still on its way: show it rather than start a second one.
        if let flying = flights.first(where: { $0.deviceID == id && !$0.done && $0.batch?.id == b.id }) {
            openDetail(flying.id)
            return say("\(b.name) is already on its way to \(d.name)")
        }
        // It got there before: a second copy only if asked for, so a stray click doesn't send twice.
        if !again && (known?.sentTo.contains(id) ?? false) {
            confirm = .sendAgain(deviceID: id, deviceName: d.name, batchID: b.id, batchName: b.name)
            return
        }

        let flightID: String
        if demo {
            flightID = "t\(nextKey(""))"
            let f = Flight(id: flightID, deviceID: id, outgoing: true, title: b.name, meta: b.meta, batch: b,
                           progress: b.kind == .text ? 96 : 0, reach: d.reach, asking: d.paired ? 0 : 6)
            flights = Array((flights.filter { !($0.done && $0.deviceID == id) } + [f]).suffix(6))
            startTicking()
        } else {
            guard let id = liveSend(b, to: d) else { return }
            flightID = id
        }

        markSent(b, to: id)
        chime(.send)
        // Sending again goes to someone already counted.
        let n = again ? max(known?.sentTo.count ?? 1, 1) : (known?.sentTo.count ?? 0) + 1
        openDetail(flightID)
        switch (d.paired || !demo, n > 1) {
        case (true, false): say("\(traits.verbing) to \(d.name)")
        case (false, false): say("Asking \(d.name) to accept")
        case (true, true): say("\(traits.verbing) to \(d.name) · \(b.name) is going to \(n) people")
        case (false, true): say("Asking \(d.name) to accept · \(b.name) is going to \(n) people")
        }
    }

    private func markSent(_ b: Batch, to id: String) {
        func mark(_ x: Batch) -> Batch {
            guard x.id == b.id, !x.sentTo.contains(id) else { return x }
            var y = x
            y.sentTo.append(id)
            return y
        }
        let known = ([pocket].compactMap { $0 } + shelf).contains { $0.id == b.id }
        pocket = pocket.map(mark)
        shelf = shelf.map(mark)
        if !known {
            var c = b
            c.sentTo = [id]
            shelf = Array(([c] + shelf).prefix(12))
        }
    }

    /// It didn't get there: the batch no longer counts it as sent, so it can be tried again.
    func unmark(_ f: Flight) {
        guard f.outgoing, let b = f.batch else { return }
        func drop(_ x: Batch) -> Batch {
            guard x.id == b.id, x.sentTo.contains(f.deviceID) else { return x }
            var y = x
            y.sentTo.removeAll { $0 == f.deviceID }
            return y
        }
        pocket = pocket.map(drop)
        shelf = shelf.map(drop)
    }

    // MARK: Finished transfers in the dock

    /// How long a landed transfer stays in the dock. Failed ones stay until cleared.
    private static let landedStays: TimeInterval = 60

    var anyFinished: Bool { flights.contains(where: \.done) }

    /// Takes one finished transfer out of the dock.
    func clearFlight(_ id: String) { clear(flights.filter { $0.id == id && $0.done }) }

    /// Takes every finished transfer out of the dock, landed or not.
    func clearFinished() { clear(flights.filter(\.done)) }

    private func clear(_ which: [Flight]) {
        let ids = Set(which.map(\.id))
        guard !ids.isEmpty else { return }
        clearedFlights.formUnion(ids)
        flights.removeAll { ids.contains($0.id) }
        if lane == .detail, let open = detailID, ids.contains(open) { closeLane() }
    }

    /// Landed transfers leave the dock after a minute, unless their card is open.
    private func sweepLanded() {
        let open = lane == .detail && !flipped ? detailID : nil
        let landed = flights.filter { f in
            f.done && f.failure == nil && f.id != open
                && (f.doneAt.map { -$0.timeIntervalSinceNow > Self.landedStays } ?? false)
        }
        guard !landed.isEmpty else { return }
        withAnimation(.spring(duration: 0.3)) { clear(landed) }
    }

    /// Puts the batch of the shown transfer back in the pocket.
    func sendToOthers() {
        guard let f = detailFlight, let b = f.batch else { return }
        var c = b
        c.sentTo = flights.filter { $0.outgoing && $0.batch?.id == b.id }.map(\.deviceID)
        activate(c)
        lane = .log
        say("\(f.title) is in your pocket. Click more bubbles to \(verbLower) it.")
    }

    /// Transfers that are moving or paused: not asked about, finished, failed or cancelled.
    private var pausable: [Flight] { liveFlights.filter { $0.asking == 0 && $0.failure == nil && !$0.cancelled } }
    var canPauseAll: Bool { !pausable.isEmpty }
    var allPaused: Bool { canPauseAll && pausable.allSatisfy(\.paused) }

    /// Pauses or resumes everything in flight, from the menu bar.
    func setAllPaused(_ paused: Bool) {
        let ids = Set(pausable.map(\.id))
        for i in flights.indices where ids.contains(flights[i].id) && flights[i].paused != paused {
            flights[i].paused = paused
            if !demo {
                if paused { model.pause(id: flights[i].id) } else { model.resume(id: flights[i].id) }
            }
        }
    }

    func togglePause() {
        guard let i = flights.firstIndex(where: { $0.id == detailID }) else { return }
        flights[i].paused.toggle()
        if !demo {
            if flights[i].paused { model.pause(id: flights[i].id) } else { model.resume(id: flights[i].id) }
        }
    }

    func cancelShown() {
        guard let f = detailFlight else { return }
        if !demo { model.cancel(id: f.id) }
        flights.removeAll { $0.id == f.id }
        lane = .log
        say("Cancelled. Partial data was removed.")
    }

    // MARK: Incoming

    func accept() {
        guard let k = knock else { return }
        let folder = inFolder ?? settings.defaultFolder
        settings.remember(folder)
        inFolder = nil
        if demo {
            let id = "t\(nextKey(""))"
            let b = Batch(id: "bw", name: "Wedding Photos", files: 1206, bytes: 18_600_000_000, exts: ["JPG", "RAW", "TXT"])
            flights = Array((flights + [Flight(id: id, deviceID: "lina", outgoing: false, title: "Wedding Photos",
                                               meta: "1,204 files · 18.6 GB", batch: b, progress: 0, reach: .direct,
                                               folder: folder.label)]).suffix(6))
            knock = nil
            linaPaired = keepVisitor
            if !keepVisitor { devices["lina"] = devices["lina"].map { var d = $0; d.paired = false; return d } }
            if !ringIDs.contains("lina") { ringIDs.append("lina") }
            startTicking()
            openDetail(id)
        } else {
            liveAnswer(k, accept: true, folder: folder)
            knock = nil
            lane = .log
        }
        chime(.accept)
        say("Receiving from \(k.deviceName) into \(folder.label)")
    }

    func decline() {
        guard let k = knock else { return }
        if !demo { liveAnswer(k, accept: false, folder: nil) }
        knock = nil
        lane = .log
        say("Declined. Nothing was saved.")
    }

    func chooseIncomingFolder() {
        Platform.chooseFolder { [weak self] folder in
            self?.inFolder = folder
            self?.say("Picked \(folder.label)")
        }
    }

    func chooseDefaultFolder() {
        Platform.chooseFolder { [weak self] folder in
            guard let self else { return }
            settings.remember(folder)
            settings.saveTo = folder.path
            say("Received files now start in \(folder.label)")
        }
    }

    func forgetFolder(_ f: SavedFolder) {
        let wasDefault = settings.saveTo == f.path
        settings.forget(f)
        if inFolder?.path == f.path { inFolder = nil }
        if wasDefault {
            say("\(f.label) removed from recent folders. Back to Last used. The folder itself is untouched.")
        } else {
            say("\(f.label) removed from recent folders. The folder itself is untouched.")
        }
    }

    // MARK: Receive with a code

    enum CodeKind { case empty, words, link, manual, bad }

    var codeKind: CodeKind {
        let v = rxInput.trimmingCharacters(in: .whitespaces).lowercased()
        if v.isEmpty { return .empty }
        if v.hasPrefix("hd1:") { return .manual }
        if v.contains("hopdropapp.github.io/t#") || v.hasPrefix("hopdrop://t/") { return .link }
        let words = v.split(whereSeparator: { " -·.".contains($0) })
        if words.count == 3 && words.allSatisfy({ $0.allSatisfy(\.isLetter) }) { return .words }
        return .bad
    }

    var codeHint: String {
        switch codeKind {
        case .empty: String(localized: "Words, a Hopdrop link or an hd1 code all work here.")
        case .words: String(localized: "Pickup code · looks the sender up on the DHT")
        case .link: String(localized: "Invite link · connects straight to the sender")
        case .manual: String(localized: "Manual code · makes a reply code for them")
        case .bad: String(localized: "That doesn’t look like a code, link or hd1 code")
        }
    }

    func connectCode() {
        switch codeKind {
        case .empty, .bad: return
        case .manual:
            if demo { rxReply = true } else { checkThenConnect(reply: true) }
        case .words, .link:
            if demo {
                rxInput = ""
                startIncoming()
            } else {
                checkThenConnect(reply: false)
            }
        }
    }

    func pasteCode() {
        if let s = NSPasteboard.general.string(forType: .string)?.trimmingCharacters(in: .whitespacesAndNewlines), !s.isEmpty {
            rxInput = s
        } else {
            say("The clipboard has no text")
        }
    }

    func pasteReply() {
        if let s = NSPasteboard.general.string(forType: .string)?.trimmingCharacters(in: .whitespacesAndNewlines), !s.isEmpty {
            replyInput = s
        } else {
            say("The clipboard has no text")
        }
        submitReply()
    }

    /// Takes the reply to our manual code.
    func submitReply() {
        guard replyInput.lowercased().hasPrefix("hd1:") else { return }
        if demo {
            Task { [weak self] in
                try? await Task.sleep(for: .milliseconds(500))
                self?.samState = .asking
            }
        } else {
            acceptReplyLive()
        }
    }

    var inviteCode: String { demo ? "maple river orbit" : liveInvite?.words ?? "…" }
    var inviteLink: String { demo ? "https://hopdropapp.github.io/t#k7p2q9xa" : liveInvite?.link ?? "" }
    var myLink: String { demo ? "https://hopdropapp.github.io/t#m4cbr0x8" : liveInvite?.link ?? "" }
    var manualCode: String {
        demo ? "hd1:eyJrIjoiazdwMnE5eGEiLCJ2NiI6IjI0MGU6M2ExOjo5YyJ9" : liveInvite?.manualCode ?? ""
    }
    var replyCode: String { demo ? "hd1:eyJrIjoibTRjYjByMHgiLCJ2NCI6IjgzLjIxMC40LjE3In0" : liveReply ?? "" }

    /// A long link cut down to its start and end, for showing.
    static func shortLink(_ link: String) -> String {
        let bare = link.replacingOccurrences(of: "https://", with: "")
        guard let hash = bare.firstIndex(of: "#") else { return bare }
        let fragment = bare[bare.index(after: hash)...]
        guard fragment.count > 10 else { return bare }
        return "\(bare[...hash])\(fragment.prefix(4))…\(fragment.suffix(4))"
    }

    /// Who is on the line after using one of our codes.
    struct PairAsk {
        var name: String
        var safetyNumber: String
    }

    var pairAsk: PairAsk? {
        if demo { return samState == .asking ? PairAsk(name: "Sam’s ThinkPad", safetyNumber: "482 913") : nil }
        return model.pairRequests.first.map { PairAsk(name: $0.peer.name, safetyNumber: $0.safetyNumber) }
    }

    func approvePairing() {
        if demo { approveSam() } else { answerPairingLive(true) }
    }

    func denyPairing() {
        if demo { denySam() } else { answerPairingLive(false) }
    }

    func approveSam() {
        samState = .paired
        chime(.paired)
        if !ringIDs.contains("sam") { ringIDs.append("sam") }
        lane = .log
        if pocket != nil {
            Task { [weak self] in
                try? await Task.sleep(for: .milliseconds(450))
                self?.send(to: "sam")
            }
        } else {
            say("Sam’s ThinkPad joined your orbit")
        }
    }

    func denySam() {
        samState = .none
        say("Not paired. The code is now void.")
    }

    // MARK: History

    /// History, newest first, filtered by the tab.
    var historyRows: [HistoryEntry] {
        history.filter { historyTab == 0 || $0.outgoing == (historyTab == 1) }
    }

    func record(_ f: Flight) {
        let entry = HistoryEntry(
            id: f.id, outgoing: f.outgoing, isText: f.batch?.kind == .text, title: f.title, text: f.batch?.text,
            deviceName: name(of: f.deviceID), detail: f.batch?.size ?? f.meta, folder: f.folder,
            how: f.reach.route, date: .now, paths: f.outgoing ? [] : (f.batch?.urls.map { $0.path(percentEncoded: false) } ?? [])
        )
        history.removeAll { $0.id == entry.id }
        history.insert(entry, at: 0)
    }

    func openEntry(_ h: HistoryEntry) {
        if h.isText {
            NSPasteboard.general.clearContents()
            NSPasteboard.general.setString(h.text ?? h.title, forType: .string)
            return say("Copied to the clipboard")
        }
        if h.outgoing || h.paths.isEmpty { return showEntry(h) }
        let urls = h.paths.map { URL(filePath: $0) }
        if demo || !Platform.open(urls) {
            if let folder = h.folder {
                say("Opened \(h.title) from \(folder)")
            } else {
                say("Opened \(h.title)")
            }
        }
    }

    func showEntry(_ h: HistoryEntry) {
        let urls = h.paths.map { URL(filePath: $0) }
        if !demo, !urls.isEmpty, Platform.reveal(urls) { return }
        if let folder = h.folder {
            say("Shown in Finder · \(folder)")
        } else {
            say("Shown in Finder")
        }
    }

    func resend(_ h: HistoryEntry) {
        let b: Batch
        if h.isText {
            b = textBatch(h.text ?? h.title)
        } else {
            let urls = h.paths.map { URL(filePath: $0) }
            b = Batch(id: "h-\(h.id)", name: h.title, files: max(urls.count, 1), bytes: FileStats(urls).bytes,
                      exts: FileStats(urls).exts, urls: urls, note: h.detail)
        }
        activate(b)
        lane = .log
        say("\(h.title) is in your pocket. Click bubbles to \(verbLower) it.")
    }

    // MARK: Confirmations

    func confirmed() {
        guard let c = confirm else { return }
        confirm = nil
        switch c {
        case .pocket(let name):
            pocket = nil
            say("\(name) removed from your pocket")
        case .shelfItem(let id, let name):
            shelf.removeAll { $0.id == id }
            if shelf.isEmpty { shelfOpen = false }
            say("\(name) removed from the shelf")
        case .shelfAll(let n):
            shelf = []
            shelfOpen = false
            say("Cleared \(n) batches from the shelf. History still has them.")
        case .historyItem(let id, _, let isText):
            history.removeAll { $0.id == id }
            say(isText ? "Removed from history." : "Removed from history. The file stays.")
        case .historyAll:
            history = []
            say("History cleared. Received files stay where they are.")
        case .forgetDevice(let id, let name):
            forgetDevice(id)
            say("\(name) is no longer paired")
        case .sendAgain(let deviceID, _, let batchID, _):
            if let b = batch(withID: batchID) { send(to: deviceID, batch: b, again: true) }
        case .relaunch:
            Platform.relaunch()
        }
    }

    // MARK: Crowd

    func togglePin(_ id: String) {
        let name = name(of: id)
        if pins.contains(id) {
            pins.removeAll { $0 == id }
            say("\(name) goes back to automatic")
        } else {
            pins.append(id)
            say("\(name) stays on the ring")
        }
    }

    func openCrowd(filter: String?) {
        crowdFilter = filter
        crowdQuery = ""
        lane = .crowd
    }

    // MARK: Escape

    /// Closes the topmost thing that is open.
    func escape() {
        if confirm != nil { confirm = nil }
        else if cmdOpen { cmdOpen = false; query = "" }
        else if visOpen { visOpen = false }
        else if textOpen || shelfOpen { textOpen = false; shelfOpen = false }
        else if flipped { flipped = false }
        else if lane != .log { lane = .log }
    }
}

extension Array where Element: Hashable {
    func uniqued() -> [Element] {
        var seen = Set<Element>()
        return filter { seen.insert($0).inserted }
    }
}
