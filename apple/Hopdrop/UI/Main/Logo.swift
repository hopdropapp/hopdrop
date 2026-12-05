import SwiftUI

/// The Hopdrop mark: a lowercase "h" whose right leg drops into an arrow.
nonisolated struct LogoMark: Shape {
    func path(in rect: CGRect) -> Path {
        // Drawn in the design's 62 × 72 box (origin 20, 14).
        let sx = rect.width / 62, sy = rect.height / 72
        func p(_ x: CGFloat, _ y: CGFloat) -> CGPoint {
            CGPoint(x: rect.minX + (x - 20) * sx, y: rect.minY + (y - 14) * sy)
        }
        var path = Path()
        path.move(to: p(33, 22))
        path.addLine(to: p(33, 80))
        path.move(to: p(33, 53))
        path.addCurve(to: p(48, 37), control1: p(33, 41), control2: p(40, 37))
        path.addCurve(to: p(63, 52), control1: p(57, 37), control2: p(63, 42))
        path.addLine(to: p(63, 75))
        path.move(to: p(53, 65))
        path.addLine(to: p(63, 76))
        path.addLine(to: p(73, 65))
        return path
    }
}

/// The app mark on its gradient squircle, in the style's logo colors.
struct LogoTile: View {
    @Environment(\.theme) private var theme
    var size: CGFloat

    var body: some View {
        RoundedRectangle(cornerRadius: size * 0.26, style: .continuous)
            .fill(LinearGradient(colors: [theme.traits.logoTop, theme.traits.logoBottom], startPoint: .top, endPoint: .bottom))
            .overlay {
                LogoMark()
                    .stroke(.white, style: StrokeStyle(lineWidth: size * 0.115, lineCap: .round, lineJoin: .round))
                    .padding(size * 0.2)
            }
            .frame(width: size, height: size)
    }
}
