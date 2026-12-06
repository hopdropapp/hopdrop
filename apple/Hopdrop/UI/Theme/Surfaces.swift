import SwiftUI

/// A rounded rectangle whose corners can be elliptical, like CSS
/// `border-radius: a b c d / e f g h` with percentages.
nonisolated struct BlobShape: InsettableShape {
    /// Horizontal radii (top-left, top-right, bottom-right, bottom-left) as fractions of the width.
    var h: [CGFloat] = [0.46, 0.54, 0.52, 0.48]
    /// Vertical radii in the same order, as fractions of the height.
    var v: [CGFloat] = [0.55, 0.45, 0.55, 0.45]
    var inset: CGFloat = 0

    func path(in rect: CGRect) -> Path {
        let r = rect.insetBy(dx: inset, dy: inset)
        let w = r.width, ht = r.height
        let k: CGFloat = 0.5523  // circle-to-bezier constant
        let (tl, tr, br, bl) = ((h[0] * w, v[0] * ht), (h[1] * w, v[1] * ht), (h[2] * w, v[2] * ht), (h[3] * w, v[3] * ht))
        var p = Path()
        p.move(to: CGPoint(x: r.minX + tl.0, y: r.minY))
        p.addLine(to: CGPoint(x: r.maxX - tr.0, y: r.minY))
        p.addCurve(to: CGPoint(x: r.maxX, y: r.minY + tr.1),
                   control1: CGPoint(x: r.maxX - tr.0 * (1 - k), y: r.minY),
                   control2: CGPoint(x: r.maxX, y: r.minY + tr.1 * (1 - k)))
        p.addLine(to: CGPoint(x: r.maxX, y: r.maxY - br.1))
        p.addCurve(to: CGPoint(x: r.maxX - br.0, y: r.maxY),
                   control1: CGPoint(x: r.maxX, y: r.maxY - br.1 * (1 - k)),
                   control2: CGPoint(x: r.maxX - br.0 * (1 - k), y: r.maxY))
        p.addLine(to: CGPoint(x: r.minX + bl.0, y: r.maxY))
        p.addCurve(to: CGPoint(x: r.minX, y: r.maxY - bl.1),
                   control1: CGPoint(x: r.minX + bl.0 * (1 - k), y: r.maxY),
                   control2: CGPoint(x: r.minX, y: r.maxY - bl.1 * (1 - k)))
        p.addLine(to: CGPoint(x: r.minX, y: r.minY + tl.1))
        p.addCurve(to: CGPoint(x: r.minX + tl.0, y: r.minY),
                   control1: CGPoint(x: r.minX, y: r.minY + tl.1 * (1 - k)),
                   control2: CGPoint(x: r.minX + tl.0 * (1 - k), y: r.minY))
        p.closeSubpath()
        return p
    }

    func inset(by amount: CGFloat) -> BlobShape {
        var s = self
        s.inset += amount
        return s
    }
}

extension BubbleShape {
    var shape: AnyInsettableShape {
        switch self {
        case .circle: AnyInsettableShape(Circle())
        case .rounded(let r): AnyInsettableShape(RoundedRectangle(cornerRadius: r, style: .continuous))
        case .blob: AnyInsettableShape(BlobShape())
        }
    }
}

/// Type-erased insettable shape.
nonisolated struct AnyInsettableShape: InsettableShape {
    private let make: @Sendable (CGRect, CGFloat) -> Path
    private var amount: CGFloat = 0

    init<S: InsettableShape>(_ shape: S) {
        make = { rect, inset in shape.inset(by: inset).path(in: rect) }
    }

    func path(in rect: CGRect) -> Path { make(rect, amount) }

    func inset(by amount: CGFloat) -> AnyInsettableShape {
        var s = self
        s.amount += amount
        return s
    }
}

/// Draws a themed surface: fill, border and the style's shadows, or Liquid
/// Glass with a light rim when the Glass material is on.
struct ThemedSurface<S: InsettableShape>: ViewModifier {
    @Environment(\.theme) private var theme
    var shape: S
    var fill: Color
    var border: Stroke
    var shadows: [Shadow]

    func body(content: Content) -> some View {
        styled(content)
            // The whole surface takes clicks, not just what is drawn on it:
            // glass is seen but not hit, so a button on it would only answer
            // on its icon while its hover already showed.
            .contentShape(shape)
    }

    @ViewBuilder
    private func styled(_ content: Content) -> some View {
        if theme.isGlass {
            content
                .glassEffect(.regular.tint(fill.opacity(0.25)), in: shape)
                .overlay(shape.strokeBorder(Color.white.opacity(theme.dark ? 0.22 : 0.7), lineWidth: 1))
        } else {
            content
                .background {
                    ZStack {
                        ForEach(Array(shadows.enumerated()), id: \.offset) { _, s in
                            if !s.inset {
                                shape.inset(by: -s.spread)
                                    .fill(s.color)
                                    .offset(x: s.x, y: s.y)
                                    .blur(radius: s.blur / 2)
                            }
                        }
                        shape.fill(fill)
                    }
                }
                .overlay {
                    if border.width > 0 {
                        shape.strokeBorder(border.color, style: border.style)
                    }
                }
        }
    }
}

extension View {
    func surface<S: InsettableShape>(_ shape: S, fill: Color, border: Stroke, shadows: [Shadow]) -> some View {
        modifier(ThemedSurface(shape: shape, fill: fill, border: border, shadows: shadows))
    }

    /// A card in the current style.
    func themedCard(radius: CGFloat? = nil) -> some View {
        modifier(ThemedCard(radius: radius))
    }

    /// A small control in the current style (pill or rounded square).
    func themedControl(height: CGFloat = 34) -> some View {
        modifier(ThemedControl(height: height))
    }
}

private struct ThemedCard: ViewModifier {
    @Environment(\.theme) private var theme
    var radius: CGFloat?

    func body(content: Content) -> some View {
        let p = theme.palette
        content.surface(
            RoundedRectangle(cornerRadius: radius ?? theme.traits.radius, style: .continuous),
            fill: p.card, border: p.cardBorder, shadows: p.cardShadow
        )
    }
}

private struct ThemedControl: ViewModifier {
    @Environment(\.theme) private var theme
    var height: CGFloat

    func body(content: Content) -> some View {
        let p = theme.palette
        content
            .frame(height: height)
            .surface(
                RoundedRectangle(cornerRadius: min(theme.traits.controlRadius, height / 2), style: .continuous),
                fill: p.card, border: p.btnBorder, shadows: p.btnShadow
            )
    }
}
