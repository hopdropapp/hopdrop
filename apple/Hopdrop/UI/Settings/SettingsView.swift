import SwiftUI

/// The back of the window: settings in six tabs. Transfers keep going in
/// the dock below.
struct SettingsView: View {
    @Environment(\.theme) private var theme
    @Environment(Store.self) private var store

    private let tabs: [(String, String)] = [
        (String(localized: "General", comment: "Settings tab"), "slider.horizontal.3"),
        (String(localized: "Appearance", comment: "Settings tab"), "circle.lefthalf.filled"),
        (String(localized: "Devices", comment: "Settings tab: paired devices"), "laptopcomputer.and.iphone"),
        (String(localized: "Network", comment: "Settings tab"), "globe"),
        (String(localized: "Transfer", comment: "Settings tab"), "arrow.up.arrow.down"),
        (String(localized: "About", comment: "Settings tab"), "info.circle"),
    ]

    var body: some View {
        @Bindable var store = store
        let p = theme.palette
        VStack(spacing: 0) {
            HStack(spacing: 6) {
                ForEach(Array(tabs.enumerated()), id: \.offset) { i, tab in
                    let on = store.settingsTab == i
                    Button { store.settingsTab = i } label: {
                        VStack(spacing: 3) {
                            Image(systemName: tab.1).font(.system(size: 16, weight: .regular)).frame(height: 20)
                            Text(tab.0).font(.system(size: 11.5, weight: on ? .semibold : .regular))
                        }
                        .foregroundStyle(on ? p.softText : p.text)
                        .frame(width: 76, height: 50)
                        .background(on ? p.soft : .clear, in: .rect(cornerRadius: min(theme.traits.controlRadius, 10)))
                        .contentShape(Rectangle())
                    }
                    .buttonStyle(.plain)
                    .accessibilityAddTraits(on ? .isSelected : [])
                }
            }
            .padding(.vertical, 8)
            .frame(maxWidth: .infinity)
            .background(theme.isGlass ? AnyShapeStyle(.clear) : AnyShapeStyle(p.card))
            .overlay(alignment: .bottom) { Rectangle().fill(p.line).frame(height: 1) }

            ScrollView {
                VStack(alignment: .leading, spacing: 10) {
                    switch store.settingsTab {
                    case 0: GeneralSettings()
                    case 1: AppearanceSettings()
                    case 2: DeviceSettings()
                    case 3: NetworkSettings()
                    case 4: TransferSettings()
                    default: AboutSettings()
                    }
                }
                .frame(width: 640)
                .padding(.vertical, 18)
                .frame(maxWidth: .infinity)
            }
        }
        .foregroundStyle(p.text)
    }
}

// MARK: - Building blocks

/// A rounded group of rows.
struct SettingsGroup<Content: View>: View {
    @Environment(\.theme) private var theme
    @ViewBuilder var content: Content

    var body: some View {
        let p = theme.palette
        VStack(spacing: 0) {
            Group(subviews: content) { rows in
                ForEach(Array(rows.enumerated()), id: \.offset) { i, row in
                    if i > 0 { Rectangle().fill(p.line).frame(height: 1) }
                    row
                }
            }
        }
        .surface(RoundedRectangle(cornerRadius: min(theme.traits.radius, 14), style: .continuous),
                 fill: p.card, border: p.softCardBorder, shadows: [])
    }
}

/// Label and description on the left, a control on the right.
struct SettingsRow<Control: View>: View {
    @Environment(\.theme) private var theme
    var label: LocalizedStringResource
    var detail: LocalizedStringResource?
    var dimmed = false
    @ViewBuilder var control: Control

    var body: some View {
        HStack(spacing: 10) {
            VStack(alignment: .leading, spacing: 2) {
                Text(label).font(.system(size: 13)).foregroundStyle(theme.palette.text)
                if let detail { Text(detail).font(.system(size: 11.5)).foregroundStyle(theme.palette.muted) }
            }
            .lineLimit(1)
            Spacer(minLength: 10)
            control
        }
        .padding(.horizontal, 12)
        .padding(.vertical, 8)
        .frame(minHeight: 52)
        .opacity(dimmed ? 0.45 : 1)
    }
}

struct SettingsHeading: View {
    @Environment(\.theme) private var theme
    var text: LocalizedStringResource

    var body: some View {
        Text(theme.title(String(localized: text)))
            .font(theme.display(theme.traits.uppercase ? 13 : 16))
            .lineLimit(1)
            // A fixed height, so switching styles doesn't move what's below.
            .frame(height: 20, alignment: .bottomLeading)
            .padding(.horizontal, 2)
            .padding(.top, 12)
    }
}

// MARK: - General

private struct GeneralSettings: View {
    @Environment(\.theme) private var theme
    @Environment(Store.self) private var store
    @State private var shareMenuOn = false

    private var saveDetail: LocalizedStringResource {
        if store.settings.saveTo == nil { return "Starts where you saved last time" }
        return "Always starts here"
    }

    var body: some View {
        @Bindable var s = store.settings
        let p = theme.palette
        SettingsGroup {
            SettingsRow(label: "Language", detail: s.language == nil ? "Uses the macOS language, or English if it isn’t listed" : "Ignores the macOS setting") {
                Menu {
                    Toggle("Follow System", isOn: Binding(get: { s.language == nil }, set: { if $0 { pickLanguage(nil) } }))
                    Divider()
                    ForEach(supportedLanguages, id: \.code) { lang in
                        Toggle(lang.name, isOn: Binding(get: { s.language == lang.code }, set: { if $0 { pickLanguage(lang.code) } }))
                    }
                } label: {
                    DropdownLabel(text: .verbatim(s.languageName))
                }
                .menuStyle(.button)
                .buttonStyle(.plain)
                .menuIndicator(.hidden)
                .fixedSize()
            }
            SettingsRow(label: "Save received to", detail: saveDetail) {
                FolderMenu(current: s.defaultFolder, lastUsed: true, label: s.saveTo == nil ? String(localized: "Last used") : nil) { f in
                    s.saveTo = f?.path
                } choose: {
                    store.chooseDefaultFolder()
                }
            }
        }
        SettingsHeading(text: "On this Mac")
        SettingsGroup {
            SettingsRow(label: "Show in menu bar", detail: "Click to open, right-click for more") {
                ThemedSwitch(label: "Show in menu bar", isOn: $s.showInMenuBar)
            }
            SettingsRow(label: "Open at login", detail: "Ready to receive after you sign in") {
                ThemedSwitch(label: "Open at login", isOn: $s.openAtLogin)
            }
            // Only System Settings can switch it on or off, so this shows where it is and goes there.
            SettingsRow(label: "Hopdrop in the Share menu",
                        detail: shareMenuOn ? "On: send from Finder and other apps" : "Off: switch it on in System Settings") {
                Button("Open Settings…") { ShareMenu.openSettings() }.buttonStyle(.small())
            }
            .onAppear { shareMenuOn = ShareMenu.isOn }
            .onReceive(NotificationCenter.default.publisher(for: NSApplication.didBecomeActiveNotification)) { _ in
                shareMenuOn = ShareMenu.isOn
            }
        }
    }

    private func pickLanguage(_ code: String?) {
        guard code != store.settings.language else { return }
        store.settings.language = code
        // The bundle picks its language once, at launch.
        store.confirm = .relaunch(language: store.settings.languageName)
    }
}

// MARK: - Appearance

private struct AppearanceSettings: View {
    @Environment(\.theme) private var theme
    @Environment(Store.self) private var store
    @Environment(\.accessibilityReduceTransparency) private var reduceTransparency
    @Environment(\.colorScheme) private var colorScheme

    // Whole if/else returns: the catalog only picks up the first literal of a
    // ternary passed as a LocalizedStringResource.
    private var appearanceDetail: LocalizedStringResource {
        if store.look.appearance != .auto { return "Ignores the macOS setting" }
        if colorScheme == .dark { return "Follows macOS (now dark)" }
        return "Follows macOS (now light)"
    }

    private var materialDetail: LocalizedStringResource {
        if reduceTransparency { return "Solid while Reduce transparency is on" }
        if store.look.material == .glass { return "See-through, in every style" }
        return "Opaque surfaces"
    }

    var body: some View {
        @Bindable var look = store.look
        @Bindable var s = store.settings
        let glassOff = look.material != .glass || reduceTransparency
        SettingsGroup {
            SettingsRow(label: "Appearance",
                        detail: appearanceDetail) {
                SegmentedTabs(labels: AppearanceChoice.allCases.map { LocalizedStringResource.verbatim($0.label) }, selection: Binding(
                    get: { AppearanceChoice.allCases.firstIndex(of: look.appearance) ?? 0 },
                    set: { look.appearance = AppearanceChoice.allCases[$0] }))
                .frame(width: 246)
            }
            SettingsRow(label: "Material",
                        detail: materialDetail) {
                SegmentedTabs(labels: SurfaceMaterial.allCases.map { LocalizedStringResource.verbatim($0.label) }, selection: Binding(
                    get: { reduceTransparency ? 0 : (look.material == .glass ? 1 : 0) },
                    set: { look.material = SurfaceMaterial.allCases[$0] }), disabled: reduceTransparency)
                .frame(width: 246)
            }
            SettingsRow(label: "Transparency", detail: "How much shows through", dimmed: glassOff) {
                ValueSlider(value: $s.glassTransparency, range: 0...100, text: "\(Int(s.glassTransparency))%", disabled: glassOff)
            }
            SettingsRow(label: "Blur", detail: "How soft the background gets", dimmed: glassOff) {
                ValueSlider(value: $s.glassBlur, range: 0...40, text: "\(Int(s.glassBlur)) px", disabled: glassOff)
            }
        }
        SettingsHeading(text: "Style")
        LazyVGrid(columns: Array(repeating: GridItem(.flexible(), spacing: 10, alignment: .top), count: 3), spacing: 10) {
            ForEach(ThemeStyle.allCases) { style in
                StyleCard(style: style, selected: look.style == style) { look.style = style }
            }
        }
        Small("Every style has a light and a dark version. A style changes shapes, type, the stage and what your files ride on, not only colors.")
            .padding(.top, 4)
    }
}

/// A preview of one style: its stage, two bubbles and a packet on an arc.
private struct StyleCard: View {
    @Environment(\.theme) private var current
    var style: ThemeStyle
    var selected: Bool
    var pick: () -> Void

    var body: some View {
        let t = Theme(style: style, dark: current.dark, material: .solid)
        let p = t.palette
        Button(action: pick) {
            VStack(alignment: .leading, spacing: 3) {
                ZStack(alignment: .topLeading) {
                    StageBackground().environment(\.theme, t)
                    Canvas { ctx, size in
                        var arc = Path()
                        arc.move(to: CGPoint(x: 24, y: 34))
                        arc.addQuadCurve(to: CGPoint(x: 96, y: 22), control: CGPoint(x: 60, y: -2))
                        ctx.stroke(arc, with: .color(p.arc),
                                   style: StrokeStyle(lineWidth: max(1, t.traits.arcWidth * 0.7), lineCap: .round, dash: t.traits.arcDash.map { $0 * 0.7 }))
                    }
                    bubble(t).offset(x: 12, y: 20)
                    bubble(t, far: true).frame(maxWidth: .infinity, alignment: .trailing).padding(.trailing, 12).offset(y: 10)
                    PacketGlyph(glyph: t.traits.glyph, size: 14).environment(\.theme, t).offset(x: 53, y: 4)
                }
                .frame(height: 50)
                .clipShape(.rect(cornerRadius: min(t.traits.radius, 8)))
                // Each style's own type has its own line height: give the
                // name a fixed box so every card is the same size.
                Text(t.title(t.traits.name)).font(t.display(15)).foregroundStyle(p.text)
                    .lineLimit(1)
                    .frame(height: 20, alignment: .leading)
                    .padding(.top, 4)
                Text(t.traits.tagline).font(.system(size: 11)).foregroundStyle(p.muted)
                    .lineLimit(2)
                    .multilineTextAlignment(.leading)
                    .frame(height: 28, alignment: .topLeading)
            }
            .frame(maxWidth: .infinity, alignment: .leading)
            .padding(6)
            .padding(.bottom, 2)
            .background(p.card, in: .rect(cornerRadius: min(t.traits.radius, 12)))
            .overlay(RoundedRectangle(cornerRadius: min(t.traits.radius, 12)).strokeBorder(selected ? current.palette.accent : p.line, lineWidth: 2))
            .contentShape(Rectangle())
        }
        .buttonStyle(.plain)
        .accessibilityLabel("\(t.traits.name) style")
        .accessibilityAddTraits(selected ? .isSelected : [])
    }

    private func bubble(_ t: Theme, far: Bool = false) -> some View {
        let p = t.palette
        let shape = t.traits.bubbleShape.shape
        let border = far ? (p.bubFarBorder ?? p.bubBorder) : p.bubBorder
        return shape.fill(p.bub)
            .overlay(shape.strokeBorder(border.color, lineWidth: max(1, border.width * 0.6)))
            .frame(width: 24, height: 24)
    }
}

// MARK: - Network

private struct NetworkSettings: View {
    @Environment(\.theme) private var theme
    @Environment(Store.self) private var store

    var body: some View {
        @Bindable var s = store.settings
        let p = theme.palette
        SettingsGroup {
            VStack(alignment: .leading, spacing: 10) {
                Text("Reach").font(.system(size: 13, weight: .semibold))
                ForEach([(ReachMode.everywhere, String(localized: "Everywhere", comment: "Reach setting"),
                          String(localized: "Nearby and over the internet")),
                         (ReachMode.localOnly, String(localized: "This network only"),
                          String(localized: "Same local network, nothing over the internet"))], id: \.0) { mode, label, desc in
                    Button { s.reach = mode } label: {
                        HStack(alignment: .firstTextBaseline, spacing: 8) {
                            theme.controlShape
                                .strokeBorder(s.reach == mode ? p.accent : p.muted, lineWidth: s.reach == mode ? 4.5 : 1.2)
                                .frame(width: 14, height: 14)
                                .alignmentGuide(.firstTextBaseline) { $0[.bottom] - 2 }
                            VStack(alignment: .leading, spacing: 2) {
                                Text(label).font(.system(size: 13))
                                Text(desc).font(.system(size: 11.5)).foregroundStyle(p.muted)
                            }
                        }
                        .contentShape(Rectangle())
                    }
                    .buttonStyle(.plain)
                    .accessibilityAddTraits(s.reach == mode ? .isSelected : [])
                }
            }
            .padding(12)
            .frame(maxWidth: .infinity, alignment: .leading)
            SettingsRow(label: "Relay servers",
                        detail: s.relayURLs.isEmpty ? "n0’s free public relays" : "Yours. Each device uses the closest one.",
                        dimmed: s.reach == .localOnly) {
                RelayField()
                    .frame(width: 246)
                    .disabled(s.reach == .localOnly)
            }
            SettingsRow(label: "Relay fallback", detail: "Send data through the relay when there’s no direct path", dimmed: s.reach == .localOnly) {
                ThemedSwitch(label: "Relay fallback", isOn: $s.relayFallback, disabled: s.reach == .localOnly)
            }
            SettingsRow(label: "Bypass VPN / TUN", detail: "Use the physical network") {
                ThemedSwitch(label: "Bypass VPN / TUN", isOn: $s.bypassVPN)
            }
            SettingsRow(label: "UPnP / NAT-PMP", detail: "Open a port on your router") {
                ThemedSwitch(label: "UPnP / NAT-PMP", isOn: $s.portMapping)
            }
            SettingsRow(label: "LocalSend compatibility", detail: "See LocalSend apps nearby") {
                ThemedSwitch(label: "LocalSend compatibility", isOn: $s.localSend)
            }
        }
        Small("No servers to run, ours or yours. Devices find each other with mDNS and the public Mainline DHT. The relay tells each device its public address and helps punch through NATs; with Relay fallback off, it never carries your files.")
            .padding(.horizontal, 2)
            .padding(.top, 4)
    }
}

/// Relay addresses of your own, separated by commas or spaces; empty for
/// n0's. Taken on Return. With several, each device homes on the closest.
private struct RelayField: View {
    @Environment(Store.self) private var store
    @State private var draft = ""

    var body: some View {
        ThemedField(placeholder: "n0 public relays", text: $draft, mono: true) { commit() }
            .onAppear { draft = store.settings.relayURLs.joined(separator: ", ") }
    }

    private func commit() {
        let s = store.settings
        var urls: [String] = []
        for part in draft.split(whereSeparator: { $0 == "," || $0 == ";" || $0.isWhitespace }) where !urls.contains(String(part)) {
            urls.append(String(part))
        }
        guard urls != s.relayURLs else { return }
        if urls.isEmpty {
            s.relayURLs = []
            return store.say("Back to n0’s public relays")
        }
        let isRelay = { (u: String) -> Bool in
            guard let url = URL(string: u), let scheme = url.scheme, ["https", "http"].contains(scheme) else { return false }
            return url.host() != nil
        }
        if let bad = urls.first(where: { !isRelay($0) }) {
            return store.say("\(bad) isn’t a relay address. It starts with https://")
        }
        s.relayURLs = urls
        store.say("Using \(urls.count) relays of your own")
    }
}

// MARK: - Devices

/// Everything this Mac is paired with: how much they're trusted, a way to
/// forget each one, and a way to pair another.
private struct DeviceSettings: View {
    @Environment(\.theme) private var theme
    @Environment(Store.self) private var store

    var body: some View {
        @Bindable var s = store.settings
        let paired = store.pairedList
        SettingsGroup {
            SettingsRow(label: "Auto-accept paired devices", detail: "Others always ask first") {
                ThemedSwitch(label: "Auto-accept paired devices", isOn: $s.autoAcceptPaired)
            }
        }
        HStack(alignment: .lastTextBaseline) {
            SettingsHeading(text: "Paired devices")
            Spacer()
            Button("Pair a device…") {
                withAnimation { store.flipped = false }
                store.open(.invite)
            }
            .buttonStyle(.small())
        }
        if paired.isEmpty {
            Small("None yet. Pair with a code from Someone far away, or by accepting a device nearby.")
                .padding(.horizontal, 2)
        } else {
            SettingsGroup {
                ForEach(paired) { d in
                    SettingsRow(label: .verbatim(d.name), detail: .verbatim(d.kind)) {
                        Button("Forget") { store.confirm = .forgetDevice(id: d.id, name: d.name) }
                            .buttonStyle(.small())
                    }
                }
            }
        }
        Small("Paired devices can always send to you, even while you’re hidden.")
            .padding(.horizontal, 2)
            .padding(.top, 4)
    }
}

// MARK: - Transfer

private struct TransferSettings: View {
    @Environment(\.theme) private var theme
    @Environment(Store.self) private var store

    var body: some View {
        @Bindable var s = store.settings
        let p = theme.palette
        let brutal = s.congestion == .brutal
        SettingsGroup {
            SettingsRow(label: "Congestion control", detail: .verbatim(s.congestion.summary)) {
                SegmentedTabs(labels: CongestionControl.allCases.map { LocalizedStringResource.verbatim($0.label) }, selection: Binding(
                    get: { CongestionControl.allCases.firstIndex(of: s.congestion) ?? 0 },
                    set: { s.congestion = CongestionControl.allCases[$0] }))
                .frame(width: 246)
            }
            VStack(spacing: 6) {
                HStack {
                    HStack(alignment: .firstTextBaseline, spacing: 8) {
                        Text(verbatim: "BRUTAL").font(.system(size: 10.5, weight: .bold)).foregroundStyle(p.muted)
                        Text("Target \(Text("86 Mbps").bold())").font(.system(size: 13))
                        Text("measured 108 × 0.8").font(.system(size: 11.5)).foregroundStyle(p.muted)
                    }
                    Spacer()
                    Button("Re-test") { store.say("Measured 108 Mbps up. Target stays at 86 Mbps.") }
                        .buttonStyle(.small())
                }
                HStack {
                    HStack(alignment: .firstTextBaseline, spacing: 8) {
                        Text("Circuit breaker").font(.system(size: 13))
                        Text("Back to BBR above 20% loss").font(.system(size: 11.5)).foregroundStyle(p.muted)
                    }
                    Spacer()
                    ThemedSwitch(label: "Circuit breaker", isOn: $s.circuitBreaker, disabled: !brutal)
                }
            }
            .padding(.horizontal, 24)
            .padding(.vertical, 10)
            .background(p.field.opacity(0.5))
            .disabled(!brutal)
            .opacity(brutal ? 1 : 0.45)
            .accessibilityLabel("Brutal settings")
            SettingsRow(label: "Upload limit", detail: "Leave room for everything else") {
                ValueSlider(value: $s.uploadLimit, range: 10...100, text: .verbatim(s.uploadText))
            }
        }
    }
}

// MARK: - About

private struct AboutSettings: View {
    @Environment(\.theme) private var theme
    @Environment(Store.self) private var store

    private var updates: Updates { store.updates }

    /// What the row says: the action when idle, where an update stands otherwise.
    private var headline: LocalizedStringResource {
        let next = updates.newVersion ?? ""
        switch updates.state {
        case .idle: return updates.note.map { .verbatim($0) } ?? "Check for updates"
        case .checking: return "Checking for updates…"
        case .available: return "Hopdrop \(next) is available"
        case .downloading: return "Downloading Hopdrop \(next) · \(Int(updates.progress * 100))%"
        case .ready: return "Hopdrop \(next) is ready to install"
        case .installing: return "Installing Hopdrop \(next)…"
        }
    }

    @ViewBuilder private var updateControls: some View {
        HStack(spacing: 6) {
            if (updates.state == .available || updates.state == .ready), updates.releasePage != nil {
                Button("What’s New") { updates.showReleasePage() }.buttonStyle(.small())
            }
            switch updates.state {
            case .idle, .checking:
                Button("Check Now") { updates.check() }
                    .buttonStyle(.small())
                    .disabled(updates.state == .checking)
            case .available, .downloading:
                Button("Update") { updates.install() }
                    .buttonStyle(.small(.primary))
                    .disabled(updates.state == .downloading)
            case .ready, .installing:
                Button("Restart to Update") { updates.install() }
                    .buttonStyle(.small(.primary))
                    .disabled(updates.state == .installing)
            }
        }
    }

    var body: some View {
        let version = Bundle.main.object(forInfoDictionaryKey: "CFBundleShortVersionString") as? String ?? "0.1.0"
        VStack(spacing: 6) {
            LogoTile(size: 72)
            Text(theme.title("Hopdrop")).font(theme.display(22)).padding(.top, 4)
            Small("Version \(version) · macOS 26 or later")
        }
        .frame(maxWidth: .infinity)
        .padding(.top, 8)
        .padding(.bottom, 14)
        SettingsGroup {
            SettingsRow(label: headline) { updateControls }
            SettingsRow(label: "Check for updates automatically", detail: "Downloads in the background and installs when you quit",
                        dimmed: !updates.enabled) {
                ThemedSwitch(label: "Check for updates automatically", isOn: Bindable(updates).automatic)
                    .disabled(!updates.enabled)
            }
        }
        SettingsGroup {
            SettingsRow(label: "Website", detail: .verbatim("hopdropapp.github.io")) {
                Button("Open") { Platform.browse("https://hopdropapp.github.io") }.buttonStyle(.small())
            }
            SettingsRow(label: "Source code", detail: .verbatim("github.com/hopdropapp/hopdrop")) {
                Button("Open") { Platform.browse("https://github.com/hopdropapp/hopdrop") }.buttonStyle(.small())
            }
            SettingsRow(label: "License", detail: "MIT or Apache-2.0, at your option") { EmptyView() }
            SettingsRow(label: "Support development", detail: "Sponsor on GitHub") {
                Button("Sponsor") { Platform.browse("https://github.com/sponsors/0xnoahzhu") }.buttonStyle(.small())
            }
        }
    }
}
