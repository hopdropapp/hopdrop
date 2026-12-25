import SwiftUI

/// The card beside the orbit. What it shows follows what you clicked.
struct LaneView: View {
    @Environment(Store.self) private var store
    @Environment(\.accessibilityReduceMotion) private var reduceMotion
    /// The lane on screen, and the one fading out under it.
    @State private var shown: Lane?
    @State private var leaving: Lane?
    /// 0 while the new card waits off to the right, 1 once it is in place.
    @State private var entered: CGFloat = 1
    @State private var run = 0

    var body: some View {
        let lane = shown ?? store.shownLane
        ZStack(alignment: .topTrailing) {
            if let leaving {
                card(leaving)
                    .opacity(1 - entered)
                    .allowsHitTesting(false)
                    .accessibilityHidden(true)
            }
            card(lane)
                .offset(x: reduceMotion ? 0 : (1 - entered) * 380)
                .opacity(entered)
        }
        // Driven by hand rather than by view transitions: those were skipped
        // when the lane changed again before the last change had finished,
        // and a change from the toolbar arrived without its animation.
        .onChange(of: store.shownLane, initial: true) { _, new in
            guard new != shown else { return }
            guard let current = shown else {
                shown = new
                return
            }
            run += 1
            let mine = run
            var still = Transaction()
            still.disablesAnimations = true
            withTransaction(still) {
                leaving = current
                shown = new
                entered = 0
            }
            Task { @MainActor in
                withAnimation(reduceMotion ? .easeInOut(duration: 0.2) : .spring(duration: 0.32, bounce: 0.25)) {
                    entered = 1
                } completion: {
                    if run == mine { leaving = nil }
                }
            }
        }
    }

    @ViewBuilder
    private func card(_ lane: Lane) -> some View {
        switch lane {
        case .log: FlightLogCard()
        case .history: HistoryCard()
        case .crowd: CrowdCard()
        case .me: ReceiveCard()
        case .invite: InviteCard()
        case .incoming: IncomingCard()
        case .detail: TransferCard()
        }
    }
}

// MARK: - Flight log

struct FlightLogCard: View {
    @Environment(\.theme) private var theme
    @Environment(Store.self) private var store

    var body: some View {
        let p = theme.palette
        VStack(alignment: .leading, spacing: 11) {
            Kicker(text: "Flight log")
            CardTitle(text: theme.traits.uppercase ? "Recent" : theme.style == .hop ? "What hopped lately" : "What went lately")
            SoftBox {
                // Markdown keeps each tip one sentence for translators; the ** part is bold.
                tip("**Click bubbles** to \(store.verbLower) your pocket to one person or several. It stays filled until you start a new batch.")
                tip("**Earlier batches** wait on the shelf beside the pocket. Click one, or drag it onto a bubble.")
                tip("**Text and the clipboard** work too: Text, Paste, or ⌘V anywhere.")
                tip("**Click yourself** to receive. ⌘K finds everything else.")
            }
            VStack(spacing: 0) {
                ForEach(store.history.prefix(3)) { h in
                    Button { store.openEntry(h) } label: {
                        HStack(spacing: 12) {
                            DirectionBadge(outgoing: h.outgoing)
                            VStack(alignment: .leading, spacing: 1) {
                                Text(h.title).font(.system(size: 13, weight: .semibold)).foregroundStyle(p.text)
                                Text(h.outgoing ? "to \(h.deviceName) · \(h.how)" : "from \(h.deviceName) · \(h.how)")
                                    .font(.system(size: 11.5)).foregroundStyle(p.muted)
                            }
                            .lineLimit(1)
                            Spacer(minLength: 8)
                            Text(Format.when(h.date)).font(.system(size: 11.5)).foregroundStyle(p.muted)
                        }
                        .padding(.vertical, 9)
                    }
                    .buttonStyle(RowButtonStyle())
                    Divider().overlay(p.line)
                }
                if store.history.isEmpty {
                    Small("Nothing yet. Things you send and receive show up here.").padding(.vertical, 8)
                }
            }
        }
        .laneCard()
    }

    private func tip(_ text: LocalizedStringKey) -> some View {
        Text(text).fixedSize(horizontal: false, vertical: true)
    }
}

// MARK: - History

struct HistoryCard: View {
    @Environment(\.theme) private var theme
    @Environment(Store.self) private var store
    /// The rows' own height, so the card hugs a short list and only a long
    /// one fills the lane and scrolls.
    @State private var listHeight: CGFloat = 80

    var body: some View {
        @Bindable var store = store
        let p = theme.palette
        let rows = store.historyRows
        VStack(alignment: .leading, spacing: 11) {
            CardHeader(kicker: "History") { store.closeLane() }
            VStack(alignment: .leading, spacing: 2) {
                CardTitle(text: "\(store.history.count) transfers")
                Small("Kept on this Mac only")
            }
            SegmentedTabs(labels: ["All", "Sent", "Received"], selection: $store.historyTab)
            ScrollView {
                LazyVStack(spacing: 0) {
                    ForEach(rows) { h in
                        HistoryRow(entry: h)
                        Divider().overlay(p.line)
                    }
                    if rows.isEmpty {
                        Small("Nothing here yet.").frame(maxWidth: .infinity).padding(.vertical, 24)
                    }
                }
                .onGeometryChange(for: CGFloat.self) { $0.size.height } action: { listHeight = $0 }
            }
            .frame(maxHeight: listHeight)
            .scrollIndicators(.automatic)
            .rowHighlightRoom()
            HStack {
                Small("Removing an entry keeps the file")
                Spacer()
                Button("Clear history") { store.confirm = .historyAll(count: store.history.count) }
                    .buttonStyle(.secondary)
                    .disabled(store.history.isEmpty)
            }
        }
        .laneCard()
    }
}

private struct HistoryRow: View {
    @Environment(\.theme) private var theme
    @Environment(Store.self) private var store
    var entry: HistoryEntry

    var body: some View {
        let p = theme.palette
        let h = entry
        HStack(spacing: 4) {
            Button { store.openEntry(h) } label: {
                HStack(spacing: 10) {
                    DirectionBadge(outgoing: h.outgoing)
                    VStack(alignment: .leading, spacing: 1) {
                        Text(h.title).font(.system(size: 13, weight: .semibold)).foregroundStyle(p.text)
                        Text(subtitle).font(.system(size: 11.5)).foregroundStyle(p.muted)
                    }
                    .lineLimit(1)
                    Spacer(minLength: 0)
                }
                .padding(.vertical, 8)
                .padding(.horizontal, 2)
            }
            .buttonStyle(RowButtonStyle())
            .help(h.isText ? "Click to copy" : h.outgoing ? "Click to show in Finder" : "Click to open")

            Menu {
                if h.isText {
                    Button("Copy text") { store.openEntry(h) }
                } else {
                    if !h.outgoing { Button("Open") { store.openEntry(h) } }
                    Button(h.folder.map { "Show in \($0)" } ?? "Show in Finder") { store.showEntry(h) }
                }
                Button("\(store.verb) to others…") { store.resend(h) }
                Divider()
                Button("Remove from history", role: .destructive) {
                    store.confirm = .historyItem(id: h.id, name: h.title, isText: h.isText)
                }
            } label: {
                Image(systemName: "ellipsis")
                    .font(.system(size: 13, weight: .bold))
                    .foregroundStyle(p.muted)
                    .frame(width: 28, height: 28)
                    .contentShape(Rectangle())
            }
            .menuStyle(.button)
            .buttonStyle(.plain)
            .menuIndicator(.hidden)
            .fixedSize()
            .accessibilityLabel("More for \(h.title)")
        }
    }

    private var subtitle: String {
        let h = entry
        let when = Format.when(h.date)
        switch (h.outgoing, h.folder) {
        case (true, nil):
            return String(localized: "to \(h.deviceName) · \(h.detail) · \(when)",
                          comment: "History row: device, what was sent, when")
        case (true, let folder?):
            return String(localized: "to \(h.deviceName) · \(h.detail) · in \(folder) · \(when)",
                          comment: "History row: device, what was sent, the folder it came from, when")
        case (false, nil):
            return String(localized: "from \(h.deviceName) · \(h.detail) · \(when)",
                          comment: "History row: device, what was received, when")
        case (false, let folder?):
            return String(localized: "from \(h.deviceName) · \(h.detail) · in \(folder) · \(when)",
                          comment: "History row: device, what was received, the folder it was saved in, when")
        }
    }
}

// MARK: - All devices

struct CrowdCard: View {
    @Environment(\.theme) private var theme
    @Environment(Store.self) private var store

    var body: some View {
        @Bindable var store = store
        let p = theme.palette
        let f = store.crowdFilter
        let sections = store.crowdSections()
        let onlineCount = store.everyoneIDs.filter { store.devices[$0]?.reach != .offline }.count
        VStack(alignment: .leading, spacing: 11) {
            CardHeader(kicker: f == "off" ? "Offline" : f != nil ? "Devices" : "Everyone around") { store.closeLane() }
            HStack(alignment: .bottom) {
                VStack(alignment: .leading, spacing: 2) {
                    CardTitle(text: crowdTitle(f, online: onlineCount))
                    Small(f == "off" ? "They come back on their own" : "Pin one to keep it on the ring")
                }
                Spacer()
                if f != nil {
                    Button("Show all") { store.crowdFilter = nil }.buttonStyle(.small())
                }
            }
            ThemedField(placeholder: "Find a device", text: $store.crowdQuery)
            ScrollView {
                LazyVStack(alignment: .leading, spacing: 0) {
                    ForEach(sections, id: \.title) { section in
                        Text(section.title.uppercased())
                            .font(.system(size: 10.5, weight: .bold))
                            .tracking(0.8)
                            .foregroundStyle(p.muted)
                            .padding(.top, 10)
                            .padding(.bottom, 4)
                        ForEach(section.ids, id: \.self) { id in
                            if let d = store.devices[id] { CrowdRow(device: d) }
                        }
                    }
                    if sections.isEmpty {
                        Small("No device by that name.").frame(maxWidth: .infinity).padding(.vertical, 24)
                    }
                }
            }
            .rowHighlightRoom()
        }
        .frame(maxHeight: .infinity, alignment: .top)
        .laneCard()
    }

    /// The filter is "off", "owner:<name>", or nil for everyone.
    private func crowdTitle(_ f: String?, online: Int) -> LocalizedStringResource {
        if f == "off" { return "Not around right now" }
        if let f {
            let owner = String(f.dropFirst(6))
            return "\(owner)’s devices"
        }
        return "\(online) devices"
    }
}

private struct CrowdRow: View {
    @Environment(\.theme) private var theme
    @Environment(Store.self) private var store
    var device: Device

    var body: some View {
        let p = theme.palette
        let d = device
        let off = d.reach == .offline
        let pinned = store.pins.contains(d.id)
        HStack(spacing: 4) {
            Button {
                if off { return store.say("\(d.name) is offline") }
                store.closeLane()
                store.send(to: d.id)
            } label: {
                HStack(spacing: 10) {
                    Image(systemName: d.icon.symbol)
                        .font(.system(size: 15))
                        .foregroundStyle(p.bubIcon)
                        .frame(width: 34, height: 34)
                        .background(p.bub, in: theme.traits.bubbleShape.shape)
                        .overlay(theme.traits.bubbleShape.shape.strokeBorder(p.line))
                    VStack(alignment: .leading, spacing: 1) {
                        Text(d.name).font(.system(size: 13, weight: .semibold)).foregroundStyle(p.text)
                        Text(d.kind + (off ? "" : " · " + d.reach.label)).font(.system(size: 11.5)).foregroundStyle(p.muted)
                    }
                    .lineLimit(1)
                    Spacer(minLength: 0)
                }
                .padding(.vertical, 5)
                .padding(.horizontal, 2)
                .opacity(off ? 0.5 : 1)
            }
            .buttonStyle(RowButtonStyle())
            .accessibilityLabel(off ? "\(d.name), offline" : "\(store.verb) your pocket to \(d.name)")

            Button { store.togglePin(d.id) } label: {
                Image(systemName: pinned ? "pin.fill" : "pin")
                    .font(.system(size: 13, weight: .semibold))
                    .foregroundStyle(pinned ? p.accent : p.muted)
                    .frame(width: 30, height: 30)
                    .contentShape(Rectangle())
            }
            .buttonStyle(.plain)
            .help(pinned ? "Unpin \(d.name)" : "Keep on the ring: \(d.name)")
            .accessibilityLabel(pinned ? "Unpin \(d.name)" : "Keep on the ring: \(d.name)")
        }
    }
}

// MARK: - Receive

struct ReceiveCard: View {
    @Environment(\.theme) private var theme
    @Environment(Store.self) private var store

    var body: some View {
        @Bindable var store = store
        let p = theme.palette
        VStack(alignment: .leading, spacing: 11) {
            CardHeader(kicker: "Receive · this Mac") { store.closeLane() }
            CardTitle(text: .verbatim(store.deviceName))
            Small(visibleLine)
            SegmentedTabs(labels: ["Enter code", "My QR"], selection: $store.meTab)
            if store.meTab == 0 {
                Text("Paste or type what they sent you").font(.system(size: 13, weight: .semibold)).foregroundStyle(p.text)
                HStack(spacing: 6) {
                    ThemedField(placeholder: "maple river orbit, a link, or hd1:…", text: $store.rxInput) { store.connectCode() }
                        .disabled(store.redeeming)
                    Button("Paste") { store.pasteCode() }.buttonStyle(ThemedButtonStyle(kind: .secondary, height: 30))
                }
                Small(.verbatim(store.codeHint))
                if let known = store.alreadyPaired {
                    VStack(alignment: .leading, spacing: 8) {
                        Text("Already paired with \(known)").font(.system(size: 13, weight: .semibold))
                        HStack {
                            Spacer()
                            Button("Done") { store.dismissAlreadyPaired() }.buttonStyle(.primary)
                        }
                    }
                    .frame(maxWidth: .infinity, alignment: .leading)
                    .padding(12)
                    .background(p.soft, in: .rect(cornerRadius: min(theme.traits.radius, 12)))
                } else if store.rxReply {
                    VStack(alignment: .leading, spacing: 8) {
                        Text("Send this reply back").font(.system(size: 13, weight: .semibold))
                        CopyRow(text: store.replyCode, key: "reply", message: "Copied your reply code")
                        Small(store.redeeming ? "Trying to reach them. Connects the moment they paste it."
                                              : "Connects the moment they paste it, if they do within a minute.")
                        if store.demo {
                            Button("Prototype: they pasted it") { store.startIncoming() }.buttonStyle(.proto)
                        }
                    }
                    .padding(12)
                    .background(p.soft, in: .rect(cornerRadius: min(theme.traits.radius, 12)))
                } else {
                    Button(store.redeeming ? "Waiting for them…" : store.checkingCode ? "Finding them…"
                           : store.codeKind == .manual ? "Make reply code" : "Connect") {
                        store.connectCode()
                    }
                    .buttonStyle(.primary)
                    .disabled(store.redeeming || store.checkingCode || store.codeKind == .empty || store.codeKind == .bad)
                    Small(store.redeeming ? "Looking them up. Then they check the safety number and say yes on their side."
                                          : "One box for all three: pickup codes, invite links and manual codes. No account, no server of ours.")
                }
                if store.redeeming {
                    // The person who made the code sees these digits with your request.
                    VStack(alignment: .leading, spacing: 6) {
                        Text("Waiting for them to say yes").font(.system(size: 13, weight: .semibold))
                        Small("Check their screen shows the same safety number.")
                        if let n = store.redeemSafetyNumber {
                            Text(n)
                                .font(.system(size: n.count > 8 ? 20 : 26, weight: .bold, design: .monospaced))
                                .foregroundStyle(p.softText)
                        } else {
                            Text("Finding them…").font(.system(size: 13, weight: .semibold)).foregroundStyle(p.muted)
                        }
                    }
                    .frame(maxWidth: .infinity, alignment: .leading)
                    .padding(12)
                    .background(p.soft, in: .rect(cornerRadius: min(theme.traits.radius, 12)))
                }
            } else {
                HStack(spacing: 14) {
                    QRImage(text: store.myLink)
                    Small("Someone scans this with their phone camera to send to this Mac.")
                }
                CopyRow(text: store.myLink, shown: Store.shortLink(store.myLink), key: "mylink", message: "Copied this Mac’s link")
                    .onAppear { store.refreshInvite() }
            }
        }
        .laneCard()
    }

    private var visibleLine: LocalizedStringResource {
        switch store.settings.visibility {
        case .everyone: "Visible to everyone nearby. Paired devices can always reach you."
        case .paired: "Visible to paired devices only. They can always reach you."
        case .hidden: "Visible to no one. Paired devices can always reach you."
        }
    }
}

/// A QR code on white, crisp at any size.
struct QRImage: View {
    @Environment(\.theme) private var theme
    var text: String
    var size: CGFloat = 104

    var body: some View {
        Group {
            if let image = Platform.qrCode(text) {
                Image(nsImage: image).interpolation(.none).resizable()
            } else {
                Color.white
            }
        }
        .padding(6)
        .frame(width: size, height: size)
        .background(.white, in: theme.tagShape(6))
        .accessibilityLabel("QR code")
    }
}

// MARK: - Someone far away

struct InviteCard: View {
    @Environment(\.theme) private var theme
    @Environment(Store.self) private var store
    @Environment(\.stageVisible) private var stageVisible

    var body: some View {
        // Only scroll when the window is too short for the card: a scroll
        // view that hugs its content still overflows for a moment while it
        // resizes, and its scroller coming and going shakes the card.
        ViewThatFits(in: .vertical) {
            content
            ScrollView { content }.scrollBounceBehavior(.basedOnSize)
        }
        .laneCard()
        // A new tab swaps the content and resizes the card in one step:
        // a card that grows slowly round content that is already there
        // leaves the content sticking out for a moment.
        .transaction(value: store.invTab) { $0.animation = nil }
        .onAppear {
            if store.demo { store.inviteExpiry = .now.addingTimeInterval(582) } else { store.refreshInvite() }
        }
    }

    private var content: some View {
        @Bindable var store = store
        let p = theme.palette
        return VStack(alignment: .leading, spacing: 11) {
            CardHeader(kicker: "Someone far away") { store.closeLane() }
            CardTitle(text: "Send without a server")
            SegmentedTabs(labels: ["Code", "QR & link", "Manual"], selection: $store.invTab)
            tabContent
            if store.demo && store.samState == .none {
                Button(["Prototype: they entered it", "Prototype: they opened it", "Prototype: they replied"][store.invTab]) {
                    store.prototypeConnected()
                }
                .buttonStyle(.proto)
            }
            if let ask = store.pairAsk {
                VStack(alignment: .leading, spacing: 6) {
                    Text("\(ask.name) is on the line").font(.system(size: 13, weight: .semibold))
                    Small("Check their screen shows the same safety number.")
                    Text(ask.safetyNumber)
                        .font(.system(size: ask.safetyNumber.count > 8 ? 20 : 26, weight: .bold, design: .monospaced))
                        .foregroundStyle(p.softText)
                    HStack(spacing: 8) {
                        Spacer()
                        Button("Not them") { store.denyPairing() }.buttonStyle(.secondary)
                        Button(store.pocket != nil ? "Pair and \(store.verbLower)" : "Pair") { store.approvePairing() }.buttonStyle(.primary)
                    }
                }
                .padding(12)
                .background(p.soft, in: .rect(cornerRadius: min(theme.traits.radius, 12)))
            }
        }
        .foregroundStyle(p.text)
    }

    @ViewBuilder private var tabContent: some View {
        @Bindable var store = store
        switch store.invTab {
        case 0:
            CopyRow(text: store.inviteCode, look: .words, key: "code", message: "Copied “\(store.inviteCode)”")
            if stageVisible {
                TimelineView(.periodic(from: .now, by: 1)) { ctx in
                    inviteExpiryNote(at: ctx.date)
                }
            } else {
                inviteExpiryNote(at: .now)
            }
            Steps(items: [Text("Say it or send it to them."),
                          Text("In Hopdrop they click their own bubble and paste or type it."),
                          Text("You both check the same safety number.")])
            Small("No Hopdrop yet? Send the link instead.")
        case 1:
            HStack(spacing: 14) {
                QRImage(text: store.inviteLink)
                Small("Scan with a phone camera, or send the link below. The QR is this same link.")
            }
            CopyRow(text: store.inviteLink, shown: Store.shortLink(store.inviteLink), key: "link", message: "Copied the invite link")
            Steps(items: [Text("**Phone nearby:** they point the camera at the QR. Hopdrop opens and connects."),
                          Text("**In a chat:** they click the link. Hopdrop opens, or a download page if they don’t have it.")])
            Small("The link page is static. The part after # never leaves their device.")
        default:
            Text("1 · Send them your code").font(.system(size: 13, weight: .semibold))
            CopyRow(text: store.manualCode, key: "manual", message: "Copied your hd1 code")
            VStack(alignment: .leading, spacing: 2) {
                Text("2 · They paste it in Hopdrop").font(.system(size: 13, weight: .semibold))
                Small("Their own bubble → Enter code. It gives them a reply code.")
            }
            Text("3 · Paste their reply").font(.system(size: 13, weight: .semibold))
            HStack(spacing: 6) {
                ThemedField(placeholder: "hd1:…", text: $store.replyInput, mono: true) { store.submitReply() }
                Button("Paste") { store.pasteReply() }.buttonStyle(ThemedButtonStyle(kind: .secondary, height: 30))
            }
            Small("No relay, no DHT. Paste their reply within a minute of getting it.")
        }
    }

    private func inviteExpiryNote(at date: Date) -> some View {
        let left = max(0, Int(store.inviteExpiry.timeIntervalSince(date)))
        return Small(left > 0 ? "On the DHT · expires in \(String(format: "%02d:%02d", left / 60, left % 60)) · works once"
                              : "Expired. Open this card again for a new code.")
    }
}

// MARK: - Incoming

struct IncomingCard: View {
    @Environment(\.theme) private var theme
    @Environment(Store.self) private var store

    var body: some View {
        @Bindable var store = store
        let p = theme.palette
        if let k = store.knock {
            VStack(alignment: .leading, spacing: 11) {
                Kicker(text: "Knock knock", warn: true)
                CardTitle(text: .verbatim(k.deviceName))
                Small("wants to send you \(k.summary)")
                if let n = k.safetyNumber {
                    VStack(alignment: .leading, spacing: 4) {
                        Text("Same number on their screen?").font(.system(size: 12.5)).foregroundStyle(p.softText)
                        Text(n).font(.system(size: 26, weight: .bold, design: .monospaced)).foregroundStyle(p.softText)
                    }
                    .padding(12)
                    .frame(maxWidth: .infinity, alignment: .leading)
                    .background(p.soft, in: .rect(cornerRadius: min(theme.traits.radius, 12)))
                }
                VStack(spacing: 0) {
                    ForEach(Array(k.items.enumerated()), id: \.element.id) { i, item in
                        HStack {
                            Text(item.name).font(.system(size: 13)).foregroundStyle(p.text).lineLimit(1).truncationMode(.middle)
                            Spacer()
                            Text(item.detail).font(.system(size: 11.5)).foregroundStyle(p.muted)
                        }
                        .padding(.horizontal, 10)
                        .padding(.vertical, 8)
                        if i < k.items.count - 1 { Divider().overlay(p.line) }
                    }
                }
                .overlay(RoundedRectangle(cornerRadius: min(theme.traits.radius, 10)).strokeBorder(p.line))
                HStack {
                    Text("Save to").font(.system(size: 13)).foregroundStyle(p.text)
                    Spacer()
                    FolderMenu(current: store.inFolder ?? store.settings.defaultFolder, lastUsed: false) { f in
                        store.inFolder = f
                    } choose: {
                        store.chooseIncomingFolder()
                    }
                }
                if k.owner != nil {
                    ThemedCheckbox(label: "Keep \(k.owner!) as a device", isOn: $store.keepVisitor)
                }
                HStack(spacing: 8) {
                    Spacer()
                    Button("Decline") { store.decline() }.buttonStyle(.secondary)
                    Button("Accept") { store.accept() }.buttonStyle(.primary).keyboardShortcut(.defaultAction)
                }
            }
            .laneCard()
        }
    }
}

/// Picks a folder: the recent ones, or another from an open panel.
struct FolderMenu: View {
    @Environment(\.theme) private var theme
    @Environment(Store.self) private var store
    var current: SavedFolder
    /// Show "Last used" as the first choice (for the setting).
    var lastUsed: Bool
    var label: String?
    var pick: (SavedFolder?) -> Void
    var choose: () -> Void

    var body: some View {
        let p = theme.palette
        let folders = store.settings.folders
        Menu {
            if lastUsed {
                Toggle("Last used (\(folders.first?.label ?? "Downloads"))", isOn: Binding(
                    get: { store.settings.saveTo == nil }, set: { if $0 { pick(nil) } }))
                Divider()
            }
            ForEach(folders) { f in
                Toggle(f.label, isOn: Binding(
                    get: { lastUsed ? store.settings.saveTo == f.path : current.path == f.path },
                    set: { if $0 { pick(f) } }))
            }
            Divider()
            Button("Choose another folder…", action: choose)
            if folders.count > 1 || folders.first?.path != SavedFolder.downloads.path {
                Menu("Remove from recent folders") {
                    ForEach(folders) { f in Button(f.label) { store.forgetFolder(f) } }
                }
            }
        } label: {
            DropdownLabel(text: .verbatim(label ?? current.label), icon: "folder.fill", iconColor: p.c2)
        }
        .menuStyle(.button)
        .buttonStyle(.plain)
        .menuIndicator(.hidden)
        .fixedSize()
        .help(current.url.path(percentEncoded: false))
    }
}

/// The face of a dropdown: an optional icon, the choice, and the chevron
/// pinned to the trailing edge, so dropdowns stacked in a column share
/// their edges whatever their text.
struct DropdownLabel: View {
    @Environment(\.theme) private var theme
    var text: LocalizedStringResource
    var icon: String?
    var iconColor: Color?

    var body: some View {
        let p = theme.palette
        HStack(spacing: 6) {
            if let icon { Image(systemName: icon).foregroundStyle(iconColor ?? p.muted) }
            Text(text).lineLimit(1).truncationMode(.middle)
            Spacer(minLength: 6)
            Image(systemName: "chevron.down").font(.system(size: 9, weight: .bold)).opacity(0.6)
        }
        .font(.system(size: 13, weight: .semibold))
        .foregroundStyle(p.text)
        .padding(.horizontal, 12)
        .frame(height: 30)
        .frame(minWidth: 150, maxWidth: 220)
        .surface(RoundedRectangle(cornerRadius: theme.controlRadius(30), style: .continuous),
                 fill: p.card, border: p.softBtnBorder, shadows: p.btnShadow)
    }
}

// MARK: - Transfer

struct TransferCard: View {
    @Environment(\.theme) private var theme
    @Environment(Store.self) private var store

    var body: some View {
        @Bindable var settings = store.settings
        let p = theme.palette
        if let f = store.detailFlight {
            let pct = Int(f.progress.rounded())
            let name = store.name(of: f.deviceID)
            VStack(alignment: .leading, spacing: 11) {
                CardHeader(kicker: .verbatim(f.failureTitle ?? (f.outgoing ? store.traits.verbing : String(localized: "Receiving"))),
                           warn: f.failure != nil) { store.closeLane() }
                CardTitle(text: .verbatim(f.title))
                Small(f.meta.isEmpty ? (f.outgoing ? "to \(name)" : "from \(name)")
                      : (f.outgoing ? "to \(name) · \(f.meta)" : "from \(name) · \(f.meta)"))
                HStack(alignment: .bottom) {
                    Text(f.asking > 0 ? String(localized: "Asking…")
                         : f.done ? (f.failureTitle ?? String(localized: "Done", comment: "Transfer card: the transfer finished"))
                         : "\(pct)%")
                        .font(theme.display(f.asking > 0 || f.done ? 30 : 44))
                        .foregroundStyle(p.text)
                        .monospacedDigit()
                        .contentTransition(.numericText())
                    Spacer()
                    VStack(alignment: .trailing, spacing: 1) {
                        Text(speed(f)).font(.system(size: 17, weight: .bold)).foregroundStyle(p.text)
                        Text(rtt(f)).font(.system(size: 11.5)).foregroundStyle(p.muted)
                    }
                }
                GeometryReader { g in
                    ZStack(alignment: .leading) {
                        theme.controlShape.fill(p.track)
                        theme.controlShape.fill(f.done && f.failure == nil ? p.okFg : p.arc)
                            .frame(width: g.size.width * (f.asking > 0 ? 0 : f.progress / 100))
                    }
                }
                .frame(height: 8)
                .animation(.linear(duration: 0.4), value: f.progress)
                .accessibilityElement()
                .accessibilityLabel("Transfer progress")
                .accessibilityValue("\(pct) percent")
                if f.outgoing, f.asking > 0, !(store.devices[f.deviceID]?.paired ?? false),
                   let n = store.safetyNumber(for: f.deviceID) {
                    VStack(alignment: .leading, spacing: 4) {
                        Text("They should see this number").font(.system(size: 12.5)).foregroundStyle(p.softText)
                        Text(n).font(.system(size: 26, weight: .bold, design: .monospaced)).foregroundStyle(p.softText)
                    }
                    .padding(12)
                    .frame(maxWidth: .infinity, alignment: .leading)
                    .background(p.soft, in: .rect(cornerRadius: min(theme.traits.radius, 12)))
                }
                if let why = f.failureDetail {
                    Text(why)
                        .font(.system(size: 12))
                        .foregroundStyle(p.warnFg)
                        .fixedSize(horizontal: false, vertical: true)
                        .textSelection(.enabled)
                } else {
                    Text(path(f, name))
                        .font(.system(size: 11.5, design: .monospaced))
                        .foregroundStyle(p.muted)
                }
                if !f.done {
                    HStack(spacing: 8) {
                        // Nothing to hold yet while they haven't said yes.
                        if f.asking == 0 {
                            Button(f.paused ? "Resume" : "Pause") { store.togglePause() }.buttonStyle(.secondary)
                        }
                        Button("Cancel") { store.cancelShown() }.buttonStyle(.danger)
                        if f.outgoing && f.batch != nil {
                            Button("Send to others") { store.sendToOthers() }.buttonStyle(.secondary)
                        }
                    }
                    Divider().overlay(p.line)
                    Text("Congestion control").font(.system(size: 13, weight: .semibold)).foregroundStyle(p.text)
                    SegmentedTabs(labels: CongestionControl.allCases.map { .verbatim($0.label) }, selection: Binding(
                        get: { CongestionControl.allCases.firstIndex(of: settings.congestion) ?? 0 },
                        set: { settings.congestion = CongestionControl.allCases[$0] }))
                    Small(.verbatim(settings.congestion.summary))
                    HStack {
                        Text("Upload limit").font(.system(size: 13, weight: .semibold)).foregroundStyle(p.text)
                        Spacer()
                        Text(settings.uploadText).font(.system(size: 11.5)).foregroundStyle(p.muted)
                    }
                    ThemedSlider(value: $settings.uploadLimit, range: 10...100)
                } else {
                    HStack(spacing: 8) {
                        if f.outgoing && f.batch != nil {
                            Button("Send to others") { store.sendToOthers() }.buttonStyle(.secondary)
                        } else if !f.outgoing, let urls = f.batch?.urls, !urls.isEmpty {
                            Button("Show in Finder") { Platform.reveal(urls) }.buttonStyle(.secondary)
                        }
                        Button("Done") { store.closeLane() }.buttonStyle(.primary)
                    }
                }
            }
            .laneCard()
        }
    }

    private func speed(_ f: Flight) -> String {
        if f.done || f.asking > 0 || f.paused { return "—" }
        if let r = f.rate, !store.demo { return r > 0 ? Format.rate(r) : "—" }
        return ["lan": "112 MB/s", "direct": "38 MB/s", "relay": "3.1 MB/s"][f.reach.rawValue] ?? "—"
    }

    private func rtt(_ f: Flight) -> String {
        guard store.demo else { return f.reach.route }
        return ["lan": "RTT 2 ms", "direct": "RTT 31 ms", "relay": "RTT 182 ms"][f.reach.rawValue] ?? ""
    }

    private func path(_ f: Flight, _ name: String) -> String {
        if f.asking > 0 { return String(localized: "Waiting for \(name) to accept on their screen") }
        guard store.demo else {
            if store.devices[f.deviceID]?.localSend ?? false { return "LAN · LocalSend · HTTPS" }
            switch f.reach {
            case .relay: return store.relayLabel
            case .direct: return "Direct · hole punched · QUIC"
            case .lan, .offline: return "LAN · QUIC"
            }
        }
        switch f.reach {
        case .lan: return "LAN · 192.168.1.23 · QUIC"
        case .direct: return "Direct · IPv6 240e:3a1::9c · hole punched"
        case .relay: return "Relay n0 (ap-southeast) · punching a hole…"
        case .offline: return "Offline"
        }
    }
}
