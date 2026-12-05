import SwiftUI

/// The stage paper of each style: dots, ruled lines, lab tiles, soft glows,
/// blueprint grid or riso halftone.
struct StageBackground: View {
    @Environment(\.theme) private var theme

    var body: some View {
        let c = theme.palette.stageColors
        let base = theme.isGlass ? (c.last ?? .clear).opacity(theme.dark ? 0.3 : 0.35) : (c.last ?? .clear)
        Canvas { ctx, size in
            let all = CGRect(origin: .zero, size: size)
            switch theme.style {
            case .hop:
                ctx.fill(Path(all), with: .color(base))
                dots(ctx, size, step: 22, radius: 1.5, color: c[0])
            case .courier:
                ctx.fill(Path(all), with: .color(base))
                var y: CGFloat = 27
                while y < size.height {
                    ctx.fill(Path(CGRect(x: 0, y: y, width: size.width, height: 1)), with: .color(c[1]))
                    y += 28
                }
            case .chamber:
                ctx.fill(Path(all), with: .color(base))
                grid(ctx, size, step: 48, color: c[0])
            case .glide:
                let bg = Gradient(colors: [c[4], c[5]])
                ctx.fill(Path(all), with: .linearGradient(bg, startPoint: CGPoint(x: size.width * 0.33, y: 0),
                                                         endPoint: CGPoint(x: size.width * 0.67, y: size.height)))
                glow(ctx, center: CGPoint(x: size.width * 0.8, y: size.height * 0.1), size: size, color: c[0])
                glow(ctx, center: CGPoint(x: size.width * 0.1, y: size.height * 0.9), size: size, color: c[2])
            case .draft:
                ctx.fill(Path(all), with: .color(base))
                grid(ctx, size, step: 12, color: c[4])
                grid(ctx, size, step: 60, color: c[0])
            case .riso:
                ctx.fill(Path(all), with: .color(base))
                glow(ctx, center: CGPoint(x: size.width * 0.75, y: size.height * 0.25), size: size, color: c[2], reach: 0.4)
                glow(ctx, center: CGPoint(x: size.width * 0.2, y: size.height * 0.75), size: size, color: c[4], reach: 0.4)
                dots(ctx, size, step: 5, radius: 0.9, color: c[0])
            }
        }
    }

    /// One dot per `step`, drawn as a single tile repeated over the stage:
    /// Riso's 5-point halftone would otherwise be tens of thousands of paths.
    private func dots(_ ctx: GraphicsContext, _ size: CGSize, step: CGFloat, radius: CGFloat, color: Color) {
        let tile = Image(size: CGSize(width: step, height: step)) { t in
            t.fill(Path(ellipseIn: CGRect(x: step / 2 - radius, y: step / 2 - radius, width: radius * 2, height: radius * 2)),
                   with: .color(color))
        }
        ctx.fill(Path(CGRect(origin: .zero, size: size)),
                 with: .tiledImage(tile, origin: .zero, sourceRect: CGRect(x: 0, y: 0, width: 1, height: 1), scale: 1))
    }

    private func grid(_ ctx: GraphicsContext, _ size: CGSize, step: CGFloat, color: Color) {
        var path = Path()
        var x: CGFloat = 0
        while x < size.width {
            path.addRect(CGRect(x: x, y: 0, width: 1, height: size.height))
            x += step
        }
        var y: CGFloat = 0
        while y < size.height {
            path.addRect(CGRect(x: 0, y: y, width: size.width, height: 1))
            y += step
        }
        ctx.fill(path, with: .color(color))
    }

    private func glow(_ ctx: GraphicsContext, center: CGPoint, size: CGSize, color: Color, reach: CGFloat = 0.6) {
        let r = max(size.width, size.height) * reach
        let g = Gradient(colors: [color, color.opacity(0)])
        ctx.fill(Path(CGRect(origin: .zero, size: size)),
                 with: .radialGradient(g, center: center, startRadius: 0, endRadius: r))
    }
}

/// The 6-point band under the title bar: each style's signature.
struct StyleStrip: View {
    @Environment(\.theme) private var theme

    var body: some View {
        let c = theme.palette.stripColors
        Canvas { ctx, size in
            let h = size.height
            switch theme.style {
            case .hop:
                bands(ctx, size, [(c[0], 26), (c[1], 4)])
            case .courier:
                // Airmail: slanted red, paper, blue, paper.
                ctx.clip(to: Path(CGRect(origin: .zero, size: size)))
                let seq: [(Color, CGFloat)] = [(c[0], 12), (c[1], 10), (c[2], 12), (c[3], 10)]
                var x: CGFloat = -h
                var i = 0
                while x < size.width + h {
                    let (col, w) = seq[i % seq.count]
                    var p = Path()
                    p.move(to: CGPoint(x: x, y: h))
                    p.addLine(to: CGPoint(x: x + h, y: 0))
                    p.addLine(to: CGPoint(x: x + h + w, y: 0))
                    p.addLine(to: CGPoint(x: x + w, y: h))
                    ctx.fill(p, with: .color(col))
                    x += w
                    i += 1
                }
            case .chamber:
                ctx.fill(Path(CGRect(x: 0, y: 0, width: size.width / 2, height: h)), with: .color(c[0]))
                ctx.fill(Path(CGRect(x: size.width / 2, y: 0, width: size.width / 2, height: h)), with: .color(c[1]))
            case .glide:
                ctx.fill(Path(CGRect(origin: .zero, size: size)),
                         with: .linearGradient(Gradient(colors: c), startPoint: .zero, endPoint: CGPoint(x: size.width, y: 0)))
            case .draft:
                // Ruler ticks on paper.
                ctx.fill(Path(CGRect(origin: .zero, size: size)), with: .color(c.last ?? .clear))
                var x: CGFloat = 0
                while x < size.width {
                    ctx.fill(Path(CGRect(x: x, y: 0, width: 1, height: h)), with: .color(c[0]))
                    x += 12
                }
            case .riso:
                bands(ctx, size, [(c[0], 40), (c[1], 40), (c[2], 40)])
            }
        }
        .frame(height: 6)
    }

    private func bands(_ ctx: GraphicsContext, _ size: CGSize, _ seq: [(Color, CGFloat)]) {
        var x: CGFloat = 0
        var i = 0
        while x < size.width {
            let (col, w) = seq[i % seq.count]
            ctx.fill(Path(CGRect(x: x, y: 0, width: w, height: size.height)), with: .color(col))
            x += w
            i += 1
        }
    }
}
