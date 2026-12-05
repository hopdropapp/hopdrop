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
        case .bbr: "Fast and fair. Recommended."
        case .cubic: "Gentle. For old routers."
        case .brutal: "Fixed rate, ignores loss. Can slow others."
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
    case everyone, myDevices, hidden
    var id: Int { rawValue }

    var label: String {
        switch self {
        case .everyone: "Visible to everyone"
        case .myDevices: "My devices only"
        case .hidden: "Hidden"
        }
    }

    var summary: String {
        switch self {
        case .everyone: "Anyone nearby can send to you"
        case .myDevices: "Only your paired devices see you"
        case .hidden: "No one can find you"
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
            return rest.isEmpty ? "Home" : rest
        }
        return url.lastPathComponent
    }

    static let downloads = SavedFolder(path: URL.downloadsDirectory.resolvingSymlinksInPath().path(percentEncoded: false))
}

/// The languages Hopdrop lists, by their own names.
let supportedLanguages: [(code: String, name: String)] = [
    ("en", "English"), ("id", "Bahasa Indonesia"), ("ms", "Bahasa Melayu"), ("cs", "Čeština"), ("da", "Dansk"),
    ("de", "Deutsch"), ("es-ES", "Español (España)"), ("es-419", "Español (Latinoamérica)"), ("fr", "Français"),
    ("it", "Italiano"), ("hu", "Magyar"), ("nl", "Nederlands"), ("nb", "Norsk"), ("pl", "Polski"),
    ("pt-BR", "Português (Brasil)"), ("pt-PT", "Português (Portugal)"), ("ro", "Română"), ("fi", "Suomi"),
    ("sv", "Svenska"), ("vi", "Tiếng Việt"), ("tr", "Türkçe"), ("el", "Ελληνικά"), ("bg", "Български"),
    ("ru", "Русский"), ("uk", "Українська"), ("ar", "العربية"), ("th", "ไทย"), ("ja", "日本語"), ("ko", "한국어"),
    ("zh-Hans", "简体中文"), ("zh-Hant", "繁體中文"),
]

/// Everything on the back of the window, kept across launches.
@Observable
final class AppSettings {
    /// A language code, or nil to follow macOS.
    var language: String? { didSet { save(language, "language") } }
    /// The folder received files start in; nil means the last one used.
    var saveTo: String? { didSet { save(saveTo, "saveTo") } }
    /// Recently used folders, most recent first.
    var folders: [SavedFolder] { didSet { saveFolders() } }

    var showInMenuBar: Bool { didSet { save(showInMenuBar, "menuBar") } }
    var openAtLogin: Bool { didSet { applyOpenAtLogin() } }
    var shareMenu: Bool { didSet { save(shareMenu, "shareMenu") } }
    var autoAcceptMine: Bool { didSet { save(autoAcceptMine, "autoAccept") } }

    var reach: ReachMode { didSet { save(reach.rawValue, "reach") } }
    var relayFallback: Bool { didSet { save(relayFallback, "relay") } }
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
        autoAcceptMine = bool("autoAccept", true)
        reach = defaults.string(forKey: "settings.reach").flatMap(ReachMode.init(rawValue:)) ?? .everywhere
        relayFallback = bool("relay", true)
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

    var languageName: String {
        guard let language else { return "Follow System" }
        return supportedLanguages.first { $0.code == language }?.name ?? "English"
    }

    var uploadText: String { uploadLimit >= 100 ? "No limit" : "\(Int(uploadLimit)) MB/s" }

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
        case .myDevices: .myDevices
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
