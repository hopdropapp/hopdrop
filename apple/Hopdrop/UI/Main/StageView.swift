import AppKit
import SwiftUI
import UniformTypeIdentifiers

/// The orbit: you in the middle, devices on the same network on the inner
/// ring, devices elsewhere on the outer ring.
struct StageView: View {
    @Environment(\.theme) private var theme
    @Environment(Store.self) private var store
    /// Width kept free on the right for the side card.
    var reservedRight: CGFloat

    var body: some View {
        GeometryReader { geo in
            let g = Geometry(size: geo.size, reservedRight: reservedRight)
            let layout = store.crowded ? store.crowdLayout() : nil
            let seated = layout?.seated ?? store.ringIDs.compactMap { store.devices[$0] }
            ZStack(alignment: .topLeading) {
                rings(g)
                ringLabel(theme.traits.farLabel, at: CGPoint(x: g.center.x - 60 * g.scale, y: g.center.y - g.far.height))
                ringLabel(theme.traits.nearLabel, at: CGPoint(x: g.center.x - 60 * g.scale, y: g.center.y - g.near.height))
                if store.liveFlights.contains(where: { $0.reach == .relay }) {
                    relayBadge.position(g.relay)
                }
                connector(g, size: geo.size, seated: seated)
                FlightPaths(g: g, seated: seated)
                YouBubble(name: store.deviceName, visible: store.settings.visibility != .hidden,
                          detail: youDetail,
                          sending: store.totalProgress.map { $0 / 100 }) {
                    withAnimation { store.toggle(.me) }
                }
                .position(g.center)
                ForEach(Array(seated.enumerated()), id: \.element.id) { i, d in
                    DeviceBubble(device: d, index: i)
                        .position(g.point(d.ring, d.angle))
                }
                if let layout { clusters(layout, g) }
                AddBubble { withAnimation { store.toggle(.invite) } }
                    .position(g.point(.far, store.crowded ? CrowdLayout.addAngle : store.samState == .paired ? 40 : 75))
                if let k = store.knock {
                    KnockBubble(knock: k) { withAnimation { store.lane = .incoming } }
                        .position(g.point(.far, 140))
                        .transition(.scale.combined(with: .opacity))
                }
                if let toast = store.toast {
                    ToastView(text: toast)
                        .fixedSize()
                        .position(x: g.center.x, y: 30)
                        .id(toast)
                }
            }
            .animation(.spring(duration: 0.35, bounce: 0.3), value: store.knock)
            .animation(.easeOut(duration: 0.25), value: store.toast)
        }
    }

    /// Under your own bubble, after this Mac's name.
    private var youDetail: String {
        switch store.settings.visibility {
        case .everyone: String(localized: "visible", comment: "Under your bubble: everyone nearby can find this Mac")
        case .paired: String(localized: "paired only", comment: "Under your bubble: only paired devices can find this Mac")
        case .hidden: String(localized: "hidden", comment: "Under your bubble: no one can find this Mac")
        }
    }

    private func rings(_ g: Geometry) -> some View {
        let style = StrokeStyle(lineWidth: theme.traits.ringWidth, dash: theme.traits.ringDash)
        return ZStack {
            Ellipse().stroke(theme.palette.ring, style: style)
                .frame(width: g.far.width * 2, height: g.far.height * 2)
                .position(g.center)
            Ellipse().stroke(theme.palette.ring, style: style)
                .frame(width: g.near.width * 2, height: g.near.height * 2)
                .position(g.center)
        }
        .allowsHitTesting(false)
    }

    private func ringLabel(_ text: String, at point: CGPoint) -> some View {
        Text(text.uppercased())
            .font(.system(size: 10.5, weight: .bold))
            .tracking(1.2)
            .foregroundStyle(theme.palette.muted)
            .padding(.horizontal, 10)
            .padding(.vertical, 3)
            .background(theme.palette.labelBg.opacity(0.7), in: .capsule)
            .position(point)
            .allowsHitTesting(false)
    }

    private var relayBadge: some View {
        let p = theme.palette
        return HStack(spacing: 6) {
            Image(systemName: "cloud").foregroundStyle(p.warnFg)
            Text(verbatim: store.relayLabel).foregroundStyle(p.warnFg)
        }
        .font(.system(size: 11.5, weight: .semibold))
        .padding(.horizontal, 10)
        .padding(.vertical, 5)
        .background(p.warnBg, in: .capsule)
        .allowsHitTesting(false)
    }

    /// A dotted line from what you clicked to its card.
    @ViewBuilder
    private func connector(_ g: Geometry, size: CGSize, seated: [Device]) -> some View {
        let anchor: CGPoint? = {
            switch store.shownLane {
            case .me: return CGPoint(x: g.center.x + 46, y: g.center.y - 30)
            case .invite:
                let a = store.crowded ? CrowdLayout.addAngle : store.samState == .paired ? 40 : 75
                let p = g.point(.far, a)
                return CGPoint(x: p.x + 30, y: p.y)
            case .incoming:
                let p = g.point(.far, 140)
                return CGPoint(x: p.x + 30, y: p.y)
            case .detail:
                guard let f = store.detailFlight, let d = seated.first(where: { $0.id == f.deviceID }) else { return nil }
                let p = g.point(d.ring, d.angle)
                return CGPoint(x: p.x + 30, y: p.y)
            default: return nil
            }
        }()
        if let a = anchor {
            let end = CGPoint(x: size.width - reservedRight + 16, y: 44)
            Path { path in
                path.move(to: a)
                path.addCurve(to: end, control1: CGPoint(x: a.x + 120, y: a.y), control2: CGPoint(x: end.x - 74, y: end.y))
            }
            .stroke(theme.palette.muted.opacity(0.6), style: StrokeStyle(lineWidth: 1.5, dash: [3, 5]))
            .allowsHitTesting(false)
        }
    }

    @ViewBuilder
    private func clusters(_ layout: CrowdLayout, _ g: Geometry) -> some View {
        ForEach(layout.groups) { group in
            ClusterBubble(icon: store.devices[group.ids[0]]?.icon.symbol, count: nil, name: group.owner,
                          detail: String(localized: "\(group.ids.count) devices"), stacked: true) {
                store.openCrowd(filter: "owner:" + group.owner)
            }
            .position(g.point(group.ring, group.angle))
        }
        if !layout.rest.isEmpty {
            ClusterBubble(icon: nil, count: "+\(layout.rest.count)", name: String(localized: "More nearby"),
                          detail: String(localized: "Find, pin", comment: "Under the “More nearby” bubble: what clicking it lets you do")) {
                store.openCrowd(filter: nil)
            }
            .position(g.point(.far, CrowdLayout.moreAngle))
        }
        if !layout.offline.isEmpty {
            ClusterBubble(icon: nil, count: "\(layout.offline.count)", name: String(localized: "\(layout.offline.count) offline"),
                          detail: String(localized: "Not taking a seat"), dashed: true) {
                store.openCrowd(filter: "off")
            }
            .position(g.point(.far, CrowdLayout.offAngle))
        }
    }

    /// Where things sit, scaled from the design's 1200 × 550 stage.
    struct Geometry {
        var center: CGPoint
        var near: CGSize
        var far: CGSize
        var scale: CGFloat

        init(size: CGSize, reservedRight: CGFloat) {
            let free = max(size.width - reservedRight, 300)
            scale = min(free / 838, size.height / 550, 1.25)
            center = CGPoint(x: free / 2 + 20 * scale, y: size.height * 0.495)
            near = CGSize(width: 175 * scale, height: 118 * scale)
            far = CGSize(width: 320 * scale, height: 205 * scale)
        }

        /// Where relayed paths bend, top right of the orbit.
        var relay: CGPoint { CGPoint(x: center.x + 250 * scale, y: center.y - 224 * scale) }

        func point(_ ring: Ring, _ angle: Double) -> CGPoint {
            let r = ring == .near ? near : far
            let a = angle * .pi / 180
            return CGPoint(x: center.x + r.width * cos(a), y: center.y + r.height * sin(a))
        }
    }
}

// MARK: - Flight paths

/// Arcs from you to every device with something in flight, and the packet
/// riding each one.
private struct FlightPaths: View {
    @Environment(\.theme) private var theme
    @Environment(Store.self) private var store
    @Environment(\.stageVisible) private var stageVisible
    var g: StageView.Geometry
    var seated: [Device]

    var body: some View {
        let p = theme.palette
        let items: [(Flight, Path)] = store.liveFlights.compactMap { f in
            guard let d = seated.first(where: { $0.id == f.deviceID }) else { return nil }
            return (f, path(for: f, to: g.point(d.ring, d.angle)))
        }
        ZStack {
            ForEach(items, id: \.0.id) { f, path in
                path.stroke(p.arc, style: StrokeStyle(lineWidth: theme.traits.arcWidth, lineCap: .round,
                                                      dash: f.asking > 0 ? [4, 8] : theme.traits.arcDash))
            }
            TimelineView(.animation(paused: !stageVisible || !items.contains { $0.0.flowing })) { ctx in
                let t = ctx.date.timeIntervalSinceReferenceDate
                ZStack {
                    ForEach(items, id: \.0.id) { f, path in
                        if f.flowing {
                            let dur = f.reach == .lan ? 0.9 : f.reach == .direct ? 1.5 : 2.6
                            let phase = (t / dur).truncatingRemainder(dividingBy: 1)
                            let eased = phase < 0.5 ? 2 * phase * phase : 1 - pow(-2 * phase + 2, 2) / 2
                            if let point = path.trimmedPath(from: 0, to: max(0.001, eased)).currentPoint {
                                PacketGlyph(glyph: theme.traits.glyph).position(point)
                            }
                        }
                    }
                }
            }
        }
        .allowsHitTesting(false)
    }

    private func path(for f: Flight, to end: CGPoint) -> Path {
        let c = g.center
        var path = Path()
        if f.reach == .relay {
            let r = g.relay
            let mid1 = CGPoint(x: (c.x + r.x) / 2 - 40 * g.scale, y: r.y - 10 * g.scale)
            let mid2 = CGPoint(x: r.x + 70 * g.scale, y: (r.y + end.y) / 2 - 20 * g.scale)
            if f.outgoing {
                path.move(to: c)
                path.addQuadCurve(to: r, control: mid1)
                path.addQuadCurve(to: end, control: mid2)
            } else {
                path.move(to: end)
                path.addQuadCurve(to: r, control: mid2)
                path.addQuadCurve(to: c, control: mid1)
            }
        } else {
            let q = CGPoint(x: (c.x + end.x) / 2, y: min(c.y, end.y) - 80 * g.scale)
            path.move(to: f.outgoing ? c : end)
            path.addQuadCurve(to: f.outgoing ? end : c, control: q)
        }
        return path
    }
}

// MARK: - Bubbles

/// Makes a view bob gently, offset in time by `index`. Core Animation runs
/// the translation in the render server, so it costs the app zero frames and
/// emits no per-frame UpdateCycle/CATransaction signposts.
private struct Bob: ViewModifier {
    var index: Int
    /// The part that takes clicks and drops, at the top middle of the content.
    var target: CGSize
    @Environment(\.theme) private var theme
    @Environment(Store.self) private var store
    @Environment(\.colorScheme) private var colorScheme
    @Environment(\.accessibilityReduceMotion) private var reduceMotion
    @Environment(\.stageVisible) private var stageVisible

    func body(content: Content) -> some View {
        if reduceMotion {
            content
        } else {
            BobHost(
                active: stageVisible,
                index: index,
                target: target,
                content: content
                    .padding(.vertical, BobMetrics.margin)
                    .environment(\.theme, theme)
                    .environment(store)
                    .environment(\.colorScheme, colorScheme)
                    .tint(theme.palette.accent)
            )
        }
    }
}

private enum BobMetrics {
    /// Room above and below the content for its shadow and its movement.
    static let margin: CGFloat = 16
}

private struct BobHost<Content: View>: NSViewRepresentable {
    var active: Bool
    var index: Int
    var target: CGSize
    var content: Content

    func makeNSView(context: Context) -> BobLayerView<Content> {
        let view = BobLayerView(rootView: content, target: target)
        view.update(rootView: content, active: active, phaseOffset: Double(index) * 0.41)
        return view
    }

    func updateNSView(_ view: BobLayerView<Content>, context: Context) {
        view.update(rootView: content, active: active, phaseOffset: Double(index) * 0.41)
    }

    func sizeThatFits(_ proposal: ProposedViewSize, nsView: BobLayerView<Content>, context: Context) -> CGSize? {
        nsView.contentSize
    }
}

final class BobLayerView<Content: View>: NSView {
    private let host: NSHostingView<Content>
    private var animating = false
    private var phaseOffset: Double = 0
    private let target: CGSize

    init(rootView: Content, target: CGSize) {
        host = NSHostingView(rootView: rootView)
        self.target = target
        super.init(frame: .zero)
        wantsLayer = true
        clipsToBounds = false
        layer?.masksToBounds = false
        // `contentSize` reads this. Without it the view is 0 × 0: the bubble
        // still draws, past its bounds, but no click or drop can reach it.
        host.sizingOptions = .intrinsicContentSize
        host.wantsLayer = true
        host.clipsToBounds = false
        host.layer?.masksToBounds = false
        host.translatesAutoresizingMaskIntoConstraints = false
        addSubview(host)
        NSLayoutConstraint.activate([
            host.leadingAnchor.constraint(equalTo: leadingAnchor),
            host.trailingAnchor.constraint(equalTo: trailingAnchor),
            host.topAnchor.constraint(equalTo: topAnchor),
            host.bottomAnchor.constraint(equalTo: bottomAnchor),
        ])
    }

    @available(*, unavailable)
    required init?(coder: NSCoder) { fatalError("init(coder:) is not supported") }

    /// Only the bubble itself. A hosting view claims its whole frame, and the
    /// empty part of this one can lie over a neighbour.
    override func hitTest(_ point: NSPoint) -> NSView? {
        let p = convert(point, from: superview)
        let area = NSRect(x: bounds.midX - target.width / 2, y: bounds.maxY - BobMetrics.margin - target.height,
                          width: target.width, height: target.height)
        return area.contains(p) ? super.hitTest(point) : nil
    }

    func update(rootView: Content, active: Bool, phaseOffset: Double) {
        host.rootView = rootView
        self.phaseOffset = phaseOffset
        setAnimating(active)
    }

    override func layout() {
        super.layout()
        if animating && host.layer?.animation(forKey: "bob") == nil {
            start()
        }
    }

    private func setAnimating(_ active: Bool) {
        guard active != animating else { return }
        animating = active
        if active {
            start()
        } else {
            host.layer?.removeAnimation(forKey: "bob")
        }
    }

    private func start() {
        guard let layer = host.layer else { return }
        let anim = CABasicAnimation(keyPath: "transform.translation.y")
        anim.fromValue = -3.0
        anim.toValue = 3.0
        anim.duration = 2.1
        anim.autoreverses = true
        anim.repeatCount = .infinity
        anim.timingFunction = CAMediaTimingFunction(name: .easeInEaseOut)
        anim.isRemovedOnCompletion = false
        anim.beginTime = CACurrentMediaTime() - phaseOffset
        layer.add(anim, forKey: "bob")
    }

    var contentSize: CGSize { host.fittingSize }
}

/// A device on the ring, with its name and status underneath.
struct DeviceBubble: View {
    @Environment(\.theme) private var theme
    @Environment(Store.self) private var store
    var device: Device
    var index: Int
    @State private var hovering = false
    @State private var targeted = false
    private static let size = CGSize(width: 56, height: 56)

    var body: some View {
        let p = theme.palette
        let d = device
        let shape = theme.traits.bubbleShape.shape
        let flight = store.lastFlight(for: d.id)
        let active = flight.map { !$0.done } ?? false
        let off = store.isUnavailable(d)
        let got = store.pocket?.sentTo.contains(d.id) ?? false
        let status = statusText(flight)
        VStack(spacing: 6) {
            Button { store.send(to: d.id) } label: {
                Image(systemName: d.icon.symbol)
                    .font(.system(size: 20, weight: .regular))
                    .foregroundStyle(p.bubIcon)
                    .frame(width: Self.size.width, height: Self.size.height)
                    .surface(shape, fill: p.bub, border: d.ring == .far ? (p.bubFarBorder ?? p.bubBorder) : p.bubBorder,
                             shadows: p.bubShadow)
                    .overlay {
                        if let f = flight, active, f.asking == 0 {
                            shape.inset(by: -5)
                                .trim(from: 0, to: f.progress / 100)
                                .stroke(p.arc, style: StrokeStyle(lineWidth: 4, lineCap: .round))
                                .rotationEffect(.degrees(-90))
                                .animation(.linear(duration: 0.4), value: f.progress)
                        }
                    }
                    .overlay {
                        if targeted {
                            shape.inset(by: -9).stroke(p.accent, style: StrokeStyle(lineWidth: 2, dash: [5, 4]))
                        }
                    }
                    .overlay(alignment: .topTrailing) {
                        if got {
                            Image(systemName: "checkmark")
                                .font(.system(size: 9, weight: .heavy))
                                .foregroundStyle(.white)
                                .frame(width: 18, height: 18)
                                .background(p.okFg, in: theme.controlShape)
                                .offset(x: 4, y: -4)
                        }
                    }
                    .scaleEffect(hovering || targeted ? 1.06 : 1)
                    .animation(.spring(duration: 0.25, bounce: 0.4), value: hovering || targeted)
                    .opacity(off ? 0.45 : 1)
            }
            .buttonStyle(.plain)
            .contextMenu {
                if d.paired {
                    Button("Forget \(d.name)…") { store.confirm = .forgetDevice(id: d.id, name: d.name) }
                }
            }
            .onHover { hovering = $0 }
            .help(off ? "\(d.name) is unavailable" : got ? "\(d.name) already has this batch" : "\(store.verb) your pocket to \(d.name)")
            .accessibilityLabel(off ? "\(d.name), unavailable" : got ? "\(d.name), already has this batch" : "\(store.verb) your pocket to \(d.name)")
            .onDrop(of: [.fileURL, .plainText], isTargeted: $targeted) { providers in
                Drops.handle(providers, store: store, device: d.id)
            }

            BubbleLabel(title: d.name, detail: status.text, color: status.color)
        }
        .frame(width: 170)
        .modifier(Bob(index: index, target: Self.size))
        .offset(y: 20)
    }

    private func statusText(_ f: Flight?) -> (text: String, color: Color?) {
        let p = theme.palette
        let d = device
        if let f, !f.done {
            if f.asking > 0 { return (String(localized: "Asking…"), p.ink) }
            if f.paused { return (String(localized: "Paused · \(Int(f.progress))%"), p.ink) }
            let speed = store.demo
                ? (["lan": "112 MB/s", "direct": "38 MB/s", "relay": "3.1 MB/s"][f.reach.rawValue] ?? "")
                : (f.rate.map { $0 > 0 ? Format.rate($0) : String(localized: "starting", comment: "Transfer status: connected, no speed measured yet") } ?? "")
            return ("\(Int(f.progress))% · \(speed)", p.ink)
        }
        if let f, f.done {
            if let failure = f.failureTitle { return (failure, p.warnFg) }
            return (f.outgoing ? String(localized: "Landed ✓", comment: "Under a device: the files reached it")
                               : String(localized: "Received ✓", comment: "Under a device: its files arrived here"), p.okFg)
        }
        if d.localSend && !store.settings.localSend { return (String(localized: "LocalSend is off"), nil) }
        if store.isBlocked(d) {
            return (store.settings.reach == .localOnly ? String(localized: "Outside this network")
                                                       : String(localized: "Needs the relay"), nil)
        }
        return ("\(d.kind) · \(d.reach.label)", nil)
    }
}

/// The name card under a bubble.
struct BubbleLabel: View {
    @Environment(\.theme) private var theme
    var title: String
    var detail: String
    var color: Color?

    var body: some View {
        VStack(spacing: 1) {
            Text(theme.title(title))
                .font(theme.display(13))
                .foregroundStyle(theme.palette.text)
            Text(detail)
                .font(.system(size: 11, weight: color == nil ? .regular : .semibold))
                .foregroundStyle(color ?? theme.palette.muted)
        }
        .lineLimit(1)
        .fixedSize()
        .padding(.horizontal, 9)
        .padding(.vertical, 3)
        .background(theme.palette.labelBg.opacity(0.5), in: theme.tagShape(10))
        .allowsHitTesting(false)
    }
}

/// You, in the middle: the logo, with a ring for everything you are sending
/// and two expanding pulses while you are visible.
struct YouBubble: View {
    @Environment(\.theme) private var theme
    @Environment(\.accessibilityReduceMotion) private var reduceMotion
    @Environment(\.stageVisible) private var stageVisible
    var name: String
    var visible: Bool
    var detail: String
    /// Average progress of outgoing transfers, or nil when nothing is flowing.
    var sending: Double?
    var action: () -> Void
    @State private var hovering = false

    var body: some View {
        VStack(spacing: 0) {
            ZStack {
                if visible && !reduceMotion {
                    PulseRings(color: theme.palette.accent, active: stageVisible)
                        .frame(width: 180, height: 180)
                        .allowsHitTesting(false)
                }
                if let sending {
                    RoundedRectangle(cornerRadius: 30, style: .continuous)
                        .fill(AngularGradient(
                            stops: [
                                .init(color: theme.palette.arc, location: 0),
                                .init(color: theme.palette.arc, location: sending),
                                .init(color: theme.palette.track, location: sending),
                                .init(color: theme.palette.track, location: 1),
                            ],
                            center: .center, startAngle: .degrees(-90), endAngle: .degrees(270)))
                        .frame(width: 108, height: 108)
                        .opacity(0.9)
                        .animation(.linear(duration: 0.4), value: sending)
                }
                Button(action: action) {
                    LogoTile(size: 92)
                        .shadow(color: .black.opacity(0.2), radius: 5, y: 6)
                        .opacity(visible ? 1 : 0.55)
                        .scaleEffect(hovering ? 1.04 : 1)
                        .animation(.spring(duration: 0.25, bounce: 0.4), value: hovering)
                }
                .buttonStyle(.plain)
                .onHover { hovering = $0 }
                .help("Receive: a code, a link or your QR")
                .accessibilityLabel("This Mac: receive files")
            }
            .frame(width: 120, height: 120)
            BubbleLabel(title: String(localized: "You", comment: "Label under this Mac’s bubble in the middle of the orbit"),
                        detail: "\(name) · \(detail)")
                .padding(.top, -2)
        }
        .offset(y: 26)
    }

}

/// Two rings expanding out of the logo and fading. Core Animation runs
/// them in the render server, so they cost the app nothing per frame.
private struct PulseRings: NSViewRepresentable {
    var color: Color
    var active: Bool

    func makeNSView(context: Context) -> PulseView { PulseView() }

    func updateNSView(_ view: PulseView, context: Context) {
        view.color = NSColor(color).cgColor
        view.active = active
    }
}

final class PulseView: NSView {
    private let rings = [CAShapeLayer(), CAShapeLayer()]
    var color: CGColor = .clear {
        didSet { rings.forEach { $0.strokeColor = color } }
    }
    var active = true {
        didSet {
            guard active != oldValue else { return }
            if active { start() } else { stop() }
        }
    }

    override init(frame: NSRect) {
        super.init(frame: frame)
        wantsLayer = true
        for ring in rings {
            ring.fillColor = nil
            ring.lineWidth = 2
            ring.opacity = 0
            layer?.addSublayer(ring)
        }
    }

    @available(*, unavailable)
    required init?(coder: NSCoder) { fatalError("init(coder:) is not supported") }

    override var isFlipped: Bool { true }
    override func hitTest(_ point: NSPoint) -> NSView? { nil }

    override func layout() {
        super.layout()
        let b = bounds
        let tile = CGRect(x: b.midX - 46, y: b.midY - 46, width: 92, height: 92)
        CATransaction.begin()
        CATransaction.setDisableActions(true)
        for ring in rings {
            ring.frame = b
            ring.path = CGPath(roundedRect: tile, cornerWidth: 30, cornerHeight: 30, transform: nil)
        }
        CATransaction.commit()
        if active && rings[0].animation(forKey: "pulse") == nil { start() }
    }

    private func start() {
        let now = CACurrentMediaTime()
        for (i, ring) in rings.enumerated() {
            let scale = CABasicAnimation(keyPath: "transform.scale")
            scale.fromValue = 1
            scale.toValue = 1.85
            let fade = CABasicAnimation(keyPath: "opacity")
            fade.fromValue = 0.6
            fade.toValue = 0
            let group = CAAnimationGroup()
            group.animations = [scale, fade]
            group.duration = 2.8
            group.timingFunction = CAMediaTimingFunction(name: .easeOut)
            group.repeatCount = .infinity
            group.isRemovedOnCompletion = false
            // The second ring runs half a cycle behind the first.
            group.beginTime = now - Double(i) * 1.4
            ring.add(group, forKey: "pulse")
        }
    }

    private func stop() {
        for ring in rings {
            ring.removeAnimation(forKey: "pulse")
            ring.opacity = 0
        }
    }
}

/// Pair with someone far away: code, QR or manual.
struct AddBubble: View {
    @Environment(\.theme) private var theme
    var action: () -> Void
    @State private var hovering = false

    var body: some View {
        VStack(spacing: 6) {
            Button(action: action) {
                Image(systemName: "plus")
                    .font(.system(size: 20, weight: .light))
                    .foregroundStyle(theme.palette.text)
                    .frame(width: 56, height: 56)
                    .background {
                        theme.traits.bubbleShape.shape
                            .strokeBorder(theme.palette.text.opacity(0.7), style: StrokeStyle(lineWidth: 1.5, dash: [5, 4]))
                    }
                    .contentShape(theme.traits.bubbleShape.shape)
                    .scaleEffect(hovering ? 1.06 : 1)
                    .animation(.spring(duration: 0.25, bounce: 0.4), value: hovering)
            }
            .buttonStyle(.plain)
            .onHover { hovering = $0 }
            .accessibilityLabel("Send to someone far away")
            BubbleLabel(title: String(localized: "Someone far away"),
                        detail: String(localized: "Code · QR · Manual", comment: "Under the + bubble: the three ways to pair"))
        }
        .frame(width: 170)
        .offset(y: 20)
    }
}

/// Someone knocking: a bubble with a warm halo.
struct KnockBubble: View {
    @Environment(\.theme) private var theme
    @Environment(\.accessibilityReduceMotion) private var reduceMotion
    @Environment(\.stageVisible) private var stageVisible
    var knock: Knock
    var action: () -> Void

    var body: some View {
        let p = theme.palette
        let shape = theme.traits.bubbleShape.shape
        VStack(spacing: 6) {
            Button(action: action) {
                Image(systemName: knock.icon.symbol)
                    .font(.system(size: 20))
                    .foregroundStyle(p.bubIcon)
                    .frame(width: 56, height: 56)
                    .surface(shape, fill: p.bub, border: Stroke(width: 2, dash: [], color: p.warnFg), shadows: p.bubShadow)
                    .background {
                        KnockHalo(shape: shape, color: p.warnBg, active: stageVisible && !reduceMotion)
                            .frame(width: 84, height: 84)
                            .allowsHitTesting(false)
                    }
            }
            .buttonStyle(.plain)
            .accessibilityLabel("\(knock.deviceName) wants to send you files")
            BubbleLabel(title: knock.deviceName, detail: String(localized: "Knocking · \(knock.items.count) items"),
                        color: p.warnFg)
        }
        .frame(width: 170)
        .offset(y: 20)
    }
}

/// Pulsing halo behind `KnockBubble`, driven by Core Animation in the render server.
private struct KnockHalo: NSViewRepresentable {
    var shape: AnyInsettableShape
    var color: Color
    var active: Bool

    func makeNSView(context: Context) -> KnockHaloView { KnockHaloView() }

    func updateNSView(_ view: KnockHaloView, context: Context) {
        view.update(shape: shape, color: NSColor(color).cgColor, active: active)
    }
}

final class KnockHaloView: NSView {
    private let halo = CAShapeLayer()
    private var shape: AnyInsettableShape?
    private var active = false

    override init(frame: NSRect) {
        super.init(frame: frame)
        wantsLayer = true
        clipsToBounds = false
        layer?.masksToBounds = false
        halo.opacity = 0.8
        layer?.addSublayer(halo)
    }

    @available(*, unavailable)
    required init?(coder: NSCoder) { fatalError("init(coder:) is not supported") }

    override var isFlipped: Bool { true }
    override func hitTest(_ point: NSPoint) -> NSView? { nil }

    func update(shape: AnyInsettableShape, color: CGColor, active: Bool) {
        self.shape = shape
        halo.fillColor = color
        updatePath()
        guard active != self.active else { return }
        self.active = active
        if active { start() } else { halo.removeAnimation(forKey: "halo") }
    }

    override func layout() {
        super.layout()
        updatePath()
        if active && halo.animation(forKey: "halo") == nil { start() }
    }

    private func updatePath() {
        guard let shape, !bounds.isEmpty else { return }
        CATransaction.begin()
        CATransaction.setDisableActions(true)
        halo.frame = bounds
        halo.path = shape.path(in: bounds).cgPath
        CATransaction.commit()
    }

    private func start() {
        let scale = CABasicAnimation(keyPath: "transform.scale")
        scale.fromValue = 0.94
        scale.toValue = 1.08
        scale.duration = 0.9
        scale.autoreverses = true
        scale.repeatCount = .infinity
        scale.timingFunction = CAMediaTimingFunction(name: .easeInEaseOut)
        scale.isRemovedOnCompletion = false
        halo.add(scale, forKey: "halo")
    }
}

/// A seat for several devices: someone's group, "+12 more", or the offline count.
struct ClusterBubble: View {
    @Environment(\.theme) private var theme
    var icon: String?
    var count: String?
    var name: String
    var detail: String
    var stacked = false
    var dashed = false
    var action: () -> Void

    var body: some View {
        let p = theme.palette
        let shape = theme.traits.bubbleShape.shape
        VStack(spacing: 6) {
            Button(action: action) {
                Group {
                    if let icon {
                        Image(systemName: icon).font(.system(size: 20)).foregroundStyle(p.bubIcon)
                    } else if let count {
                        Text(count).font(.system(size: 17, weight: .heavy)).foregroundStyle(dashed ? p.muted : p.text)
                    }
                }
                .frame(width: 56, height: 56)
                .background {
                    if dashed {
                        shape.strokeBorder(p.muted, style: StrokeStyle(lineWidth: 2, dash: [5, 4]))
                    } else {
                        ZStack {
                            if stacked {
                                shape.fill(p.bub).overlay(shape.strokeBorder(p.line)).offset(x: 5, y: -5)
                            }
                            shape.fill(stacked ? p.bub : p.soft)
                                .overlay(shape.strokeBorder(p.bubBorder.color, lineWidth: max(1, p.bubBorder.width)))
                        }
                    }
                }
                .contentShape(shape)
            }
            .buttonStyle(.plain)
            .accessibilityLabel("\(name), \(detail)")
            BubbleLabel(title: name, detail: detail)
        }
        .frame(width: 170)
        .offset(y: 20)
    }
}

// MARK: - Drops

/// What happens when something is dropped on a bubble or the window.
enum Drops {
    static let batchPrefix = "hopdrop-batch:"

    /// Drop on a device: an internal batch is sent there; files go into a
    /// new batch and are sent. With no device, things go into the pocket.
    static func handle(_ providers: [NSItemProvider], store: Store, device: String?) -> Bool {
        let fileProviders = providers.filter { $0.hasItemConformingToTypeIdentifier(UTType.fileURL.identifier) }
        if fileProviders.isEmpty,
           let p = providers.first(where: { $0.hasItemConformingToTypeIdentifier(UTType.plainText.identifier) }) {
            _ = p.loadObject(ofClass: NSString.self) { obj, _ in
                guard let s = obj as? String else { return }
                Task { @MainActor in
                    if s.hasPrefix(batchPrefix) {
                        let id = String(s.dropFirst(batchPrefix.count))
                        guard let b = store.batch(withID: id) else { return }
                        if let device { store.send(to: device, batch: b) } else { store.activate(b) }
                    } else {
                        store.activate(store.textBatch(s))
                        if let device { store.send(to: device) }
                    }
                }
            }
            return true
        }
        guard !fileProviders.isEmpty else { return false }
        let group = DispatchGroup()
        let collected = URLBox()
        for p in fileProviders {
            group.enter()
            _ = p.loadObject(ofClass: URL.self) { url, _ in
                if let url { collected.append(url) }
                group.leave()
            }
        }
        group.notify(queue: .main) {
            let urls = collected.urls
            MainActor.assumeIsolated {
                guard !urls.isEmpty else { return }
                store.addFiles(urls)
                if let device { store.send(to: device) }
            }
        }
        return true
    }
}

/// Collects URLs from item providers on any thread.
private final class URLBox: @unchecked Sendable {
    private let lock = NSLock()
    private var list: [URL] = []

    func append(_ url: URL) {
        lock.lock()
        list.append(url)
        lock.unlock()
    }

    var urls: [URL] {
        lock.lock()
        defer { lock.unlock() }
        return list
    }
}
