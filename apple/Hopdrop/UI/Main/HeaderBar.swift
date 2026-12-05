import SwiftUI

/// The window's toolbar: title and status on the left, the search field in
/// the middle, and this window's own actions on the right. Every control is
/// drawn in the current style rather than with the system's glass chrome.
struct HeaderToolbar: ToolbarContent {
    var theme: Theme
    var subtitle: String
    @Binding var query: String
    var toggleMode: () -> Void

    var body: some ToolbarContent {
        let p = theme.palette
        ToolbarItem(placement: .navigation) {
            VStack(alignment: .leading, spacing: 1) {
                Text("Hopdrop").font(.system(size: 14.5, weight: .semibold)).foregroundStyle(p.text)
                Text(subtitle).font(.system(size: 11.5)).foregroundStyle(p.muted)
            }
            .fixedSize()
            .padding(.leading, 6)
        }
        .sharedBackgroundVisibility(.hidden)

        ToolbarItem(placement: .principal) {
            HStack(spacing: 8) {
                Image(systemName: "magnifyingglass").foregroundStyle(p.muted)
                TextField("\(theme.traits.verb) to a device, or type a pickup code…", text: $query)
                    .textFieldStyle(.plain)
                    .font(.system(size: 13.5))
                    .foregroundStyle(p.text)
                Text("⌘K")
                    .font(.system(size: 10.5, weight: .semibold))
                    .foregroundStyle(p.muted)
                    .padding(.horizontal, 6)
                    .padding(.vertical, 2)
                    .background(p.field, in: .rect(cornerRadius: 5))
            }
            .padding(.horizontal, 12)
            .frame(width: 440)
            .themedControl(height: 34)
            .environment(\.theme, theme)
        }
        .sharedBackgroundVisibility(.hidden)

        ToolbarItem(placement: .primaryAction) {
            HStack(spacing: 8) {
                HStack(spacing: 7) {
                    Circle().fill(p.okFg).frame(width: 7, height: 7)
                    Text("Visible to everyone").font(.system(size: 12.5, weight: .semibold)).foregroundStyle(p.text)
                }
                .fixedSize()
                .padding(.horizontal, 14)
                .themedControl(height: 32)

                IconButton(symbol: theme.dark ? "sun.max" : "moon", label: theme.dark ? "Light mode" : "Dark mode", action: toggleMode)
                IconButton(symbol: "clock.arrow.circlepath", label: "History") {}
                IconButton(symbol: "gearshape", label: "Settings") {}
            }
            .padding(.trailing, 4)
            .environment(\.theme, theme)
        }
        .sharedBackgroundVisibility(.hidden)
    }
}

/// A round (or square, by style) icon button in the title bar.
struct IconButton: View {
    @Environment(\.theme) private var theme
    var symbol: String
    var label: String
    var action: () -> Void
    @State private var hovering = false

    var body: some View {
        Button(action: action) {
            Image(systemName: symbol)
                .font(.system(size: 14, weight: .medium))
                .foregroundStyle(theme.palette.text)
                .frame(width: 32)
                .themedControl(height: 32)
                .scaleEffect(hovering ? 1.08 : 1)
                .animation(.spring(duration: 0.2, bounce: 0.5), value: hovering)
        }
        .buttonStyle(.plain)
        .onHover { hovering = $0 }
        .accessibilityLabel(label)
        .help(label)
    }
}
