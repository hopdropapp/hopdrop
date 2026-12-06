import SwiftUI
import UniformTypeIdentifiers

/// The bottom bar: the pocket, the shelf of earlier batches, and whatever is
/// in flight right now. It never flips and never hides.
struct DockBar: View {
    @Environment(\.theme) private var theme
    @Environment(Store.self) private var store

    var body: some View {
        HStack(spacing: 16) {
            HStack(spacing: 8) {
                if let pocket = store.pocket {
                    PocketCard(batch: pocket)
                } else {
                    EmptyPocket()
                }
                ForEach(store.shelf.prefix(3)) { ShelfTile(batch: $0) }
                if !store.shelf.isEmpty { MoreTile() }
            }
            .fixedSize()
            if store.flights.isEmpty {
                Text("Nothing in flight. Click a bubble to \(store.verbLower) your pocket there.")
                    .font(.system(size: 12))
                    .foregroundStyle(theme.palette.muted)
                    .lineLimit(1)
                    .frame(maxWidth: .infinity, alignment: .leading)
            } else {
                // More than fit scroll sideways; the newest, on the right, stays in view.
                ScrollView(.horizontal, showsIndicators: false) {
                    HStack(spacing: 10) {
                        ForEach(store.flights) { FlightChip(flight: $0) }
                    }
                    .padding(.vertical, 4)
                }
                .defaultScrollAnchor(.trailing, for: .sizeChanges)
                .defaultScrollAnchor(.trailing, for: .initialOffset)
                .frame(maxWidth: .infinity, alignment: .leading)
            }
        }
        .padding(.horizontal, 16)
        .frame(height: 92)
        .background(theme.isGlass ? AnyShapeStyle(.clear) : AnyShapeStyle(theme.palette.win))
        .overlay(alignment: .top) { Rectangle().fill(theme.palette.line).frame(height: 1) }
        .animation(.spring(duration: 0.3, bounce: 0.25), value: store.flights.map(\.id))
        .animation(.spring(duration: 0.3, bounce: 0.25), value: store.shelf.map(\.id))
    }
}

/// Drags a batch onto a bubble, by id.
private func batchDrag(_ id: String) -> NSItemProvider {
    NSItemProvider(object: (Drops.batchPrefix + id) as NSString)
}

// MARK: - Pocket

private struct PocketCard: View {
    @Environment(\.theme) private var theme
    @Environment(Store.self) private var store
    var batch: Batch
    @State private var wiggle = false

    var body: some View {
        let p = theme.palette
        let sent = batch.sentTo
        let to = sent.isEmpty
            ? String(localized: "Click bubbles to \(store.verbLower)")
            : "→ " + sent.prefix(2).map { store.name(of: $0) }.joined(separator: ", ") + (sent.count > 2 ? " +\(sent.count - 2)" : "")
        HStack(spacing: 12) {
            if batch.kind == .text {
                Image(systemName: batch.exts.first == "URL" ? "link" : "text.quote")
                    .font(.system(size: 20, weight: .semibold))
                    .foregroundStyle(p.onAccent)
                    .frame(width: 44, height: 44)
                    .background(p.pkt, in: theme.tagShape(10))
                    .overlay(theme.tagShape(10).strokeBorder(p.pktStroke, lineWidth: 1.5))
                    .padding(.horizontal, 6)
            } else {
                FileStack(kinds: batch.exts)
            }
            VStack(alignment: .leading, spacing: 1) {
                Text(theme.title(batch.name)).font(theme.display(15)).foregroundStyle(p.text)
                    .help(batch.text ?? batch.name)
                Text(batch.meta).font(.system(size: 11.5)).foregroundStyle(p.muted)
                Text(to).font(.system(size: 11.5, weight: .semibold)).foregroundStyle(sent.isEmpty ? p.ink : p.okFg)
            }
            .lineLimit(1)
            Spacer(minLength: 4)
            VStack(spacing: 6) {
                Button { batch.kind == .text ? store.openText() : store.chooseFiles() } label: { Text("+").frame(minWidth: 28) }
                    .buttonStyle(.small())
                    .help(batch.kind == .text ? "Edit or start new text" : "Add files")
                    .accessibilityLabel(batch.kind == .text ? "Edit or start new text" : "Add files")
                Button { withAnimation { store.emptyPocket() } } label: { Text("New").frame(minWidth: 28) }
                    .buttonStyle(.small())
                    .help("New batch")
                    .accessibilityLabel("Start a new batch")
            }
            .fixedSize()
        }
        .padding(.leading, 8)
        .padding(.trailing, 10)
        .frame(width: 290, height: 64)
        .surface(RoundedRectangle(cornerRadius: theme.traits.radius, style: .continuous),
                 fill: p.card, border: p.cardBorder, shadows: p.btnShadow)
        .rotationEffect(.degrees(wiggle ? 1.5 : 0))
        .onChange(of: store.nudge) {
            withAnimation(.spring(duration: 0.18, bounce: 0.8)) { wiggle = true }
            withAnimation(.spring(duration: 0.3, bounce: 0.6).delay(0.18)) { wiggle = false }
        }
        .removable(help: "Remove from pocket", label: "Remove \(batch.name) from your pocket") {
            store.confirm = .pocket(name: batch.name)
        }
        .onDrag { batchDrag(batch.id) }
        .accessibilityElement(children: .contain)
        .accessibilityLabel(sent.isEmpty ? "\(batch.name), \(batch.meta). Drag onto a device"
                                         : "\(batch.name), \(batch.meta), sent to \(sent.count). Drag onto a device")
    }
}

private struct EmptyPocket: View {
    @Environment(\.theme) private var theme
    @Environment(Store.self) private var store
    @State private var targeted = false

    var body: some View {
        let p = theme.palette
        let shape = RoundedRectangle(cornerRadius: theme.traits.radius, style: .continuous)
        VStack(alignment: .leading, spacing: 7) {
            HStack(alignment: .firstTextBaseline, spacing: 8) {
                Text(theme.title(String(localized: "Pocket is empty"))).font(theme.display(14)).foregroundStyle(p.text)
                Text("drop files or", comment: "Empty pocket: followed by the Files, Text and Paste buttons")
                    .font(.system(size: 11.5)).foregroundStyle(p.muted)
            }
            .lineLimit(1)
            HStack(spacing: 6) {
                Button("Files") { store.chooseFiles() }.buttonStyle(.small())
                Button("Text") { store.openText() }.buttonStyle(.small())
                Button("Paste") { store.paste() }.buttonStyle(.small()).help("⌘V")
            }
        }
        .padding(.horizontal, 14)
        .frame(width: 290, height: 64, alignment: .leading)
        .background(targeted ? p.soft : p.field, in: shape)
        .overlay(shape.strokeBorder(p.ink, style: StrokeStyle(lineWidth: 2, dash: [6, 4])))
        .onDrop(of: [.fileURL, .plainText], isTargeted: $targeted) { Drops.handle($0, store: store, device: nil) }
    }
}

/// Three fanned file cards, like the design's pocket.
private struct FileStack: View {
    @Environment(\.theme) private var theme
    var kinds: [String]

    var body: some View {
        let p = theme.palette
        let fills = [p.pkt, p.c2, p.card]
        let inks = [p.onAccent, p.c2Text, p.text]
        let shown = kinds.isEmpty ? ["FILE"] : Array(kinds.prefix(3))
        ZStack {
            ForEach(Array(shown.enumerated()), id: \.offset) { i, kind in
                theme.tagShape(4)
                    .fill(fills[i])
                    .overlay(theme.tagShape(4).strokeBorder(p.pktStroke, lineWidth: 1))
                    .overlay(alignment: .bottomLeading) {
                        Text(kind).font(.system(size: 7, weight: .heavy)).foregroundStyle(inks[i]).padding(4)
                    }
                    .frame(width: 30, height: 38)
                    .rotationEffect(.degrees(Double(i - 1) * -10))
                    .offset(x: CGFloat(i) * 8 - 8)
            }
        }
        .frame(width: 56, height: 50)
    }
}

// MARK: - Shelf

private struct ShelfTile: View {
    @Environment(\.theme) private var theme
    @Environment(Store.self) private var store
    var batch: Batch

    var body: some View {
        let p = theme.palette
        let shape = RoundedRectangle(cornerRadius: min(theme.traits.radius, 14), style: .continuous)
        let names = batch.sentTo.map { store.name(of: $0) }.joined(separator: ", ")
        let tip = batch.sentTo.isEmpty
            ? String(localized: "\(batch.name), not sent yet. Click to use, or drag onto a bubble")
            : String(localized: "\(batch.name), sent to \(names). Click to use, or drag onto a bubble")
        Button {
            store.pickFromShelf(batch)
        } label: {
            VStack(spacing: 5) {
                ExtBadge(text: batch.kind == .text ? "TXT" : batch.exts.first ?? "FILE")
                Text(batch.sentTo.isEmpty ? "new" : "→ \(batch.sentTo.count)",
                     comment: "Shelf tile: “new” is a batch not sent yet, otherwise how many devices it went to")
                    .font(.system(size: 10.5, weight: .semibold))
                    .foregroundStyle(batch.sentTo.isEmpty ? p.muted : p.okFg)
            }
            .frame(width: 50, height: 64)
            .background(p.card, in: shape)
            .overlay(shape.strokeBorder(p.line))
            .contentShape(shape)
        }
        .buttonStyle(.plain)
        .help(tip)
        .accessibilityLabel(tip)
        .removable(help: "Remove from shelf", label: "Remove \(batch.name) from the shelf") {
            store.confirm = .shelfItem(id: batch.id, name: batch.name)
        }
        .onDrag { batchDrag(batch.id) }
    }
}

/// The × on the corner of a hovered pocket or shelf tile. It sticks out
/// past the tile, so being over it counts as being over the tile: otherwise
/// it would vanish under the pointer and come back, again and again.
private struct Removable: ViewModifier {
    @Environment(\.theme) private var theme
    var help: LocalizedStringResource
    var label: LocalizedStringResource
    var action: () -> Void
    @State private var overTile = false
    @State private var overBadge = false

    func body(content: Content) -> some View {
        let p = theme.palette
        content
            .onHover { overTile = $0 }
            .overlay(alignment: .topTrailing) {
                if overTile || overBadge {
                    Button(action: action) {
                        Image(systemName: "xmark")
                            .font(.system(size: 8, weight: .heavy))
                            .foregroundStyle(p.text)
                            .frame(width: 18, height: 18)
                            .background(p.card, in: theme.controlShape)
                            .overlay(theme.controlShape.strokeBorder(p.line))
                            .contentShape(theme.controlShape)
                    }
                    .buttonStyle(.plain)
                    .onHover { overBadge = $0 }
                    .offset(x: 6, y: -6)
                    .help(Text(help))
                    .accessibilityLabel(Text(label))
                }
            }
    }
}

private extension View {
    func removable(help: LocalizedStringResource, label: LocalizedStringResource, action: @escaping () -> Void) -> some View {
        modifier(Removable(help: help, label: label, action: action))
    }
}

/// A file type tag on a colored square.
private struct ExtBadge: View {
    @Environment(\.theme) private var theme
    var text: String
    var size: CGFloat = 28

    var body: some View {
        Text(text.prefix(4))
            .font(.system(size: 8, weight: .heavy))
            .foregroundStyle(theme.palette.onAccent)
            .frame(width: size, height: size)
            .background(theme.palette.pkt, in: theme.tagShape(5))
    }
}

private struct MoreTile: View {
    @Environment(\.theme) private var theme
    @Environment(Store.self) private var store

    var body: some View {
        let p = theme.palette
        let n = store.shelf.count
        let shape = RoundedRectangle(cornerRadius: min(theme.traits.radius, 14), style: .continuous)
        Button {
            withAnimation(.spring(duration: 0.25)) {
                store.textOpen = false
                store.shelfOpen.toggle()
            }
        } label: {
            VStack(spacing: 4) {
                Text(n > 3 ? "+\(n - 3)" : "⋯").font(.system(size: 15, weight: .bold))
                Text(n > 3 ? "more" : "all", comment: "Shelf tile under “+3” (more batches) or “⋯” (show all batches)")
                    .font(.system(size: 10.5))
            }
            .foregroundStyle(p.text)
            .frame(width: 50, height: 64)
            .background(p.card, in: shape)
            .overlay(shape.strokeBorder(store.shelfOpen ? p.accent : p.line, lineWidth: store.shelfOpen ? 2 : 1))
            .contentShape(shape)
        }
        .buttonStyle(.plain)
        .onGeometryChange(for: CGRect.self) { $0.frame(in: .named(MainView.space)) } action: { store.shelfTileFrame = $0 }
        .help(n == 1 ? "Show the batch on the shelf" : "Show all \(n) batches on the shelf")
        .accessibilityLabel(n == 1 ? "Show the batch on the shelf" : "Show all \(n) batches on the shelf")
    }
}

// MARK: - Flights

private struct FlightChip: View {
    @Environment(\.theme) private var theme
    @Environment(Store.self) private var store
    var flight: Flight
    @State private var hovering = false

    var body: some View {
        let p = theme.palette
        let f = flight
        let selected = store.lane == .detail && store.detailID == f.id && !store.flipped
        let failed = f.failure != nil
        let pct = f.done ? (failed ? "×" : "✓") : f.asking > 0 ? "…" : "\(Int(f.progress))%"
        Button {
            withAnimation(.spring(duration: 0.3)) {
                store.flipped = false
                store.openDetail(f.id)
            }
        } label: {
            HStack(spacing: 10) {
                PacketGlyph(glyph: theme.traits.glyph, size: 16, fill: failed ? p.warnFg : f.done ? p.okFg : p.pkt)
                VStack(alignment: .leading, spacing: 4) {
                    HStack(alignment: .firstTextBaseline, spacing: 8) {
                        Text((f.outgoing ? "→ " : "← ") + store.name(of: f.deviceID))
                            .font(.system(size: 12.5, weight: .semibold)).foregroundStyle(p.text)
                        Spacer(minLength: 0)
                        Text(pct).font(.system(size: 12, weight: .bold))
                            .foregroundStyle(failed ? p.warnFg : f.done ? p.okFg : p.ink).monospacedDigit()
                            // A finished one shows × here on hover, to clear it.
                            .opacity(f.done && hovering ? 0 : 1)
                    }
                    Text(f.title + " · " + Self.sub(f, store: store))
                        .font(.system(size: 11)).foregroundStyle(p.muted)
                    GeometryReader { g in
                        ZStack(alignment: .leading) {
                            theme.controlShape.fill(p.track)
                            theme.controlShape.fill(f.done ? p.okFg : p.arc).frame(width: g.size.width * f.progress / 100)
                        }
                    }
                    .frame(height: 4)
                    .animation(.linear(duration: 0.4), value: f.progress)
                }
                .lineLimit(1)
            }
            .padding(.horizontal, 12)
            .frame(width: 224, height: 58)
            .background(selected ? p.soft : p.card, in: .rect(cornerRadius: min(theme.traits.radius, 14)))
            .overlay(RoundedRectangle(cornerRadius: min(theme.traits.radius, 14))
                .strokeBorder(selected ? p.accent : p.line, lineWidth: selected ? 2 : 1))
            .contentShape(Rectangle())
        }
        .buttonStyle(.plain)
        .overlay(alignment: .topTrailing) {
            if f.done && hovering {
                Button { withAnimation(.spring(duration: 0.3)) { store.clearFlight(f.id) } } label: {
                    Image(systemName: "xmark")
                        .font(.system(size: 8, weight: .heavy))
                        .foregroundStyle(p.text)
                        .frame(width: 18, height: 18)
                        .background(p.card, in: theme.controlShape)
                        .overlay(theme.controlShape.strokeBorder(p.line))
                }
                .buttonStyle(.plain)
                .padding(.top, 8)
                .padding(.trailing, 8)
                .help("Remove")
                .accessibilityLabel("Remove \(f.title) from the dock")
            }
        }
        .onHover { hovering = $0 }
        .contextMenu {
            if f.done {
                Button("Remove") { withAnimation(.spring(duration: 0.3)) { store.clearFlight(f.id) } }
            }
            if store.anyFinished {
                Button("Clear finished") { withAnimation(.spring(duration: 0.3)) { store.clearFinished() } }
            }
        }
        .help(f.batch == nil ? "" : "Drag onto a bubble to send this batch there too")
        .onDrag { f.batch.map { batchDrag($0.id) } ?? NSItemProvider() }
        .transition(.scale(scale: 0.8).combined(with: .opacity))
    }

    static func sub(_ f: Flight, store: Store) -> String {
        if f.done {
            if let failure = f.failureTitle { return failure }
            if f.outgoing { return String(localized: "Landed", comment: "Transfer status: the files reached the other device") }
            return f.folder.map { String(localized: "Saved to \($0)") } ?? String(localized: "Saved to Downloads")
        }
        if f.asking > 0 { return String(localized: "Waiting for them to accept") }
        if f.paused { return String(localized: "Paused", comment: "Transfer status") }
        let starting = String(localized: "starting", comment: "Transfer status: connected, no speed measured yet")
        let speed = store.demo
            ? (["lan": "112 MB/s", "direct": "38 MB/s", "relay": "3.1 MB/s"][f.reach.rawValue] ?? "")
            : (f.rate.map { $0 > 0 ? Format.rate($0) : starting } ?? starting)
        return speed + " · " + f.reach.route
    }
}

// MARK: - Popovers above the dock

/// Grows a view out of a point and shrinks it back there. The point is in
/// points from the view's bottom-left corner, so it needs no height up front:
/// the anchor is worked out from the size the view is laid out at, which a
/// visual effect reads without feeding back into layout.
struct GrowOut: Transition {
    var from: CGPoint

    func body(content: Content, phase: TransitionPhase) -> some View {
        let from = from
        let scale = phase.isIdentity ? 1 : 0.08
        content
            .visualEffect { view, proxy in
                let size = proxy.size
                return view.scaleEffect(scale, anchor: UnitPoint(x: from.x / max(size.width, 1),
                                                                 y: 1 + from.y / max(size.height, 1)))
            }
            .opacity(phase.isIdentity ? 1 : 0)
    }
}

/// Every batch on the shelf.
struct ShelfPopover: View {
    @Environment(\.theme) private var theme
    @Environment(Store.self) private var store

    var body: some View {
        let p = theme.palette
        let n = store.shelf.count
        // The list's height comes from the row count rather than from the
        // scroll view measuring itself: that measured a frame late whenever a
        // batch arrived, so the scroller flickered on and off and the rows
        // shook from side to side.
        let fullHeight = CGFloat(n) * Self.rowHeight + CGFloat(max(n - 1, 0))
        let scrolls = fullHeight > Self.maxListHeight
        VStack(alignment: .leading, spacing: 8) {
            HStack {
                Kicker(text: "Shelf · \(n) batches")
                Spacer()
                CloseButton { withAnimation { store.shelfOpen = false } }
            }
            ScrollView {
                VStack(spacing: 0) {
                    ForEach(store.shelf) { b in
                        let names = b.sentTo.map { store.name(of: $0) }.joined(separator: ", ")
                        HStack(spacing: 10) {
                            Button { store.pickFromShelf(b) } label: {
                                HStack(spacing: 10) {
                                    ExtBadge(text: b.kind == .text ? "TXT" : b.exts.first ?? "FILE", size: 26)
                                    VStack(alignment: .leading, spacing: 1) {
                                        Text(b.name).font(.system(size: 13, weight: .semibold)).foregroundStyle(p.text)
                                        Text(b.sentTo.isEmpty ? "\(b.meta) · not sent yet" : "\(b.meta) · sent to \(names)")
                                            .font(.system(size: 11))
                                            .foregroundStyle(b.sentTo.isEmpty ? p.muted : p.okFg)
                                    }
                                    .lineLimit(1)
                                    Spacer(minLength: 0)
                                }
                                .contentShape(Rectangle())
                            }
                            .buttonStyle(RowButtonStyle())
                            .help("Put in pocket, or drag onto a bubble")
                            .onDrag { batchDrag(b.id) }
                            Button { store.confirm = .shelfItem(id: b.id, name: b.name) } label: {
                                Image(systemName: "xmark").font(.system(size: 10, weight: .bold)).foregroundStyle(p.muted)
                                    .frame(width: 22, height: 22).contentShape(Rectangle())
                            }
                            .buttonStyle(.plain)
                            .help("Remove from shelf")
                            .accessibilityLabel("Remove \(b.name) from the shelf")
                        }
                        .frame(height: Self.rowHeight)
                        if b.id != store.shelf.last?.id { Rectangle().fill(p.line).frame(height: 1) }
                    }
                }
            }
            .rowHighlightRoom()
            // While it all fits there is no scroller, even for the moment the
            // list is still growing to fit a new row.
            .scrollIndicators(scrolls ? .automatic : .never)
            .scrollDisabled(!scrolls)
            .frame(height: min(fullHeight, Self.maxListHeight))
            HStack {
                Small("Removing keeps files and History")
                Spacer()
                Button("Clear shelf") { store.confirm = .shelfAll(count: n) }.buttonStyle(.small())
            }
        }
        .padding(14)
        .frame(width: Self.width)
        .popoverSurface()
        .accessibilityElement(children: .contain)
        .accessibilityLabel("All batches")
    }

    private static let width: CGFloat = 340
    private static let rowHeight: CGFloat = 40
    /// Seven rows; more scroll.
    private static let maxListHeight: CGFloat = 7 * rowHeight + 6
}

/// Write text to send.
struct TextComposer: View {
    @Environment(\.theme) private var theme
    @Environment(Store.self) private var store
    @FocusState private var focused: Bool

    var body: some View {
        @Bindable var store = store
        let p = theme.palette
        VStack(alignment: .leading, spacing: 10) {
            HStack {
                Kicker(text: "Text")
                Spacer()
                CloseButton { withAnimation { store.textOpen = false } }
            }
            ZStack(alignment: .topLeading) {
                if store.textDraft.isEmpty {
                    Text("Type or paste. It arrives as text they can copy, not as a file.")
                        .font(.system(size: 13))
                        .foregroundStyle(p.muted)
                        .padding(.horizontal, 10)
                        .padding(.vertical, 8)
                        .allowsHitTesting(false)
                }
                TextEditor(text: $store.textDraft)
                    .font(.system(size: 13))
                    .foregroundStyle(p.text)
                    .scrollContentBackground(.hidden)
                    .scrollIndicators(.never)
                    .padding(.horizontal, 5)
                    .padding(.vertical, 8)
                    .focused($focused)
                    .accessibilityLabel("Text to send")
            }
            .frame(height: 96)
            .background(p.field, in: .rect(cornerRadius: theme.smallRadius))
            .overlay(RoundedRectangle(cornerRadius: theme.smallRadius).strokeBorder(focused ? p.accent : p.line))
            HStack {
                Small(store.textDraft.isEmpty ? "Arrives as copyable text" : "\(store.textDraft.count) characters")
                Spacer()
                Button("Put in pocket") { withAnimation { store.putText() } }
                    .buttonStyle(.small(.primary))
                    .keyboardShortcut(.return, modifiers: .command)
                    .disabled(store.textDraft.trimmingCharacters(in: .whitespacesAndNewlines).isEmpty)
            }
        }
        .padding(14)
        .frame(width: 340)
        .popoverSurface()
        .onAppear { focused = true }
        .transition(.scale(scale: 0.94, anchor: .bottomLeading).combined(with: .opacity))
        .accessibilityElement(children: .contain)
        .accessibilityLabel("Write text")
    }
}
