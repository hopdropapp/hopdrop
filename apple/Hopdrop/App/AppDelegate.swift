import AppKit

/// AppKit's side of the app: files opened in Hopdrop from the Share menu or
/// the Dock icon, and a main window that closes without quitting the app.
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
    /// Opens the main window when there is none to bring back; set by the app scene.
    static var openMain: (() -> Void)?
    private var menuBar: MenuBarItem?

    func applicationDidFinishLaunching(_ notification: Notification) {
        guard let store = Self.store else { return }
        menuBar = MenuBarItem(store: store)
        // Start the core here rather than in MainView so a login launch with
        // no restored windows is still online and ready to receive.
        Task { await store.model.start() }
    }

    func applicationShouldTerminateAfterLastWindowClosed(_ sender: NSApplication) -> Bool {
        false
    }

    /// The Dock icon, clicked while the window is closed, opens it again.
    func applicationShouldHandleReopen(_ sender: NSApplication, hasVisibleWindows: Bool) -> Bool {
        guard !hasVisibleWindows else { return false }
        // Let SwiftUI fall back to opening the default scene if nothing handled it.
        return !Self.showMainWindow()
    }

    /// All the files of one open, at launch too (SwiftUI's onOpenURL passes
    /// only the first, and misses the one that launched the app).
    func application(_ application: NSApplication, open urls: [URL]) {
        let files = urls.filter(\.isFileURL)
        guard !files.isEmpty else { return }
        if let receive = Self.receive { receive(files) } else { Self.waiting += files }
        Self.showMainWindow()
    }

    /// The main window, whether or not `DockOnClose` has attached to it yet.
    private static func mainWindow() -> NSWindow? {
        NSApp.windows.first {
            DockOnClose.isMain($0) || $0.identifier?.rawValue == "main"
                || $0.identifier?.rawValue.hasPrefix("main-") == true
        }
    }

    /// Opens the main window again after it was closed, or brings it forward.
    @discardableResult
    static func showMainWindow() -> Bool {
        // Clicking the menu bar icon does not activate the app, and macOS 14+'s
        // cooperative `NSApp.activate()` is ignored while another app is active
        // (such as after a login launch with no windows). Unhide and activate
        // unconditionally before ordering or opening the window.
        NSApp.unhide(nil)
        NSApp.activate(ignoringOtherApps: true)
        if let window = mainWindow() {
            if window.isMiniaturized { window.deminiaturize(nil) }
            window.makeKeyAndOrderFront(nil)
            return true
        }
        guard let openMain else { return false }
        openMain()
        // SwiftUI may create the window on the next turn; surface it then too.
        DispatchQueue.main.async {
            guard let window = mainWindow() else { return }
            NSApp.activate(ignoringOtherApps: true)
            if window.isMiniaturized { window.deminiaturize(nil) }
            window.makeKeyAndOrderFront(nil)
        }
        return true
    }
}

/// Closing the main window only hides it: Hopdrop keeps running and
/// receiving, stays in the Dock, and quits from the Dock icon's menu, the
/// menu bar or ⌘Q. Hiding keeps the window, so it opens again as it was.
/// It stands in front of SwiftUI's window delegate and passes everything
/// else on to it.
final class DockOnClose: NSObject, NSWindowDelegate {
    // Set once; AppKit asks about it on the main thread.
    private nonisolated(unsafe) weak var inner: NSWindowDelegate?
    private static var installed: [ObjectIdentifier: DockOnClose] = [:]

    private init(inner: NSWindowDelegate?) {
        self.inner = inner
    }

    static func isMain(_ window: NSWindow) -> Bool {
        window.delegate is DockOnClose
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
        sender.orderOut(nil)
        return false
    }

    override nonisolated func responds(to selector: Selector!) -> Bool {
        super.responds(to: selector) || (inner?.responds(to: selector) ?? false)
    }

    override nonisolated func forwardingTarget(for selector: Selector!) -> Any? {
        inner
    }
}
