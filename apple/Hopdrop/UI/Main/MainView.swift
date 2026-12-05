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
    @State private var wipe: Theme?
    @State private var wipeTask: Task<Void, Never>?
    @State private var keys = KeyMonitor()

    var body: some View {
        let theme = look.theme(systemDark: colorScheme == .dark, reduceTransparency: reduceTransparency)
        let angle = store.flipped ? 180.0 : 0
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
            .animation(reduceMotion ? .easeInOut(duration: 0.2) : .spring(duration: 0.6, bounce: 0.15), value: store.flipped)
            DockBar()
        }
        .overlay { dim }
        .overlay(alignment: .top) {
            if store.cmdOpen && !store.flipped {
                CommandList().padding(.top, 2)
            }
        }
        .overlay(alignment: .topTrailing) {
            if store.visOpen && !store.flipped {
                VisibilityPills().padding(.top, 8).padding(.trailing, 128)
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
            if let wipe { StyleWipe(theme: wipe).transition(.opacity) }
        }
        .animation(.spring(duration: 0.25, bounce: 0.2), value: store.cmdOpen)
        .animation(.spring(duration: 0.25, bounce: 0.3), value: store.visOpen)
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
        .onChange(of: "\(theme.style.rawValue)-\(theme.dark)", initial: true) { DockIcon.update(for: theme) }
        .onChange(of: look.style) { showWipe(look.theme(systemDark: colorScheme == .dark, reduceTransparency: reduceTransparency)) }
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

    /// A clear layer that closes the visibility pills when clicked anywhere else.
    @ViewBuilder
    private var dim: some View {
        if store.visOpen {
            Color.black.opacity(0.16)
                .onTapGesture { store.visOpen = false }
        }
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

    private func showWipe(_ theme: Theme) {
        guard !reduceMotion else { return }
        wipeTask?.cancel()
        withAnimation(.easeOut(duration: 0.12)) { wipe = theme }
        wipeTask = Task {
            try? await Task.sleep(for: .milliseconds(650))
            guard !Task.isCancelled else { return }
            withAnimation(.easeIn(duration: 0.3)) { wipe = nil }
        }
    }
}

/// One face of the window: turns about the vertical axis and shows only
/// while it faces you. With reduced motion the faces cross-fade instead.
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
        if flat {
            content.opacity(back ? angle / 180 : 1 - angle / 180)
        } else {
            content
                .rotation3DEffect(.degrees(back ? angle - 180 : angle), axis: (x: 0, y: 1, z: 0), perspective: 0.35)
                .opacity(shown ? 1 : 0)
        }
    }
}

/// Window-wide keys that no control owns: ⌘V outside a text field puts the
/// clipboard in the pocket, and Escape closes the topmost thing.
@MainActor
final class KeyMonitor {
    private var token: Any?

    func install(_ store: Store) {
        guard token == nil else { return }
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
        token = nil
    }
}
