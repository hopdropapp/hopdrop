import AppKit
import SwiftUI

/// The main window. The front shows the orbit with the side card beside it;
/// the back holds the settings. The dock stays put while the window flips.
struct MainView: View {
    @Environment(AppModel.self) private var model
    @Environment(LookSettings.self) private var look
    @Environment(Store.self) private var store
    @Environment(\.colorScheme) private var colorScheme
    @Environment(\.accessibilityReduceTransparency) private var reduceTransparency
    @Environment(\.accessibilityReduceMotion) private var reduceMotion
    /// The look growing over the window after a change of style or of light
    /// and dark, and the look still under it until it covers everything.
    @State private var wipe: Theme?
    @State private var held: Theme?
    @State private var wipeFading = false
    @State private var wipeRun = 0
    @State private var wipeTask: Task<Void, Never>?
    @State private var keys = KeyMonitor()
    /// The window's turn, 0 for the stage and 180 for settings. It follows
    /// `store.flipped` with its own animation, so a flip asked for from the
    /// toolbar turns the same way as one from the menu or the keyboard.
    @State private var angle: Double = 0

    var body: some View {
        let target = look.theme(systemDark: colorScheme == .dark, reduceTransparency: reduceTransparency)
        let theme = held ?? target
        VStack(spacing: 0) {
            ZStack {
                front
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
                    ShelfPopover().padding(.leading, 314)
                }
                if store.textOpen {
                    TextComposer().padding(.leading, 16)
                }
            }
            .padding(.bottom, 84)
        }
        .overlay {
            if let c = store.confirm { ConfirmDialog(confirmation: c) }
        }
        .overlay {
            if let wipe {
                StyleWipe(theme: wipe)
                    .id(wipeRun)
                    .opacity(wipeFading ? 0 : 1)
                    .ignoresSafeArea()
            }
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
        .onChange(of: model.revision, initial: true) { if !store.demo { store.sync() } }
        .onAppear { keys.install(store) }
        .onDisappear { keys.remove() }
    }

    private var front: some View {
        VStack(spacing: 0) {
            StyleStrip()
            ZStack(alignment: .topTrailing) {
                StageBackground()
                StageView(reservedRight: 362)
                LaneView()
                    .padding(.top, 12)
                    .padding(.trailing, 14)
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
        wipe = target
        wipeFading = false
        wipeRun += 1
        wipeTask = Task {
            try? await Task.sleep(for: .milliseconds(560))
            guard !Task.isCancelled else { return }
            held = nil
            withAnimation(.easeOut(duration: 0.32)) { wipeFading = true }
            try? await Task.sleep(for: .milliseconds(320))
            guard !Task.isCancelled else { return }
            wipe = nil
            wipeFading = false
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
        clickToken = NSEvent.addLocalMonitorForEvents(matching: .leftMouseUp) { [weak store] event in
            // Look once the click has been handled and focus has moved.
            Task { @MainActor [weak store] in
                guard let store, let window = event.window, !store.flipped else { return }
                let inSearch = Self.searchHasFocus(in: window)
                if inSearch && !store.cmdOpen {
                    withAnimation(.spring(duration: 0.2)) {
                        store.cmdIndex = 0
                        store.cmdOpen = true
                    }
                } else if !inSearch && store.cmdOpen {
                    withAnimation(.easeOut(duration: 0.15)) { store.cmdOpen = false }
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

    /// The search field is the only text field in the toolbar, which sits
    /// outside the window's content view.
    private static func searchHasFocus(in window: NSWindow) -> Bool {
        guard let editor = window.firstResponder as? NSTextView, editor.isFieldEditor,
              let field = editor.delegate as? NSView, let content = window.contentView else { return false }
        return !field.isDescendant(of: content)
    }
}
