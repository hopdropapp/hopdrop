import AppKit
import SwiftUI

/// The main window. The front shows the orbit with the side card beside it;
/// the back holds the settings. The dock stays put while the window flips.
struct MainView: View {
    @Environment(LookSettings.self) private var look
    @Environment(Store.self) private var store
    @Environment(\.colorScheme) private var colorScheme
    @Environment(\.accessibilityReduceTransparency) private var reduceTransparency
    @Environment(\.accessibilityReduceMotion) private var reduceMotion
    /// The look growing over the window after a change of style or of light
    /// and dark, and the look still under it until it covers everything.
    @State private var held: Theme?
    @State private var wipe = WipeOverlay()
    @State private var wipeTask: Task<Void, Never>?
    @State private var keys = KeyMonitor()
    @State private var visibility = WindowVisibility()
    /// The window's turn, 0 for the stage and 180 for settings. It follows
    /// `store.flipped` with its own animation, so a flip asked for from the
    /// toolbar turns the same way as one from the menu or the keyboard.
    @State private var angle: Double = 0
    @State private var height: CGFloat = 0

    /// The window's own coordinates, for things that line up across views.
    static let space = "window"
    private static let shelfLeading: CGFloat = 314
    private static let popBottom: CGFloat = 84

    /// The middle of the shelf's "all" tile, from the bottom-left corner of
    /// the space the popovers above the dock sit in.
    private var shelfOrigin: CGPoint {
        let tile = store.shelfTileFrame
        guard tile.width > 0, height > 0 else { return CGPoint(x: Self.shelfLeading, y: 0) }
        return CGPoint(x: tile.midX, y: tile.midY - (height - Self.popBottom))
    }

    var body: some View {
        let target = look.theme(systemDark: colorScheme == .dark, reduceTransparency: reduceTransparency)
        let theme = held ?? target
        VStack(spacing: 0) {
            ZStack {
                front
                    .environment(\.stageVisible, visibility.isVisible && !store.flipped)
                    .modifier(FlipFace(angle: angle, back: false, flat: reduceMotion))
                    .allowsHitTesting(!store.flipped)
                    .accessibilityHidden(store.flipped)
                back(theme)
                    .modifier(FlipFace(angle: angle, back: true, flat: reduceMotion))
                    .allowsHitTesting(store.flipped)
                    .accessibilityHidden(!store.flipped)
            }
            .onChange(of: store.flipped, initial: true) { old, new in
                let target: Double = new ? 180 : 0
                guard target != angle else { return }
                if old == new {
                    angle = target
                } else {
                    // No bounce: a spring overshot past the far side and turned back.
                    withAnimation(.easeInOut(duration: reduceMotion ? 0.2 : 0.55)) { angle = target }
                }
            }
            DockBar()
        }
        .coordinateSpace(.named(Self.space))
        .onGeometryChange(for: CGFloat.self) { $0.size.height } action: { height = $0 }
        .overlay { dim }
        .overlay(alignment: .top) {
            if store.cmdOpen && !store.flipped {
                CommandList().padding(.top, 2)
            }
        }
        .overlay(alignment: .topTrailing) {
            if !store.flipped {
                // Starts at the button's left edge; wider pills run on to the right.
                VisibilityPills(isOpen: store.visOpen)
                    .fixedSize()
                    .frame(width: store.visButtonWidth, alignment: .leading)
                    .padding(.top, 8)
                    .padding(.trailing, 128)
            }
        }
        .overlay(alignment: .bottomLeading) {
            ZStack(alignment: .bottomLeading) {
                if store.shelfOpen {
                    ShelfPopover()
                        .padding(.leading, Self.shelfLeading)
                        // Out of the "all" tile, and back into it.
                        .transition(GrowOut(from: shelfOrigin))
                }
                if store.textOpen {
                    TextComposer().padding(.leading, 16)
                }
            }
            .padding(.bottom, Self.popBottom)
        }
        .overlay {
            if let c = store.confirm { ConfirmDialog(confirmation: c) }
        }
        .animation(.spring(duration: 0.25, bounce: 0.2), value: store.cmdOpen)
        .animation(.spring(duration: 0.25, bounce: 0.2), value: store.shelfOpen)
        .animation(.spring(duration: 0.25, bounce: 0.2), value: store.textOpen)
        .animation(.spring(duration: 0.22, bounce: 0.2), value: store.confirm)
        .onDrop(of: [.fileURL], isTargeted: nil) { Drops.handle($0, store: store, device: nil) }
        .background {
            if theme.isGlass {
                theme.palette.win.opacity(theme.dark ? 0.8 : 0.9).opacity(1 - store.settings.glassTransparency / 100)
            } else {
                theme.palette.win
            }
        }
        .containerBackground(for: .window) {
            if theme.isGlass {
                glassMaterial
            } else {
                theme.palette.win
            }
        }
        .environment(\.theme, theme)
        .toolbar { HeaderToolbar(theme: theme, store: store) }
        .toolbar(removing: .title)
        .toolbarBackground(theme.isGlass ? AnyShapeStyle(.clear) : AnyShapeStyle(theme.palette.win), for: .windowToolbar)
        .tint(theme.palette.accent)
        .environment(\.colorScheme, theme.dark ? .dark : .light)
        .onChange(of: LookKey(target), initial: true) { DockIcon.update(for: target) }
        .onChange(of: LookKey(target)) { old, _ in showWipe(from: old, to: target) }
        .background(WindowReader { window in
            wipe.window = window
            visibility.attach(to: window)
            DockOnClose.install(on: window)
        })
        .onAppear { keys.install(store) }
        .onDisappear {
            keys.remove()
            visibility.detach()
        }
    }

    private var front: some View {
        VStack(spacing: 0) {
            StyleStrip()
            ZStack(alignment: .topTrailing) {
                StageBackground()
                    .background(ViewReader { wipe.stage = $0 })
                StageView(reservedRight: 362)
                LaneView()
                    .padding(.top, 12)
                    .padding(.trailing, 14)
                    // Room under a full-height card for its shadow; the
                    // stage clips everything past its edges.
                    .padding(.bottom, 20)
            }
            .clipped()
        }
    }

    private func back(_ theme: Theme) -> some View {
        VStack(spacing: 0) {
            StyleStrip()
            SettingsView()
                .frame(maxWidth: .infinity, maxHeight: .infinity)
                .background(theme.isGlass ? AnyShapeStyle(.clear) : AnyShapeStyle(theme.palette.win))
        }
    }

    /// A light shade that closes the visibility pills when clicked anywhere else.
    private var dim: some View {
        Color.black.opacity(store.visOpen ? 0.16 : 0)
            .allowsHitTesting(store.visOpen)
            .onTapGesture { store.visOpen = false }
            .animation(.easeOut(duration: 0.2), value: store.visOpen)
    }

    /// Less blur gives a thinner material.
    @ViewBuilder
    private var glassMaterial: some View {
        let b = store.settings.glassBlur
        if b < 5 {
            Rectangle().fill(.clear)
        } else if b < 15 {
            Rectangle().fill(.ultraThinMaterial)
        } else if b < 25 {
            Rectangle().fill(.thinMaterial)
        } else if b < 33 {
            Rectangle().fill(.regularMaterial)
        } else {
            Rectangle().fill(.thickMaterial)
        }
    }

    /// The design's wipe: the new look grows in a circle from the light and
    /// dark button, the window changes under it, and it fades away.
    private func showWipe(from old: LookKey, to target: Theme) {
        guard !reduceMotion else { return }
        wipeTask?.cancel()
        if held == nil { held = Theme(style: old.style, dark: old.dark, material: target.material) }
        wipe.show(StyleWipe(theme: target, stage: wipe.stageRect))
        wipeTask = Task {
            try? await Task.sleep(for: .milliseconds(StyleWipe.growMS))
            guard !Task.isCancelled else { return }
            held = nil
            try? await Task.sleep(for: .milliseconds(StyleWipe.fadeMS + 40))
            guard !Task.isCancelled else { return }
            wipe.hide()
        }
    }
}

/// What a wipe is for: the style, and light or dark.
struct LookKey: Equatable {
    var style: ThemeStyle
    var dark: Bool

    init(_ theme: Theme) {
        style = theme.style
        dark = theme.dark
    }
}

/// One face of the window as it turns about its vertical axis. Each face
/// shows only while it is the nearer one, and the window steps back a little
/// at the half-way point. Reduce Motion: the faces cross-fade.
private struct FlipFace: ViewModifier, Animatable {
    var angle: Double
    var back: Bool
    var flat: Bool

    var animatableData: Double {
        get { angle }
        set { angle = newValue }
    }

    func body(content: Content) -> some View {
        let shown = back ? angle >= 90 : angle < 90
        let depth = 1 - 0.06 * sin(angle * .pi / 180)
        content
            .rotation3DEffect(.degrees(flat ? 0 : (back ? angle - 180 : angle)), axis: (x: 0, y: 1, z: 0), perspective: 0.3)
            .scaleEffect(flat ? 1 : depth)
            .opacity(flat ? (back ? angle / 180 : 1 - angle / 180) : (shown ? 1 : 0))
    }
}

/// The wipe draws in a clear window over the main one, so it covers the
/// toolbar too: the toolbar sits above anything the window's own content draws.
@MainActor
final class WipeOverlay {
    weak var window: NSWindow?
    /// The stage, so the wipe can draw its pattern exactly where the stage's is.
    weak var stage: NSView?
    private var panel: NSPanel?

    /// The stage's frame from the window's top leading corner.
    var stageRect: CGRect? {
        guard let window, let stage, stage.window === window else { return nil }
        let r = stage.convert(stage.bounds, to: nil)
        return CGRect(x: r.minX, y: window.frame.height - r.maxY, width: r.width, height: r.height)
    }
    private var host: NSHostingView<AnyView>?

    func show(_ content: some View) {
        guard let window else { return }
        let panel = panel ?? make()
        // A new view each time, so a wipe started during another grows afresh.
        host?.rootView = AnyView(content.id(UUID()))
        if panel.parent == nil { window.addChildWindow(panel, ordered: .above) }
        panel.setFrame(window.frame, display: true)
        panel.orderFront(nil)
    }

    func hide() {
        guard let panel else { return }
        panel.parent?.removeChildWindow(panel)
        panel.orderOut(nil)
        host?.rootView = AnyView(EmptyView())
    }

    private func make() -> NSPanel {
        let panel = NSPanel(contentRect: .zero, styleMask: [.borderless, .nonactivatingPanel], backing: .buffered, defer: true)
        panel.isOpaque = false
        panel.backgroundColor = .clear
        panel.hasShadow = false
        panel.ignoresMouseEvents = true
        panel.isReleasedWhenClosed = false
        let host = NSHostingView(rootView: AnyView(EmptyView()))
        host.sizingOptions = []
        host.autoresizingMask = [.width, .height]
        panel.contentView = host
        self.panel = panel
        self.host = host
        return panel
    }
}

/// Hands over the window a view is in.
private struct WindowReader: NSViewRepresentable {
    var found: (NSWindow) -> Void

    func makeNSView(context: Context) -> NSView { Probe(found: found) }
    func updateNSView(_ view: NSView, context: Context) {}

    private final class Probe: NSView {
        let found: (NSWindow) -> Void
        init(found: @escaping (NSWindow) -> Void) {
            self.found = found
            super.init(frame: .zero)
        }
        required init?(coder: NSCoder) { nil }
        override func viewDidMoveToWindow() {
            super.viewDidMoveToWindow()
            if let window { found(window) }
        }
    }
}

/// Hands over the AppKit view behind a SwiftUI view, once it is in a window.
private struct ViewReader: NSViewRepresentable {
    var found: (NSView) -> Void

    func makeNSView(context: Context) -> NSView { Probe(found: found) }
    func updateNSView(_ view: NSView, context: Context) {}

    private final class Probe: NSView {
        let found: (NSView) -> Void
        init(found: @escaping (NSView) -> Void) {
            self.found = found
            super.init(frame: .zero)
        }
        required init?(coder: NSCoder) { nil }
        override func viewDidMoveToWindow() {
            super.viewDidMoveToWindow()
            if window != nil { found(self) }
        }
    }
}

private struct StageVisibleKey: EnvironmentKey {
    static let defaultValue = true
}

extension EnvironmentValues {
    /// Whether the main stage is actually visible on screen and facing front.
    /// Continuous animations pause when the window is hidden, minimized,
    /// occluded, or flipped to Settings.
    var stageVisible: Bool {
        get { self[StageVisibleKey.self] }
        set { self[StageVisibleKey.self] = newValue }
    }
}

/// Tracks whether the main window is visible on screen (not closed/ordered out,
/// minimized, hidden, or completely covered by another window).
@Observable
@MainActor
final class WindowVisibility {
    private(set) var isVisible = true
    @ObservationIgnored private weak var window: NSWindow?
    @ObservationIgnored private nonisolated(unsafe) var tokens: [NSObjectProtocol] = []

    deinit {
        for token in tokens { NotificationCenter.default.removeObserver(token) }
    }

    func attach(to window: NSWindow) {
        if self.window === window {
            DispatchQueue.main.async { [weak self] in self?.refresh() }
            return
        }
        detach()
        self.window = window
        let nc = NotificationCenter.default
        let windowEvents: [Notification.Name] = [
            NSWindow.didChangeOcclusionStateNotification,
            NSWindow.didMiniaturizeNotification,
            NSWindow.didDeminiaturizeNotification,
            NSWindow.willCloseNotification,
        ]
        for name in windowEvents {
            tokens.append(nc.addObserver(forName: name, object: window, queue: .main) { [weak self] _ in
                MainActor.assumeIsolated { self?.refresh() }
            })
        }
        for name in [NSApplication.didHideNotification, NSApplication.didUnhideNotification] {
            tokens.append(nc.addObserver(forName: name, object: NSApp, queue: .main) { [weak self] _ in
                MainActor.assumeIsolated { self?.refresh() }
            })
        }
        DispatchQueue.main.async { [weak self] in self?.refresh() }
    }

    func detach() {
        for token in tokens { NotificationCenter.default.removeObserver(token) }
        tokens.removeAll()
        window = nil
    }

    private func refresh() {
        guard let window else {
            if isVisible { isVisible = false }
            return
        }
        let next = window.isVisible && !window.isMiniaturized && !NSApp.isHidden
            && window.occlusionState.contains(.visible)
        if next != isVisible { isVisible = next }
    }
}

/// Window-wide keys that no control owns: ⌘V outside a text field puts the
/// clipboard in the pocket, and Escape closes the topmost thing. It also
/// opens the ⌘K list when a click puts the cursor in the search field: focus
/// inside a toolbar item doesn't reach the field's own `@FocusState`.
@MainActor
final class KeyMonitor {
    private var token: Any?
    private var clickToken: Any?

    func install(_ store: Store) {
        guard token == nil else { return }
        clickToken = NSEvent.addLocalMonitorForEvents(matching: [.leftMouseDown, .leftMouseUp]) { [weak store] event in
            guard let store, let window = event.window else { return event }
            if event.type == .leftMouseDown {
                // A click anywhere but the field and its list closes the list.
                // It doesn't take the cursor out of the field by itself, so
                // that goes too.
                if store.cmdOpen, !Self.hitsSearch(event, in: window, list: store.cmdListFrame) {
                    withAnimation(.easeOut(duration: 0.15)) { store.cmdOpen = false }
                    if Self.searchHasFocus(in: window) { window.makeFirstResponder(nil) }
                }
                return event
            }
            // A click on a suggestion ran it and closed the list: the cursor
            // leaves the field rather than open the list again.
            if Self.hitsList(event, in: window, list: store.cmdListFrame) {
                Task { @MainActor [weak store] in
                    guard let store, !store.cmdOpen, Self.searchHasFocus(in: window) else { return }
                    window.makeFirstResponder(nil)
                }
                return event
            }
            // Look once the click has been handled and focus has moved.
            Task { @MainActor [weak store] in
                guard let store, !store.flipped, !store.cmdOpen, Self.searchHasFocus(in: window) else { return }
                withAnimation(.spring(duration: 0.2)) {
                    store.cmdIndex = 0
                    store.cmdOpen = true
                }
            }
            return event
        }
        token = NSEvent.addLocalMonitorForEvents(matching: .keyDown) { [weak store] event in
            guard let store else { return event }
            let editing = NSApp.keyWindow?.firstResponder is NSText
            let flags = event.modifierFlags.intersection(.deviceIndependentFlagsMask)
            if flags == .command, event.charactersIgnoringModifiers == "v", !editing, !store.flipped {
                store.paste()
                return nil
            }
            if event.keyCode == 53, flags.isEmpty {
                let anything = store.confirm != nil || store.cmdOpen || store.visOpen || store.textOpen
                    || store.shelfOpen || store.flipped || store.lane != .log
                guard anything else { return event }
                // A text field that owns Escape handles it itself.
                if store.cmdOpen && editing { return event }
                withAnimation(.spring(duration: 0.3)) { store.escape() }
                return nil
            }
            return event
        }
    }

    func remove() {
        if let token { NSEvent.removeMonitor(token) }
        if let clickToken { NSEvent.removeMonitor(clickToken) }
        token = nil
        clickToken = nil
    }

    /// Whether a click lands on the list under the search field.
    private static func hitsList(_ event: NSEvent, in window: NSWindow, list: CGRect) -> Bool {
        guard let content = window.contentView else { return false }
        var p = content.convert(event.locationInWindow, from: nil)
        if !content.isFlipped { p.y = content.bounds.height - p.y }
        return list.contains(p)
    }

    /// Whether a click lands on the search field or on the list under it.
    private static func hitsSearch(_ event: NSEvent, in window: NSWindow, list: CGRect) -> Bool {
        if hitsList(event, in: window, list: list) { return true }
        guard let content = window.contentView else { return false }
        // The field: the one whose editor has the cursor, or the toolbar's
        // text field under the click.
        if let editor = window.firstResponder as? NSTextView, editor.isFieldEditor,
           let field = editor.delegate as? NSView, !field.isDescendant(of: content) {
            return field.bounds.insetBy(dx: -48, dy: -8).contains(field.convert(event.locationInWindow, from: nil))
        }
        let hit = window.contentView?.superview?.hitTest(event.locationInWindow)
        return hit is NSTextField || hit is NSTextView
    }

    /// The search field is the only text field in the toolbar, which sits
    /// outside the window's content view.
    private static func searchHasFocus(in window: NSWindow) -> Bool {
        guard let editor = window.firstResponder as? NSTextView, editor.isFieldEditor,
              let field = editor.delegate as? NSView, let content = window.contentView else { return false }
        return !field.isDescendant(of: content)
    }
}
