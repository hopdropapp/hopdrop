import AppKit
import SwiftUI

/// The menu bar panel: what is in flight, a few devices to send the pocket
/// to, and ways into the main window.
struct QuickDrop: View {
    @Environment(Store.self) private var store
    @Environment(LookSettings.self) private var look
    @Environment(\.colorScheme) private var colorScheme
    @Environment(\.accessibilityReduceTransparency) private var reduceTransparency
    @Environment(\.openWindow) private var openWindow

    var body: some View {
        let theme = look.theme(systemDark: colorScheme == .dark, reduceTransparency: reduceTransparency)
        let p = theme.palette
        VStack(alignment: .leading, spacing: 12) {
            HStack(alignment: .firstTextBaseline) {
                Text(theme.title(String(localized: "Quick drop"))).font(theme.display(18)).foregroundStyle(p.text)
                Spacer(minLength: 12)
                Text(store.pocket.map { "\($0.name) · \($0.meta)" } ?? String(localized: "Pocket is empty"))
                    .font(.system(size: 11.5))
                    .foregroundStyle(p.muted)
                    .lineLimit(1)
            }
            ForEach(store.flights.suffix(3)) { f in
                Button {
                    store.flipped = false
                    store.openDetail(f.id)
                    showMain()
                } label: {
                    VStack(alignment: .leading, spacing: 6) {
                        HStack {
                            Text((f.outgoing ? "→ " : "← ") + store.name(of: f.deviceID)).fontWeight(.semibold).foregroundStyle(p.text)
                            Spacer()
                            Text(f.done ? "✓" : f.asking > 0 ? "…" : "\(Int(f.progress))%")
                                .fontWeight(.bold).foregroundStyle(f.done ? p.okFg : p.ink).monospacedDigit()
                        }
                        .font(.system(size: 13))
                        GeometryReader { g in
                            ZStack(alignment: .leading) {
                                theme.controlShape.fill(p.track)
                                theme.controlShape.fill(f.done ? p.okFg : p.arc).frame(width: g.size.width * f.progress / 100)
                            }
                        }
                        .frame(height: 4)
                        Text(quickSub(f)).font(.system(size: 11.5)).foregroundStyle(p.muted)
                    }
                    .padding(10)
                    .background(p.soft, in: .rect(cornerRadius: theme.smallRadius))
                    .contentShape(Rectangle())
                }
                .buttonStyle(.plain)
            }
            HStack(spacing: 8) {
                ForEach(quickDevices) { d in
                    Button {
                        store.send(to: d.id)
                    } label: {
                        VStack(spacing: 6) {
                            Image(systemName: d.icon.symbol)
                                .font(.system(size: 17))
                                .foregroundStyle(p.bubIcon)
                                .frame(width: 44, height: 44)
                                .surface(theme.traits.bubbleShape.shape, fill: p.bub, border: p.bubBorder, shadows: [])
                            Text(d.name.replacingOccurrences(of: "Studio ", with: ""))
                                .font(.system(size: 11.5))
                                .foregroundStyle(p.muted)
                                .lineLimit(1)
                        }
                        .frame(maxWidth: .infinity)
                        .contentShape(Rectangle())
                    }
                    .buttonStyle(.plain)
                    .disabled(store.isUnavailable(d))
                    .help("\(store.verb) your pocket to \(d.name)")
                }
            }
            // Side by side, the first at its own width and the second taking
            // the rest, so both outer edges line up with the panel. Where the
            // words are too long for one row, each gets a row of its own.
            ViewThatFits(in: .horizontal) {
                HStack(spacing: 8) {
                    receiveButton(fill: false)
                    openButton
                }
                VStack(spacing: 8) {
                    receiveButton(fill: true)
                    openButton
                }
            }
            .buttonStyle(.secondary)
        }
        .padding(16)
        .frame(width: 340)
        .background(p.card)
        .environment(\.theme, theme)
        .tint(p.accent)
    }

    /// Paired, reachable devices first, at most four.
    private var quickDevices: [Device] {
        let all = store.ringIDs.compactMap { store.devices[$0] }.filter { !store.isUnavailable($0) }
        if store.demo {
            return ["iphone", "pixel", "mini", "homepc"].compactMap { store.devices[$0] }
        }
        return Array((all.filter(\.paired) + all.filter { !$0.paired }).prefix(4))
    }

    private func quickSub(_ f: Flight) -> String {
        if f.done {
            if let failure = f.failureTitle { return failure }
            return f.outgoing ? String(localized: "Landed", comment: "Transfer status: the files reached the other device")
                              : String(localized: "Saved", comment: "Transfer status: received files were saved")
        }
        if f.asking > 0 { return String(localized: "Waiting for them to accept") }
        if f.paused { return String(localized: "Paused", comment: "Transfer status") }
        let starting = String(localized: "starting", comment: "Transfer status: connected, no speed measured yet")
        let speed = store.demo
            ? (["lan": "112 MB/s", "direct": "38 MB/s", "relay": "3.1 MB/s"][f.reach.rawValue] ?? "")
            : (f.rate.map { $0 > 0 ? Format.rate($0) : starting } ?? starting)
        return speed + " · " + f.reach.route
    }

    private func receiveButton(fill: Bool) -> some View {
        Button {
            store.flipped = false
            store.open(.me)
            store.meTab = 0
            showMain()
        } label: {
            Text("Receive with code…")
                .fixedSize()
                .frame(maxWidth: fill ? .infinity : nil)
        }
    }

    private var openButton: some View {
        Button { showMain() } label: {
            Text("Open Hopdrop").fixedSize().frame(maxWidth: .infinity)
        }
    }

    private func showMain() {
        NSApp.windows.first { $0.className.contains("MenuBarExtra") }?.close()
        openWindow(id: "main")
        NSApp.activate()
    }
}

/// The menu bar item: the mark, and the overall progress while sending.
struct QuickDropLabel: View {
    @Environment(Store.self) private var store

    var body: some View {
        HStack(spacing: 4) {
            Image(nsImage: MenuBarIcon.image)
            if let t = store.totalProgress {
                Text("\(Int(t))%").monospacedDigit()
            }
        }
    }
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
