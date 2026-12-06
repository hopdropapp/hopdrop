import Foundation
import HopdropCore
import Observation
import ServiceManagement

/// Congestion control for uploads.
enum CongestionControl: String, CaseIterable, Identifiable {
    case bbr, cubic, brutal
    var id: String { rawValue }

    var label: String {
        switch self {
        case .bbr: "BBR"
        case .cubic: "Cubic"
        case .brutal: "Brutal"
        }
    }

    var summary: String {
        switch self {
        case .bbr: String(localized: "Fast and fair. Recommended.")
        case .cubic: String(localized: "Gentle. For old routers.")
        case .brutal: String(localized: "Fixed rate, ignores loss. Can slow others.")
        }
    }
}

/// How far Hopdrop reaches.
enum ReachMode: String, CaseIterable, Identifiable {
    case everywhere, localOnly
    var id: String { rawValue }
}

/// Who can see this Mac.
enum Visibility: Int, CaseIterable, Identifiable {
    case everyone, paired, hidden
    var id: Int { rawValue }

    var label: String {
        switch self {
        case .everyone: String(localized: "Visible to everyone")
        case .paired: String(localized: "Paired devices only")
        case .hidden: String(localized: "Hidden", comment: "Visibility option: no one can find this Mac")
        }
    }

    var summary: String {
        switch self {
        case .everyone: String(localized: "Anyone nearby can send to you")
        case .paired: String(localized: "Only your paired devices see you")
        case .hidden: String(localized: "No one can find you")
        }
    }
}

/// A folder received files can go to, remembered across launches.
struct SavedFolder: Codable, Equatable, Identifiable {
    var path: String
    /// Security-scoped bookmark for folders outside Downloads.
    var bookmark: Data?

    var id: String { path }
    var url: URL { URL(filePath: path) }

    /// The path under the home folder, like "Downloads" or "Pictures/Lina wedding".
    var label: String {
        let home = URL.homeDirectory.resolvingSymlinksInPath().path(percentEncoded: false)
        let p = url.resolvingSymlinksInPath().path(percentEncoded: false)
        if p.hasPrefix(home) {
            let rest = p.dropFirst(home.count).trimmingCharacters(in: CharacterSet(charactersIn: "/"))
            return rest.isEmpty ? String(localized: "Home", comment: "Label for the home folder") : rest
        }
        return url.lastPathComponent
    }

    static let downloads = SavedFolder(path: URL.downloadsDirectory.resolvingSymlinksInPath().path(percentEncoded: false))
}

/// The languages Hopdrop lists, by their own names.
let supportedLanguages: [(code: String, name: String)] = [
    ("en", "English"), ("zh-Hans", "简体中文"), ("zh-Hant", "繁體中文"), ("es", "Español"), ("fr", "Français"),
    ("de", "Deutsch"), ("ja", "日本語"), ("pt-BR", "Português (Brasil)"),
]

/// Everything on the back of the window, kept across launches.
@Observable
final class AppSettings {
    /// A language code, or nil to follow macOS.
    var language: String? {
        didSet {
            save(language, "language")
            Self.applyLanguage(language)
        }
    }
    /// The folder received files start in; nil means the last one used.
    var saveTo: String? { didSet { save(saveTo, "saveTo") } }
    /// Recently used folders, most recent first.
    var folders: [SavedFolder] { didSet { saveFolders() } }

    var showInMenuBar: Bool { didSet { save(showInMenuBar, "menuBar") } }
    var openAtLogin: Bool { didSet { applyOpenAtLogin() } }
    var shareMenu: Bool { didSet { save(shareMenu, "shareMenu") } }
    var autoAcceptPaired: Bool { didSet { save(autoAcceptPaired, "autoAccept") } }

    var reach: ReachMode { didSet { save(reach.rawValue, "reach") } }
    /// Let file data go through the relay when there's no direct path. The
    /// relay helps find addresses and punch through NATs either way.
    var relayFallback: Bool { didSet { save(relayFallback, "relay") } }
    /// Relays of your own ("https://relay.example.com"); empty for n0's public ones.
    var relayURLs: [String] { didSet { save(relayURLs, "relays") } }
    var bypassVPN: Bool { didSet { save(bypassVPN, "bypassVPN") } }
    var portMapping: Bool { didSet { save(portMapping, "upnp") } }
    var localSend: Bool { didSet { save(localSend, "localSend") } }

    var congestion: CongestionControl { didSet { save(congestion.rawValue, "cc") } }
    var circuitBreaker: Bool { didSet { save(circuitBreaker, "breaker") } }
    /// Upload limit in MB/s; 100 means no limit.
    var uploadLimit: Double { didSet { save(uploadLimit, "upload") } }

    /// Glass transparency, 0…100.
    var glassTransparency: Double { didSet { save(glassTransparency, "glassT") } }
    /// Glass blur radius in points, 0…40.
    var glassBlur: Double { didSet { save(glassBlur, "glassB") } }

    var visibility: Visibility { didSet { save(visibility.rawValue, "visibility") } }

    private let defaults: UserDefaults

    init(defaults: UserDefaults = .standard) {
        self.defaults = defaults
        func bool(_ key: String, _ fallback: Bool) -> Bool {
            defaults.object(forKey: "settings." + key) as? Bool ?? fallback
        }
        language = defaults.string(forKey: "settings.language")
        saveTo = defaults.string(forKey: "settings.saveTo")
        folders = (defaults.data(forKey: "settings.folders")).flatMap { try? JSONDecoder().decode([SavedFolder].self, from: $0) }
            ?? [.downloads]
        showInMenuBar = bool("menuBar", true)
        openAtLogin = SMAppService.mainApp.status == .enabled
        shareMenu = bool("shareMenu", true)
        autoAcceptPaired = bool("autoAccept", true)
        reach = defaults.string(forKey: "settings.reach").flatMap(ReachMode.init(rawValue:)) ?? .everywhere
        relayFallback = bool("relay", true)
        relayURLs = defaults.stringArray(forKey: "settings.relays") ?? []
        bypassVPN = bool("bypassVPN", true)
        portMapping = bool("upnp", true)
        localSend = bool("localSend", true)
        congestion = defaults.string(forKey: "settings.cc").flatMap(CongestionControl.init(rawValue:)) ?? .bbr
        circuitBreaker = bool("breaker", true)
        uploadLimit = defaults.object(forKey: "settings.upload") as? Double ?? 80
        glassTransparency = defaults.object(forKey: "settings.glassT") as? Double ?? 50
        glassBlur = defaults.object(forKey: "settings.glassB") as? Double ?? 20
        visibility = Visibility(rawValue: defaults.integer(forKey: "settings.visibility")) ?? .everyone
    }

    /// Where an incoming transfer starts out.
    var defaultFolder: SavedFolder {
        if let saveTo, let f = folders.first(where: { $0.path == saveTo }) { return f }
        return folders.first ?? .downloads
    }

    /// Makes the app's bundle look up `code` first from its next launch on,
    /// or follow macOS again for nil. A running app keeps its language.
    static func applyLanguage(_ code: String?) {
        if let code {
            UserDefaults.standard.set([code], forKey: "AppleLanguages")
        } else {
            UserDefaults.standard.removeObject(forKey: "AppleLanguages")
        }
    }

    var languageName: String {
        guard let language else { return String(localized: "Follow System") }
        return supportedLanguages.first { $0.code == language }?.name ?? "English"
    }

    var uploadText: String { uploadLimit >= 100 ? String(localized: "No limit") : "\(Int(uploadLimit)) MB/s" }

    /// Puts a folder first in the recent list.
    func remember(_ folder: SavedFolder) {
        folders = [folder] + folders.filter { $0.path != folder.path }.prefix(4)
    }

    /// Drops a folder from the recent list. The folder itself is untouched.
    func forget(_ folder: SavedFolder) {
        let left = folders.filter { $0.path != folder.path }
        folders = left.isEmpty ? [.downloads] : left
        if saveTo == folder.path { saveTo = nil }
    }

    private func save(_ value: Any?, _ key: String) {
        defaults.set(value, forKey: "settings." + key)
    }

    private func saveFolders() {
        defaults.set(try? JSONEncoder().encode(folders), forKey: "settings.folders")
    }

    private func applyOpenAtLogin() {
        let service = SMAppService.mainApp
        do {
            if openAtLogin, service.status != .enabled { try service.register() }
            if !openAtLogin, service.status == .enabled { try service.unregister() }
        } catch {
            // Registration can fail outside /Applications; the switch shows the real state next launch.
        }
    }
}

// MARK: - Core settings

extension AppSettings {
    /// The settings the core runs with.
    var coreSettings: NetworkSettings {
        NetworkSettings(
            visibility: visibility.core,
            localOnly: reach == .localOnly,
            relayFallback: relayFallback,
            relayUrls: relayURLs,
            bypassVpn: bypassVPN,
            portMapping: portMapping,
            localSend: localSend,
            congestion: congestion.core,
            circuitBreaker: circuitBreaker,
            uploadLimit: uploadLimit >= 100 ? 0 : UInt64(uploadLimit * 1_000_000)
        )
    }
}

extension Visibility {
    var core: HopdropCore.Visibility {
        switch self {
        case .everyone: .everyone
        case .paired: .myDevices
        case .hidden: .hidden
        }
    }
}

extension CongestionControl {
    var core: Congestion {
        switch self {
        case .bbr: .bbr
        case .cubic: .cubic
        case .brutal: .brutal
        }
    }
}
