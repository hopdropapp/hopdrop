import Foundation
import Observation
import Sparkle

/// Where an update stands, for the button in Settings › About.
enum UpdateState: Equatable {
    case idle, checking, available, downloading, ready, installing
}

/// Updates from the project's macos-v* GitHub releases, through Sparkle.
///
/// Sparkle reads the feed the release workflow writes, checks each download
/// against the EdDSA signature in it, and replaces the app through its own
/// installer service, which the sandbox needs. Nothing of Sparkle's own UI
/// shows: this is its user driver, and Settings › About draws the state in
/// the app's style, as on Windows.
///
/// With automatic updates on (the default), new versions are found and
/// downloaded in the background and installed when Hopdrop quits; "Restart to
/// update" installs one at once. A build that isn't in an Applications folder,
/// such as one run from Xcode, only checks when asked, and its Update button
/// opens the release page instead.
@Observable
final class Updates: NSObject, SPUUserDriver, SPUUpdaterDelegate {
    private(set) var state: UpdateState = .idle
    /// The newer version, once found, such as "0.2.0".
    private(set) var newVersion: String?
    /// Its release page, for "What’s new".
    private(set) var releasePage: URL?
    /// 0…1 while downloading.
    private(set) var progress: Double = 0
    /// What a check or download just came to, shown on the About page for a few seconds.
    private(set) var note: String?
    /// When Sparkle last looked for a new version.
    private(set) var lastChecked: Date?

    /// Whether this build can update at all: it needs the public key the
    /// release workflow signs with.
    let enabled: Bool
    /// In an Applications folder, as installed; not a build run from Xcode.
    let installed: Bool

    /// Shows a short message in the window.
    @ObservationIgnored var say: (LocalizedStringResource) -> Void = { _ in }
    @ObservationIgnored private var noteTask: Task<Void, Never>?

    @ObservationIgnored private var updater: SPUUpdater?
    @ObservationIgnored private var reply: ((SPUUserUpdateChoice) -> Void)?
    @ObservationIgnored private var installNow: (() -> Void)?
    @ObservationIgnored private var installAfterDownload = false
    /// The button was pressed after Sparkle let go of the update: look again and install it.
    @ObservationIgnored private var installWhenFound = false
    @ObservationIgnored private var manualCheck = false
    @ObservationIgnored private var expected: UInt64 = 0
    @ObservationIgnored private var received: UInt64 = 0

    /// The newest version the person was told is ready, so it's said once.
    private static let noticedKey = "updateNoticed"

    override init() {
        let key = Bundle.main.object(forInfoDictionaryKey: "SUPublicEDKey") as? String ?? ""
        enabled = !key.isEmpty
        let path = Bundle.main.bundleURL.deletingLastPathComponent().standardizedFileURL.path
        // The real home folder: in the sandbox, URL.homeDirectory is the app's container.
        let home = getpwuid(getuid()).map { String(cString: $0.pointee.pw_dir) } ?? NSHomeDirectory()
        installed = path == "/Applications" || path == home + "/Applications"
        super.init()
        guard enabled else { return }
        let updater = SPUUpdater(hostBundle: .main, applicationBundle: .main, userDriver: self, delegate: self)
        do {
            try updater.start()
            self.updater = updater
            automatic = updater.automaticallyChecksForUpdates
            lastChecked = updater.lastUpdateCheckDate
        } catch {
            print("updates: \(error.localizedDescription)")
        }
    }

    /// Check for, and download, new versions on their own.
    var automatic = true {
        didSet {
            guard automatic != oldValue, let updater else { return }
            updater.automaticallyChecksForUpdates = automatic
            updater.automaticallyDownloadsUpdates = automatic
        }
    }

    // MARK: Actions

    /// Looks for a newer version; the result is said either way.
    func check() {
        guard let updater else {
            tell("Updates arrive with the first public release")
            return
        }
        guard state == .idle else { return }
        manualCheck = true
        updater.checkForUpdates()
    }

    /// The button: downloads if needed, then installs and opens Hopdrop again.
    func install() {
        // A build run from Xcode has nothing to replace: show the release instead.
        guard installed else {
            if let releasePage { Platform.browse(releasePage.absoluteString) }
            return
        }
        switch state {
        case .available, .ready:
            if let installNow {
                self.installNow = nil
                state = .installing
                installNow()
            } else if reply != nil {
                installAfterDownload = true
                if state == .ready { state = .installing }
                answer(.install)
            } else {
                installWhenFound = true
                updater?.checkForUpdates()
            }
        default:
            break
        }
    }

    func showReleasePage() {
        if let releasePage { Platform.browse(releasePage.absoluteString) }
    }

    /// Shows a result on the About page, where the window's messages don't show.
    private func tell(_ text: LocalizedStringResource) {
        noteTask?.cancel()
        note = String(localized: text)
        noteTask = Task { [weak self] in
            try? await Task.sleep(for: .seconds(5))
            guard !Task.isCancelled else { return }
            self?.note = nil
        }
    }

    private func answer(_ choice: SPUUserUpdateChoice) {
        let r = reply
        reply = nil
        r?(choice)
    }

    private func found(_ item: SUAppcastItem) {
        newVersion = item.displayVersionString
        releasePage = item.infoURL ?? item.fullReleaseNotesURL ?? item.releaseNotesURL
    }

    /// Said once per version, when it's ready without being asked for.
    private func announceReady() {
        guard let v = newVersion, UserDefaults.standard.string(forKey: Self.noticedKey) != v else { return }
        UserDefaults.standard.set(v, forKey: Self.noticedKey)
        say("Hopdrop \(v) is ready. It installs when you quit, or restart from Settings › About.")
    }

    // MARK: SPUUpdaterDelegate

    /// Builds run from Xcode only check when asked.
    func updater(_ updater: SPUUpdater, mayPerform updateCheck: SPUUpdateCheck) throws {
        if updateCheck == .updatesInBackground && !installed {
            throw NSError(domain: "Hopdrop", code: 1, userInfo: [NSLocalizedDescriptionKey: "not installed"])
        }
    }

    /// Downloaded on its own: it installs when Hopdrop quits, or at once from the button.
    func updater(_ updater: SPUUpdater, willInstallUpdateOnQuit item: SUAppcastItem,
                 immediateInstallationBlock immediateInstallHandler: @escaping () -> Void) -> Bool {
        found(item)
        installNow = immediateInstallHandler
        state = .ready
        announceReady()
        return true
    }

    // MARK: SPUUserDriver

    func show(_ request: SPUUpdatePermissionRequest, reply: @escaping (SUUpdatePermissionResponse) -> Void) {
        // Automatic checks are on by default (Info.plist); nothing to ask.
        reply(SUUpdatePermissionResponse(automaticUpdateChecks: true, sendSystemProfile: false))
    }

    func showUserInitiatedUpdateCheck(cancellation: @escaping () -> Void) {
        state = .checking
    }

    func showUpdateFound(with appcastItem: SUAppcastItem, state: SPUUserUpdateState,
                         reply: @escaping (SPUUserUpdateChoice) -> Void) {
        found(appcastItem)
        lastChecked = .now
        manualCheck = false
        if installWhenFound {
            installWhenFound = false
            installAfterDownload = true
            self.state = state.stage == .notDownloaded ? .downloading : .installing
            reply(.install)
            return
        }
        self.reply = reply
        switch state.stage {
        case .notDownloaded:
            self.state = .available
            if !state.userInitiated, let v = newVersion { say("Hopdrop \(v) is available. Update from Settings › About.") }
        case .downloaded, .installing:
            self.state = .ready
            if !state.userInitiated { announceReady() }
        @unknown default:
            self.state = .available
        }
    }

    func showUpdateReleaseNotes(with downloadData: SPUDownloadData) {}

    func showUpdateReleaseNotesFailedToDownloadWithError(_ error: any Error) {}

    func showUpdateNotFoundWithError(_ error: any Error, acknowledgement: @escaping () -> Void) {
        state = .idle
        lastChecked = .now
        if manualCheck { tell("You’re up to date") }
        manualCheck = false
        acknowledgement()
    }

    func showUpdaterError(_ error: any Error, acknowledgement: @escaping () -> Void) {
        print("updates: \(error.localizedDescription)")
        switch state {
        case .downloading: tell("The update didn’t download. Try again later.")
        case .installing: tell("The update didn’t install. Try again later.")
        default: if manualCheck { tell("Couldn’t check for updates. Try again later.") }
        }
        manualCheck = false
        installAfterDownload = false
        installWhenFound = false
        reply = nil
        state = installNow != nil ? .ready : .idle
        acknowledgement()
    }

    func showDownloadInitiated(cancellation: @escaping () -> Void) {
        state = .downloading
        progress = 0
        expected = 0
        received = 0
    }

    func showDownloadDidReceiveExpectedContentLength(_ expectedContentLength: UInt64) {
        expected = expectedContentLength
    }

    func showDownloadDidReceiveData(ofLength length: UInt64) {
        received += length
        if expected > 0 { progress = min(1, Double(received) / Double(expected)) }
    }

    func showDownloadDidStartExtractingUpdate() {
        progress = 1
    }

    func showExtractionReceivedProgress(_ progress: Double) {}

    func showReady(toInstallAndRelaunch reply: @escaping (SPUUserUpdateChoice) -> Void) {
        if installAfterDownload {
            installAfterDownload = false
            state = .installing
            reply(.install)
        } else {
            self.reply = reply
            state = .ready
        }
    }

    func showInstallingUpdate(withApplicationTerminated applicationTerminated: Bool,
                              retryTerminatingApplication: @escaping () -> Void) {
        state = .installing
    }

    func showUpdateInstalledAndRelaunched(_ relaunched: Bool, acknowledgement: @escaping () -> Void) {
        state = .idle
        acknowledgement()
    }

    func showUpdateInFocus() {}

    func dismissUpdateInstallation() {
        reply = nil
        installAfterDownload = false
        switch state {
        // Still waiting on a button or on quitting: keep showing it.
        case .available, .ready: break
        default: state = installNow != nil ? .ready : .idle
        }
    }
}
