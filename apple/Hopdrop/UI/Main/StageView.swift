import SwiftUI

/// The orbit: you in the middle, devices on the same network on the inner
/// ring, devices elsewhere on the outer ring.
struct StageView: View {
    @Environment(\.theme) private var theme
    var data: ScreenData
    /// Width kept free on the right for the side card.
    var reservedRight: CGFloat
    var onTapDevice: (StageDevice) -> Void = { _ in }

    var body: some View {
        GeometryReader { geo in
            let g = Geometry(size: geo.size, reservedRight: reservedRight)
            ZStack(alignment: .topLeading) {
                rings(g)
                ringLabel(theme.traits.farLabel, at: CGPoint(x: g.center.x - 60 * g.scale, y: g.center.y - g.far.height))
                ringLabel(theme.traits.nearLabel, at: CGPoint(x: g.center.x - 60 * g.scale, y: g.center.y - g.near.height))
                arcs(g)
                ForEach(data.devices) { device in
                    DeviceBubble(device: device) { onTapDevice(device) }
                        .position(g.point(device.ring, device.angle))
                }
                YouBubble(name: data.deviceName, visible: data.visible, sending: data.sending)
                    .position(g.center)
                AddBubble()
                    .position(g.point(.far, 72))
            }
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
    }

    private func ringLabel(_ text: String, at point: CGPoint) -> some View {
        Text(text.uppercased())
            .font(.system(size: 10.5, weight: .bold))
            .tracking(1.2)
            .foregroundStyle(theme.palette.muted)
            .padding(.horizontal, 10)
            .padding(.vertical, 3)
            .background(theme.palette.labelBg, in: .capsule)
            .position(point)
    }

    /// A dotted flight path from you to every device with something in flight.
    private func arcs(_ g: Geometry) -> some View {
        Canvas { ctx, _ in
            for d in data.devices where d.progress != nil {
                let end = g.point(d.ring, d.angle)
                var path = Path()
                path.move(to: g.center)
                let mid = CGPoint(x: (g.center.x + end.x) / 2 - 30, y: min(g.center.y, end.y) - 10)
                path.addQuadCurve(to: end, control: mid)
                ctx.stroke(path, with: .color(theme.palette.arc),
                           style: StrokeStyle(lineWidth: theme.traits.arcWidth, lineCap: .round, dash: theme.traits.arcDash))
            }
        }
        .allowsHitTesting(false)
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

        func point(_ ring: StageDevice.Ring, _ angle: Double) -> CGPoint {
            let r = ring == .near ? near : far
            let a = angle * .pi / 180
            return CGPoint(x: center.x + r.width * cos(a), y: center.y + r.height * sin(a))
        }
    }
}

/// A device on the ring, with its name underneath.
struct DeviceBubble: View {
    @Environment(\.theme) private var theme
    var device: StageDevice
    var action: () -> Void
    @State private var hovering = false

    var body: some View {
        let p = theme.palette
        let shape = theme.traits.bubbleShape.shape
        VStack(spacing: 6) {
            Button(action: action) {
                Image(systemName: device.icon.symbol)
                    .font(.system(size: 20, weight: .regular))
                    .foregroundStyle(p.bubIcon)
                    .frame(width: 56, height: 56)
                    .surface(shape, fill: p.bub,
                             border: device.ring == .far ? (p.bubFarBorder ?? p.bubBorder) : p.bubBorder,
                             shadows: p.bubShadow)
                    .overlay { progressRing(shape) }
                    .scaleEffect(hovering ? 1.06 : 1)
                    .animation(.spring(duration: 0.25, bounce: 0.4), value: hovering)
            }
            .buttonStyle(.plain)
            .onHover { hovering = $0 }
            .opacity(device.reach == .offline ? 0.45 : 1)

            BubbleLabel(title: device.name, detail: device.speed.map { s in
                "\(Int((device.progress ?? 0) * 100))% · \(s)"
            } ?? device.detail, highlight: device.progress != nil)
        }
        .frame(width: 170)
        .offset(y: 20)
    }

    @ViewBuilder
    private func progressRing(_ shape: AnyInsettableShape) -> some View {
        if let progress = device.progress {
            shape.inset(by: -5)
                .trim(from: 0, to: progress)
                .stroke(theme.palette.arc, style: StrokeStyle(lineWidth: 4, lineCap: .round))
                .rotationEffect(.degrees(-90))
                .allowsHitTesting(false)
        }
    }
}

/// The name card under a bubble.
struct BubbleLabel: View {
    @Environment(\.theme) private var theme
    var title: String
    var detail: String
    var highlight = false

    var body: some View {
        VStack(spacing: 1) {
            Text(theme.title(title))
                .font(theme.display(13))
                .foregroundStyle(theme.palette.text)
            Text(detail)
                .font(.system(size: 11, weight: highlight ? .semibold : .regular))
                .foregroundStyle(highlight ? theme.palette.ink : theme.palette.muted)
        }
        .lineLimit(1)
        .fixedSize()
        .padding(.horizontal, 9)
        .padding(.vertical, 3)
        .background(theme.palette.labelBg, in: .rect(cornerRadius: 10))
    }
}

/// You, in the middle: the logo, with a ring for everything you are sending
/// and two expanding pulses while you are visible.
struct YouBubble: View {
    @Environment(\.theme) private var theme
    @Environment(\.accessibilityReduceMotion) private var reduceMotion
    var name: String
    var visible: Bool
    /// Average progress of outgoing transfers, or nil when nothing is flowing.
    var sending: Double?

    var body: some View {
        VStack(spacing: 0) {
            ZStack {
                if visible && !reduceMotion {
                    TimelineView(.animation) { context in
                        let t = context.date.timeIntervalSinceReferenceDate
                        ZStack {
                            pulse(phase: (t / 2.8).truncatingRemainder(dividingBy: 1))
                            pulse(phase: ((t + 1.4) / 2.8).truncatingRemainder(dividingBy: 1))
                        }
                    }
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
                }
                LogoTile(size: 92)
                    .shadow(color: .black.opacity(0.2), radius: 5, y: 6)
                    .opacity(visible ? 1 : 0.55)
            }
            .frame(width: 120, height: 120)
            BubbleLabel(title: "You", detail: "\(name) · \(visible ? "visible" : "hidden")")
                .padding(.top, -2)
        }
        .offset(y: 26)
    }

    private func pulse(phase: Double) -> some View {
        RoundedRectangle(cornerRadius: 30, style: .continuous)
            .stroke(theme.palette.accent, lineWidth: 2)
            .frame(width: 92, height: 92)
            .scaleEffect(1 + 0.85 * phase)
            .opacity(0.6 * (1 - phase))
    }
}

/// Pair with someone far away: code, QR or manual.
struct AddBubble: View {
    @Environment(\.theme) private var theme

    var body: some View {
        VStack(spacing: 6) {
            Button {} label: {
                Image(systemName: "plus")
                    .font(.system(size: 20, weight: .light))
                    .foregroundStyle(theme.palette.text)
                    .frame(width: 56, height: 56)
                    .background {
                        theme.traits.bubbleShape.shape
                            .strokeBorder(theme.palette.text.opacity(0.7), style: StrokeStyle(lineWidth: 1.5, dash: [5, 4]))
                    }
            }
            .buttonStyle(.plain)
            BubbleLabel(title: "Someone far away", detail: "Code · QR · Manual")
        }
        .frame(width: 170)
        .offset(y: 20)
    }
}

extension StageDevice.Icon {
    var symbol: String {
        switch self {
        case .phone: "iphone"
        case .tablet: "ipad"
        case .laptop: "laptopcomputer"
        case .desktop: "desktopcomputer"
        case .mini: "macmini"
        }
    }
}
