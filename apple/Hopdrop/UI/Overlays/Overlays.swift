import SwiftUI

/// What rides the arcs: a ball, an envelope, a paper plane… by style.
struct PacketGlyph: View {
    @Environment(\.theme) private var theme
    var glyph: Glyph
    var size: CGFloat = 20
    var fill: Color?

    var body: some View {
        let p = theme.palette
        let (solid, outline) = glyph.symbols
        ZStack {
            Image(systemName: solid).foregroundStyle(fill ?? p.pkt)
            Image(systemName: outline).foregroundStyle(p.pktStroke)
        }
        .font(.system(size: size * 0.8, weight: .semibold))
        .frame(width: size, height: size)
        .shadow(color: .black.opacity(0.25), radius: 1, y: 2)
        .accessibilityHidden(true)
    }
}

extension Glyph {
    var symbols: (String, String) {
        switch self {
        case .ball: ("circle.fill", "circle")
        case .envelope: ("envelope.fill", "envelope")
        case .orb: ("circle.circle.fill", "circle.circle")
        case .plane: ("paperplane.fill", "paperplane")
        case .mark: ("plus.diamond.fill", "plus.diamond")
        case .heart: ("heart.fill", "heart")
        }
    }
}

// MARK: - ⌘K

/// Suggestions under the search field.
struct CommandList: View {
    @Environment(\.theme) private var theme
    @Environment(Store.self) private var store

    var body: some View {
        let p = theme.palette
        let results = store.commandResults
        VStack(spacing: 2) {
            ForEach(results) { r in
                let on = r.id == min(store.cmdIndex, results.count - 1)
                Button { store.runCommand(at: r.id) } label: {
                    HStack(spacing: 10) {
                        Circle()
                            .fill(r.kind == .send ? p.c1 : r.kind == .code ? p.c2 : p.muted)
                            .frame(width: 10, height: 10)
                        VStack(alignment: .leading, spacing: 1) {
                            Text(r.label).font(.system(size: 13, weight: .semibold)).foregroundStyle(p.text)
                            Text(r.detail).font(.system(size: 11)).foregroundStyle(p.muted)
                        }
                        .lineLimit(1)
                        Spacer(minLength: 8)
                        Text(r.kind.label)
                            .font(.system(size: 9.5, weight: .heavy))
                            .tracking(0.8)
                            .foregroundStyle(p.muted)
                            .padding(.horizontal, 6)
                            .padding(.vertical, 2)
                            .background(p.track, in: theme.tagShape(4))
                    }
                    .padding(.horizontal, 10)
                    .padding(.vertical, 7)
                    // A wash of the accent rather than `soft`: that is a dark,
                    // muddy tint in dark styles and another hue than the accent in
                    // some light ones, so the row looked sunk instead of lit.
                    .background(on ? p.accent.opacity(theme.dark ? 0.24 : 0.14) : .clear,
                                in: .rect(cornerRadius: min(theme.traits.controlRadius, 10)))
                    .contentShape(Rectangle())
                }
                .buttonStyle(.plain)
                .onHover { if $0 { store.cmdIndex = r.id } }
            }
            if results.isEmpty {
                Small("No matches. Try a device name, a code, or “settings”.").padding(10)
            }
        }
        .padding(6)
        .frame(width: 440)
        .popoverSurface()
        .onGeometryChange(for: CGRect.self) { $0.frame(in: .global) } action: { store.cmdListFrame = $0 }
        .transition(.scale(scale: 0.96, anchor: .top).combined(with: .opacity))
    }
}

// MARK: - Visibility

/// Who can see this Mac, as three pills under the button, shaped like it.
struct VisibilityPills: View {
    @Environment(\.theme) private var theme
    @Environment(Store.self) private var store
    @Environment(\.accessibilityReduceMotion) private var reduceMotion
    var isOpen: Bool

    var body: some View {
        let p = theme.palette
        let all = Visibility.allCases
        // Always laid out: the pills drop out of the button one after another
        // and fold back up the other way round.
        VStack(alignment: .leading, spacing: 8) {
            ForEach(Array(all.enumerated()), id: \.element) { rank, v in
                let on = store.settings.visibility == v
                Button {
                    store.settings.visibility = v
                    store.visOpen = false
                } label: {
                    HStack(spacing: 8) {
                        Circle().fill(v == .hidden ? p.muted : v == .paired ? p.c2 : p.okFg).frame(width: 8, height: 8)
                        Text(v.label).font(.system(size: 13, weight: .semibold))
                        Image(systemName: "checkmark").font(.system(size: 11, weight: .bold)).opacity(on ? 1 : 0)
                    }
                    .foregroundStyle(on ? p.onAccent : p.text)
                    .padding(.horizontal, 14)
                    .frame(height: 34)
                    .surface(RoundedRectangle(cornerRadius: min(theme.traits.controlRadius, 17), style: .continuous),
                             fill: on ? p.accent : p.card, border: p.softBtnBorder, shadows: p.btnShadow)
                    .compositingGroup()
                    .shadow(color: .black.opacity(0.18), radius: 10, y: 6)
                }
                .buttonStyle(.plain)
                .help(v.summary)
                .accessibilityAddTraits(on ? .isSelected : [])
                .modifier(DropOut(isOut: isOpen, rank: rank, count: all.count, step: 42, reduceMotion: reduceMotion))
            }
        }
        .allowsHitTesting(isOpen)
        .accessibilityHidden(!isOpen)
    }
}

/// A pill `rank` places below the button springs down out of it after the
/// nearer ones and folds back after the farther ones. Its leading edge never
/// moves, so the column stays lined up with the button. Reduce Motion: they
/// only fade, still in turn.
private struct DropOut: ViewModifier {
    let isOut: Bool
    let rank: Int
    let count: Int
    /// One pill plus the spacing.
    let step: CGFloat
    let reduceMotion: Bool

    func body(content: Content) -> some View {
        let tucked = reduceMotion ? 0 : -0.6 * step * CGFloat(rank + 1)
        let animation: Animation = isOut
            ? (reduceMotion ? Animation.easeInOut(duration: 0.2) : .spring(duration: 0.38, bounce: 0.3)).delay(Double(rank) * 0.05)
            : .easeIn(duration: 0.14).delay(Double(count - 1 - rank) * 0.03)
        content
            .scaleEffect(isOut || reduceMotion ? 1 : 0.5, anchor: .topLeading)
            .offset(y: isOut ? 0 : tucked)
            .opacity(isOut ? 1 : 0)
            .animation(animation, value: isOut)
    }
}

// MARK: - Toast

struct ToastView: View {
    @Environment(\.theme) private var theme
    var text: String

    var body: some View {
        Text(text)
            .font(.system(size: 13, weight: .semibold))
            .foregroundStyle(theme.palette.win)
            .padding(.horizontal, 16)
            .padding(.vertical, 8)
            .background(theme.palette.text, in: .rect(cornerRadius: min(theme.traits.controlRadius, 18)))
            .compositingGroup()
            .shadow(color: .black.opacity(0.2), radius: 12, y: 10)
            .transition(.move(edge: .top).combined(with: .opacity))
            .accessibilityAddTraits(.updatesFrequently)
    }
}

// MARK: - Confirm

struct ConfirmDialog: View {
    @Environment(\.theme) private var theme
    @Environment(Store.self) private var store
    var confirmation: Confirmation

    var body: some View {
        let p = theme.palette
        ZStack {
            Color.black.opacity(0.28)
                .onTapGesture { store.confirm = nil }
            VStack(spacing: 8) {
                Image(systemName: confirmation.symbol)
                    .font(.system(size: 19, weight: .semibold))
                    .foregroundStyle(confirmation.destructive ? p.warnFg : p.softText)
                    .frame(width: 44, height: 44)
                    .background(confirmation.destructive ? p.warnBg : p.soft, in: theme.traits.bubbleShape.shape)
                Text(theme.title(confirmation.title))
                    .font(theme.display(theme.traits.uppercase ? 14 : 16))
                    .multilineTextAlignment(.center)
                Text(confirmation.body)
                    .font(.system(size: 12.5))
                    .foregroundStyle(p.muted)
                    .multilineTextAlignment(.center)
                    .fixedSize(horizontal: false, vertical: true)
                    .padding(.bottom, 6)
                HStack(spacing: 8) {
                    Button { store.confirm = nil } label: {
                        Text("Cancel").font(.system(size: 13, weight: .semibold)).frame(maxWidth: .infinity, minHeight: 32)
                            .foregroundStyle(p.text)
                            .background(p.field, in: .rect(cornerRadius: theme.smallRadius))
                            .overlay(RoundedRectangle(cornerRadius: theme.smallRadius).strokeBorder(p.line))
                    }
                    .buttonStyle(.plain)
                    .keyboardShortcut(.cancelAction)
                    Button { store.confirmed() } label: {
                        Text(confirmation.action).font(.system(size: 13, weight: .bold)).frame(maxWidth: .infinity, minHeight: 32)
                            .foregroundStyle(confirmation.destructive ? .white : p.onAccent)
                            .background(confirmation.destructive ? Color(hex: 0xD93A2B) : p.accent,
                                        in: .rect(cornerRadius: theme.smallRadius))
                    }
                    .buttonStyle(.plain)
                    .keyboardShortcut(.defaultAction)
                }
            }
            .foregroundStyle(p.text)
            .padding(EdgeInsets(top: 20, leading: 18, bottom: 16, trailing: 18))
            .frame(width: 300)
            .popoverSurface()
            .transition(.scale(scale: 0.94).combined(with: .opacity))
            .accessibilityAddTraits(.isModal)
        }
    }
}

// MARK: - Style change

/// A short curtain in the new style's colors, with its name.
struct StyleWipe: View {
    var theme: Theme
    /// Where the stage is, from the window's top leading corner, so the
    /// pattern lines up with the real one it gives way to.
    var stage: CGRect?
    /// The light and dark button's centre, from the window's top trailing corner.
    static let origin = CGSize(width: 101, height: 25)
    static let growMS = 560
    static let fadeMS = 320
    /// About the corners of a macOS 26 window with a toolbar.
    static let windowRadius: CGFloat = 26
    @State private var grown = false
    @State private var named = false
    @State private var faded = false

    var body: some View {
        GeometryReader { g in
            let c = CGPoint(x: g.size.width - Self.origin.width, y: Self.origin.height)
            let reach = 2 * hypot(max(c.x, g.size.width - c.x), max(c.y, g.size.height - c.y))
            // Always the solid look: a see-through curtain lets the old
            // window show through it, pattern over pattern.
            let solid = Theme(style: theme.style, dark: theme.dark, material: .solid)
            ZStack(alignment: .topLeading) {
                solid.palette.win
                if let stage {
                    StageBackground()
                        .frame(width: stage.width, height: stage.height)
                        .offset(x: stage.minX, y: stage.minY)
                } else {
                    StageBackground()
                }
                HStack(spacing: 14) {
                    PacketGlyph(glyph: theme.traits.glyph, size: 44)
                    Text(theme.title(theme.dark
                         ? String(localized: "\(theme.traits.name) · Dark", comment: "A style name and its dark version, e.g. “Glide · Dark”")
                         : String(localized: "\(theme.traits.name) · Light", comment: "A style name and its light version, e.g. “Glide · Light”")))
                        .font(theme.display(theme.traits.uppercase ? 28 : 36))
                        .foregroundStyle(solid.palette.text)
                }
                .scaleEffect(named ? 1 : 0.6)
                .opacity(named ? 1 : 0)
                .frame(maxWidth: .infinity, maxHeight: .infinity)
            }
            .environment(\.theme, solid)
            .mask {
                Circle()
                    .frame(width: grown ? reach : 0, height: grown ? reach : 0)
                    .position(c)
            }
        }
        .clipShape(RoundedRectangle(cornerRadius: Self.windowRadius, style: .continuous))
        .opacity(faded ? 0 : 1)
        .allowsHitTesting(false)
        .accessibilityHidden(true)
        .onAppear {
            withAnimation(.timingCurve(0.6, 0, 0.35, 1, duration: Double(Self.growMS) / 1000)) { grown = true }
            withAnimation(.spring(duration: 0.35, bounce: 0.45).delay(0.12)) { named = true }
            // Once it covers the window, which changes under it, it fades away.
            withAnimation(.easeOut(duration: Double(Self.fadeMS) / 1000).delay(Double(Self.growMS) / 1000)) { faded = true }
        }
    }
}
