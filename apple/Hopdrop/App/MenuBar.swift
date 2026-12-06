import AppKit
import Observation
import SwiftUI

/// Hopdrop in the menu bar: its mark, with the overall progress while
/// something is in flight. A click opens the window; a right-click (or a
/// Control-click) shows a menu of things to do without it.
final class MenuBarItem: NSObject {
    private let store: Store
    private var item: NSStatusItem?

    init(store: Store) {
        self.store = store
        super.init()
        follow()
    }

    /// Shows, hides and labels the item as the setting and the transfers change.
    private func follow() {
        withObservationTracking {
            update()
        } onChange: { [weak self] in
            Task { @MainActor in self?.follow() }
        }
    }

    private func update() {
        guard store.settings.showInMenuBar else {
            if let item { NSStatusBar.system.removeStatusItem(item) }
            item = nil
            return
        }
        let item = item ?? makeItem()
        self.item = item
        let progress = store.totalProgress.map { " \(Int($0))%" } ?? ""
        item.button?.attributedTitle = NSAttributedString(
            string: progress, attributes: [.font: NSFont.monospacedDigitSystemFont(ofSize: NSFont.systemFontSize, weight: .regular)])
    }

    private func makeItem() -> NSStatusItem {
        let item = NSStatusBar.system.statusItem(withLength: NSStatusItem.variableLength)
        if let button = item.button {
            button.image = MenuBarIcon.image
            button.imagePosition = .imageLeading
            button.target = self
            button.action = #selector(clicked(_:))
            button.sendAction(on: [.leftMouseUp, .rightMouseUp])
            button.toolTip = "Hopdrop"
        }
        return item
    }

    @objc private func clicked(_ button: NSStatusBarButton) {
        let event = NSApp.currentEvent
        guard event?.type == .rightMouseUp || event?.modifierFlags.contains(.control) == true, let item else {
            AppDelegate.showMainWindow()
            return
        }
        // With a menu set, the click opens it and waits until it closes.
        item.menu = makeMenu()
        button.performClick(nil)
        item.menu = nil
    }

    /// A menu item that runs `run`.
    private func action(_ title: String, key: String = "", run: @escaping () -> Void) -> NSMenuItem {
        let item = NSMenuItem(title: title, action: #selector(fire(_:)), keyEquivalent: key)
        item.target = self
        item.representedObject = Run(run)
        return item
    }

    @objc private func fire(_ item: NSMenuItem) {
        (item.representedObject as? Run)?.run()
    }

    private func makeMenu() -> NSMenu {
        let store = store
        let menu = NSMenu()
        menu.autoenablesItems = false

        let status = NSMenuItem(title: "Hopdrop", action: nil, keyEquivalent: "")
        status.subtitle = store.subtitle
        status.isEnabled = false
        menu.addItem(status)
        menu.addItem(.separator())

        menu.addItem(action(String(localized: "Add Files…"), key: "o") {
            AppDelegate.showMainWindow()
            store.chooseFiles()
        })
        menu.addItem(action(String(localized: "Paste from Clipboard")) {
            AppDelegate.showMainWindow()
            store.paste()
        })
        menu.addItem(action(String(localized: "Receive with code…")) {
            store.flipped = false
            store.open(.me)
            store.meTab = 0
            AppDelegate.showMainWindow()
        })
        menu.addItem(.separator())

        let visibility = NSMenuItem(title: String(localized: "Who can see this Mac"), action: nil, keyEquivalent: "")
        let choices = NSMenu()
        for v in Visibility.allCases {
            let choice = action(v.label) { store.settings.visibility = v }
            choice.state = store.settings.visibility == v ? .on : .off
            choices.addItem(choice)
        }
        visibility.submenu = choices
        menu.addItem(visibility)

        let paused = store.allPaused
        let pause = action(paused ? String(localized: "Resume All Transfers") : String(localized: "Pause All Transfers")) {
            store.setAllPaused(!paused)
        }
        pause.isEnabled = store.canPauseAll
        menu.addItem(pause)
        menu.addItem(.separator())

        menu.addItem(action(String(localized: "Settings…"), key: ",") {
            withAnimation(.easeInOut(duration: 0.28)) { store.flipped = true }
            AppDelegate.showMainWindow()
        })
        menu.addItem(action(String(localized: "Check for Updates…")) {
            store.settingsTab = 5
            withAnimation(.easeInOut(duration: 0.28)) { store.flipped = true }
            AppDelegate.showMainWindow()
            store.updates.check()
        })
        menu.addItem(.separator())

        menu.addItem(action(String(localized: "Quit Hopdrop"), key: "q") { NSApp.terminate(nil) })
        return menu
    }
}

/// What a menu item runs, carried as its represented object.
private final class Run {
    let run: () -> Void
    init(_ run: @escaping () -> Void) { self.run = run }
}

/// The logo mark as a template image for the menu bar.
enum MenuBarIcon {
    static let image: NSImage = {
        let content = LogoMark()
            .stroke(.black, style: StrokeStyle(lineWidth: 2.2, lineCap: .round, lineJoin: .round))
            .frame(width: 16, height: 16)
            .padding(1)
        let renderer = ImageRenderer(content: content)
        renderer.scale = 2
        let image = renderer.nsImage ?? NSImage(systemSymbolName: "arrow.down.circle", accessibilityDescription: nil)!
        image.isTemplate = true
        image.accessibilityDescription = "Hopdrop"
        return image
    }()
}
