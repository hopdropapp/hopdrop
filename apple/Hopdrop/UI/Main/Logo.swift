import SwiftUI

/// The Hopdrop mark: a lowercase "h" whose right leg drops into an arrow.
///
/// Drawn in the design's 100 × 100 icon space, where the tile spans 4…96,
/// so the mark lines up with the tile when both fill the same frame.
nonisolated struct LogoMark: Shape {
    func path(in rect: CGRect) -> Path {
        let k = rect.width / 92
        func p(_ x: CGFloat, _ y: CGFloat) -> CGPoint {
            CGPoint(x: rect.minX + (x - 4) * k, y: rect.minY + (y - 4) * k)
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

/// The app mark on its gradient tile, in the style's logo colors.
struct LogoTile: View {
    @Environment(\.theme) private var theme
    var size: CGFloat

    var body: some View {
        let k = size / 92
        RoundedRectangle(cornerRadius: 24 * k, style: .continuous)
            .fill(LinearGradient(colors: [theme.traits.logoTop, theme.traits.logoBottom], startPoint: .top, endPoint: .bottom))
            .overlay {
                LogoMark().stroke(.white, style: StrokeStyle(lineWidth: 11 * k, lineCap: .round, lineJoin: .round))
            }
            .frame(width: size, height: size)
    }
}
