import SwiftUI

/// The window's toolbar: title and status on the left, the search field in
/// the middle, and this window's own actions on the right. Every control is
/// drawn in the current style rather than with the system's glass chrome.
/// On the back of the window it shows the settings title and a way home.
struct HeaderToolbar: ToolbarContent {
    var theme: Theme
    var store: Store

    var body: some ToolbarContent {
        let p = theme.palette
        ToolbarItem(placement: .navigation) {
            VStack(alignment: .leading, spacing: 1) {
                Text(store.flipped ? theme.title(String(localized: "Settings")) : "Hopdrop")
                    .font(store.flipped ? theme.display(15) : .system(size: 14.5, weight: .semibold))
                    .foregroundStyle(p.text)
                Text(store.flipped ? String(localized: "Transfers keep going below") : store.subtitle)
                    .font(.system(size: 11.5))
                    .foregroundStyle(p.muted)
            }
            .fixedSize()
            .padding(.leading, 6)
            .contentTransition(.opacity)
            .animation(.easeInOut(duration: 0.2), value: store.flipped)
        }
        .sharedBackgroundVisibility(.hidden)

        ToolbarItem(placement: .principal) {
            SearchField()
                .opacity(store.flipped ? 0 : 1)
                .allowsHitTesting(!store.flipped)
                .environment(\.theme, theme)
                .environment(store)
        }
        .sharedBackgroundVisibility(.hidden)

        // One item per control: AppKit gives a toolbar item the first tooltip
        // inside it for its whole area, so in a shared item every button
        // flashed "Who can see this Mac" before its own tip.
        // The front's controls stay laid out on the back, so the toolbar
        // keeps one width: swapping them made it resize and slide.
        ToolbarItem(placement: .primaryAction) {
            front { VisibilityButton() }
        }
        .sharedBackgroundVisibility(.hidden)

        ToolbarItem(placement: .primaryAction) {
            front {
                IconButton(symbol: theme.dark ? "sun.max" : "moon", label: theme.dark ? "Switch to light" : "Switch to dark") {
                    store.look.appearance = theme.dark ? .light : .dark
                }
            }
            .padding(.leading, Self.gap)
        }
        .sharedBackgroundVisibility(.hidden)

        ToolbarItem(placement: .primaryAction) {
            front {
                IconButton(symbol: "clock.arrow.circlepath", label: "History", pressed: store.lane == .history) {
                    withAnimation(.spring(duration: 0.3)) { store.toggle(.history) }
                }
            }
            .padding(.leading, Self.gap)
        }
        .sharedBackgroundVisibility(.hidden)

        ToolbarItem(placement: .primaryAction) {
            ZStack {
                front {
                    IconButton(symbol: "gearshape", label: "Settings", tip: "Settings · ⌘,") {
                        withAnimation(.easeInOut(duration: 0.28)) { store.flipped = true }
                    }
                }
                IconButton(symbol: "house", label: "Back to Hopdrop", tip: "Back · Esc") {
                    withAnimation(.easeInOut(duration: 0.28)) { store.flipped = false }
                }
                .opacity(store.flipped ? 1 : 0)
                .allowsHitTesting(store.flipped)
                .accessibilityHidden(!store.flipped)
                .animation(.easeInOut(duration: 0.2), value: store.flipped)
            }
            .padding(.leading, Self.gap)
            .padding(.trailing, 4)
            .environment(\.theme, theme)
            .environment(store)
        }
        .sharedBackgroundVisibility(.hidden)
    }

    /// The space before each icon button: toolbar items sit edge to edge, and
    /// the visibility pills line up with the controls 8 pt apart.
    private static let gap: CGFloat = 8

    /// A control for the front of the window: hidden, but still laid out, on the back.
    private func front(@ViewBuilder _ content: () -> some View) -> some View {
        // In a stack, so the toolbar keeps the padding around a lone button.
        ZStack { content() }
            .opacity(store.flipped ? 0 : 1)
            .allowsHitTesting(!store.flipped)
            .accessibilityHidden(store.flipped)
            .animation(.easeInOut(duration: 0.2), value: store.flipped)
            .environment(\.theme, theme)
            .environment(store)
    }
}

/// The ⌘K field: devices, codes and actions. The suggestions are drawn by
/// the main view, under the toolbar.
private struct SearchField: View {
    @Environment(\.theme) private var theme
    @Environment(Store.self) private var store
    @FocusState private var focused: Bool
    @State private var closeTask: Task<Void, Never>?

    var body: some View {
        @Bindable var store = store
        let p = theme.palette
        HStack(spacing: 8) {
            Image(systemName: "magnifyingglass").foregroundStyle(p.muted)
                .contentShape(Rectangle())
                .onTapGesture(perform: open)
            TextField(text: $store.query, prompt: Text(verbatim: "")) { Text("Send to a device, or type a pickup code") }
                .textFieldStyle(.plain)
                .font(.system(size: 13.5))
                .foregroundStyle(p.text)
                .fieldPrompt("\(theme.traits.verb) to a device, or type a pickup code…", font: .system(size: 13.5), shown: store.query.isEmpty)
                .focused($focused)
                .accessibilityLabel("Send to a device, or type a pickup code")
                .onSubmit {
                    store.runCommand(at: store.cmdIndex)
                    focused = false
                }
                .onKeyPress(.downArrow) {
                    store.moveCommand(1)
                    return .handled
                }
                .onKeyPress(.upArrow) {
                    store.moveCommand(-1)
                    return .handled
                }
                .onKeyPress(.escape) {
                    store.closeCommand()
                    focused = false
                    return .handled
                }
                // Typing opens the list; running a command empties the field,
                // and that mustn't open it again.
                .onChange(of: store.query) { if !store.query.isEmpty { store.cmdOpen = true } }
            Text("⌘K")
                .font(.system(size: 10.5, weight: .semibold))
                .foregroundStyle(p.muted)
                .padding(.horizontal, 6)
                .padding(.vertical, 2)
                .background(p.field, in: theme.tagShape(5))
                .contentShape(Rectangle())
                .onTapGesture(perform: open)
        }
        .padding(.horizontal, 12)
        .frame(width: 440)
        .themedControl(height: 34)
        .overlay {
            RoundedRectangle(cornerRadius: theme.controlRadius(34), style: .continuous)
                .strokeBorder(p.accent, lineWidth: 2)
                // The field's own focus doesn't update inside the toolbar; the
                // list is open exactly while the cursor is in it.
                .opacity(focused || store.cmdOpen ? 1 : 0)
        }
        .onChange(of: focused) {
            closeTask?.cancel()
            if focused {
                withAnimation(.spring(duration: 0.2)) {
                    store.cmdIndex = 0
                    store.cmdOpen = true
                }
            } else {
                // Let a click on a suggestion land before the list goes away.
                closeTask = Task {
                    try? await Task.sleep(for: .milliseconds(150))
                    guard !Task.isCancelled else { return }
                    withAnimation(.easeOut(duration: 0.15)) { store.cmdOpen = false }
                }
            }
        }
        .onChange(of: store.focusSearch) { focused = true }
        .onChange(of: store.cmdOpen) { if !store.cmdOpen { focused = false } }
    }

    /// The icon and the ⌘K badge do what ⌘K does.
    private func open() {
        withAnimation(.spring(duration: 0.2)) { store.openSearch() }
    }
}

/// Who can see this Mac; opens the three pills.
private struct VisibilityButton: View {
    @Environment(\.theme) private var theme
    @Environment(Store.self) private var store

    var body: some View {
        let p = theme.palette
        let v = store.settings.visibility
        Button {
            withAnimation(.spring(duration: 0.25, bounce: 0.3)) { store.visOpen.toggle() }
        } label: {
            // Every label stays laid out and only the current one shows, so
            // the button keeps one width and the pills hanging from it never
            // move when the choice changes.
            ZStack {
                ForEach(Visibility.allCases) { option in
                    HStack(spacing: 7) {
                        Circle().fill(option == .hidden ? p.muted : option == .paired ? p.c2 : p.okFg).frame(width: 7, height: 7)
                        Text(option.label).font(.system(size: 12.5, weight: .semibold)).foregroundStyle(p.text)
                    }
                    .opacity(option == v ? 1 : 0)
                }
            }
            .animation(.easeInOut(duration: 0.18), value: v)
            .fixedSize()
            .padding(.horizontal, 14)
            .themedControl(height: 32)
            .contentShape(Rectangle())
        }
        .buttonStyle(.plain)
        .onGeometryChange(for: CGFloat.self) { $0.size.width } action: { store.visButtonWidth = $0 }
        .help("Who can see this Mac")
        .accessibilityLabel("Who can see this Mac: \(v.label)")
    }
}

/// A round (or square, by style) icon button in the title bar.
struct IconButton: View {
    @Environment(\.theme) private var theme
    var symbol: String
    var label: LocalizedStringResource
    var tip: LocalizedStringResource?
    var pressed = false
    var action: () -> Void
    @State private var hovering = false

    var body: some View {
        Button(action: action) {
            Image(systemName: symbol)
                .font(.system(size: 14, weight: .medium))
                .foregroundStyle(pressed ? theme.palette.onAccent : theme.palette.text)
                .frame(width: 32)
                .themedControl(height: 32)
                .overlay {
                    if pressed {
                        RoundedRectangle(cornerRadius: theme.controlRadius(32), style: .continuous)
                            .fill(theme.palette.accent)
                            .overlay(Image(systemName: symbol).font(.system(size: 14, weight: .medium)).foregroundStyle(theme.palette.onAccent))
                    }
                }
                .scaleEffect(hovering ? 1.08 : 1)
                .animation(.spring(duration: 0.2, bounce: 0.5), value: hovering)
        }
        .buttonStyle(.plain)
        .onHover { hovering = $0 }
        .accessibilityLabel(Text(label))
        .accessibilityAddTraits(pressed ? .isSelected : [])
        .help(Text(tip ?? label))
    }
}
