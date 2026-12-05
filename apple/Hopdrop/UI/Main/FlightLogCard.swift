import SwiftUI

/// The side card: how sending works, and what hopped lately.
struct FlightLogCard: View {
    @Environment(\.theme) private var theme
    var log: [LogEntry]

    var body: some View {
        let p = theme.palette
        VStack(alignment: .leading, spacing: 11) {
            Text("FLIGHT LOG")
                .font(.system(size: 10.5, weight: .bold))
                .tracking(1.2)
                .foregroundStyle(p.softText)
                .padding(.horizontal, 8)
                .padding(.vertical, 4)
                .background(p.soft, in: .rect(cornerRadius: min(theme.traits.controlRadius, 6)))

            Text(theme.title("What \(theme.traits.verb.lowercased() == "hop" ? "hopped" : "went") lately"))
                .font(theme.display(20))
                .foregroundStyle(p.text)

            VStack(alignment: .leading, spacing: 8) {
                tip("Click bubbles", "to \(theme.traits.verb.lowercased()) your pocket to one person or several. It stays filled until you start a new batch.")
                tip("Earlier batches", "wait on the shelf beside the pocket. Click one, or drag it onto a bubble.")
                tip("Text and the clipboard", "work too: Text, Paste, or ⌘V anywhere.")
                tip("Click yourself", "to receive. ⌘K finds everything else.")
            }
            .font(.system(size: 12.5))
            .foregroundStyle(p.text)
            .padding(12)
            .frame(maxWidth: .infinity, alignment: .leading)
            .background(p.soft, in: .rect(cornerRadius: min(theme.traits.radius, 12)))

            VStack(spacing: 0) {
                ForEach(log) { entry in
                    LogRow(entry: entry)
                    Divider().overlay(p.line)
                }
            }
        }
        .padding(16)
        .frame(width: 330, alignment: .leading)
        .themedCard()
    }

    private func tip(_ lead: String, _ rest: String) -> some View {
        (Text(lead).bold() + Text(" " + rest))
            .fixedSize(horizontal: false, vertical: true)
    }
}

private struct LogRow: View {
    @Environment(\.theme) private var theme
    var entry: LogEntry

    var body: some View {
        let p = theme.palette
        HStack(spacing: 12) {
            Image(systemName: entry.way == .out ? "arrow.up.right" : "arrow.down.left")
                .font(.system(size: 12, weight: .semibold))
                .foregroundStyle(entry.way == .out ? p.ink : p.okFg)
                .frame(width: 28, height: 28)
                .background(entry.way == .out ? p.soft : p.okBg, in: .circle)
            VStack(alignment: .leading, spacing: 1) {
                Text(entry.title).font(.system(size: 13, weight: .semibold)).foregroundStyle(p.text)
                Text(entry.detail).font(.system(size: 11.5)).foregroundStyle(p.muted)
            }
            Spacer(minLength: 8)
            Text(entry.when).font(.system(size: 11.5)).foregroundStyle(p.muted)
        }
        .padding(.vertical, 9)
    }
}
