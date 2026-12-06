import AppKit

/// AppKit's side of the app: files opened in Hopdrop from the Share menu or
/// the Dock icon, and a main window that goes to the Dock when closed.
final class AppDelegate: NSObject, NSApplicationDelegate {
    /// Takes opened files; set as soon as the store exists.
    static var receive: (([URL]) -> Void)? {
        didSet {
            guard let receive, !waiting.isEmpty else { return }
            receive(waiting)
            waiting = []
        }
    }
    private static var waiting: [URL] = []
    /// The store, for the menu bar item; set before the app finishes launching.
    static weak var store: Store?
    /// Opens the main window when there is none to bring back; set by the window's view.
    static var openMain: (() -> Void)?
    private var menuBar: MenuBarItem?

    func applicationDidFinishLaunching(_ notification: Notification) {
        if let store = Self.store { menuBar = MenuBarItem(store: store) }
    }

    /// All the files of one open, at launch too (SwiftUI's onOpenURL passes
    /// only the first, and misses the one that launched the app).
    func application(_ application: NSApplication, open urls: [URL]) {
        let files = urls.filter(\.isFileURL)
        guard !files.isEmpty else { return }
        if let receive = Self.receive { receive(files) } else { Self.waiting += files }
        Self.showMainWindow()
    }

    /// Brings the main window back from the Dock, or forward.
    static func showMainWindow() {
        if let window = NSApp.windows.first(where: { DockOnClose.isMain($0) }) {
            if window.isMiniaturized { window.deminiaturize(nil) }
            window.makeKeyAndOrderFront(nil)
        } else {
            openMain?()
        }
        NSApp.activate()
    }
}

/// Closing the main window sends it to the Dock, as minimizing does:
/// Hopdrop keeps running and receiving, and quits from the Dock icon's menu
/// or with ⌘Q. It stands in front of SwiftUI's window delegate and passes
/// everything else on to it.
final class DockOnClose: NSObject, NSWindowDelegate {
    // Set once; AppKit asks about it on the main thread.
    private nonisolated(unsafe) weak var inner: NSWindowDelegate?
    private static var installed: [ObjectIdentifier: DockOnClose] = [:]

    private init(inner: NSWindowDelegate?) {
        self.inner = inner
    }

    static func isMain(_ window: NSWindow) -> Bool {
        installed[ObjectIdentifier(window)] != nil
    }

    /// Puts itself in front of the window's delegate, once SwiftUI has set it.
    static func install(on window: NSWindow) {
        DispatchQueue.main.async {
            guard !(window.delegate is DockOnClose) else { return }
            let proxy = DockOnClose(inner: window.delegate)
            installed[ObjectIdentifier(window)] = proxy
            window.delegate = proxy
        }
    }

    func windowShouldClose(_ sender: NSWindow) -> Bool {
        sender.miniaturize(nil)
        return false
    }

    override nonisolated func responds(to selector: Selector!) -> Bool {
        super.responds(to: selector) || (inner?.responds(to: selector) ?? false)
    }

    override nonisolated func forwardingTarget(for selector: Selector!) -> Any? {
        inner
    }
}
