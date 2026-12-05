import SwiftUI

/// The six looks Hopdrop ships with. Each has a light and a dark palette.
enum ThemeStyle: String, CaseIterable, Identifiable {
    case hop, courier, chamber, glide, draft, riso
    var id: String { rawValue }
}

/// Light, dark, or whatever the system uses.
enum AppearanceChoice: String, CaseIterable, Identifiable {
    case auto, light, dark
    var id: String { rawValue }
    var label: String {
        switch self {
        case .auto: String(localized: "Auto", comment: "Appearance: follow macOS")
        case .light: String(localized: "Light", comment: "Appearance")
        case .dark: String(localized: "Dark", comment: "Appearance")
        }
    }
}

/// Opaque surfaces, or Liquid Glass in every style.
enum SurfaceMaterial: String, CaseIterable, Identifiable {
    case solid, glass
    var id: String { rawValue }
    var label: String {
        switch self {
        case .solid: String(localized: "Solid", comment: "Material: opaque surfaces")
        case .glass: String(localized: "Glass", comment: "Material: see-through surfaces")
        }
    }
}

/// The small mark a style uses for things in flight.
enum Glyph {
    case ball, envelope, orb, plane, mark, heart
}

enum BubbleShape {
    case circle
    case rounded(CGFloat)
    /// Riso's hand-cut blob.
    case blob
}

/// A border: width, dash pattern and color. Width 0 means no border.
struct Stroke {
    var width: CGFloat
    var dash: [CGFloat]
    var color: Color

    static let none = Stroke(width: 0, dash: [], color: .clear)
    var style: StrokeStyle { StrokeStyle(lineWidth: width, dash: dash) }
}

/// A CSS-style box shadow. Blur 0 gives the hard sticker shadows.
struct Shadow {
    var x: CGFloat
    var y: CGFloat
    var blur: CGFloat
    var spread: CGFloat
    var color: Color
    var inset: Bool
}

/// Things that stay the same between a style's light and dark palette.
struct StyleTraits {
    var name: String
    var tagline: String
    /// Sending, in the style's words: "Toss" as in "Toss your pocket to Sam".
    var verb: String
    /// "Tossing", the label on a card while something is on its way.
    var verbing: String
    var nearLabel: String
    var farLabel: String
    var glyph: Glyph
    var uppercase: Bool
    var ringWidth: CGFloat
    var ringDash: [CGFloat]
    var bubbleShape: BubbleShape
    var radius: CGFloat
    var controlRadius: CGFloat
    var tilt: Double
    var arcWidth: CGFloat
    var arcDash: [CGFloat]
    var logoTop: Color
    var logoBottom: Color
}

struct Palette {
    var desk, win, text, muted, line, card, field: Color
    var accent, onAccent, ink, soft, softText, track: Color
    var c1, c2, c2Text, ring, bub, bubIcon, arc, pkt, pktStroke, labelBg: Color
    var okBg, okFg, warnBg, warnFg: Color
    var menubar: Color
    var bubBorder: Stroke
    var bubFarBorder: Stroke?
    var cardBorder: Stroke
    var btnBorder: Stroke
    var bubShadow: [Shadow]
    var cardShadow: [Shadow]
    var btnShadow: [Shadow]
    /// Colors of the stage pattern, in the order the design lists them; the last is the base.
    var stageColors: [Color]
    var stripColors: [Color]
}

/// Everything a view needs to draw in the current style.
struct Theme {
    var style: ThemeStyle
    var dark: Bool
    var material: SurfaceMaterial
    var traits: StyleTraits
    var palette: Palette

    init(style: ThemeStyle, dark: Bool, material: SurfaceMaterial = .solid) {
        self.style = style
        self.dark = dark
        self.material = material
        traits = style.traits
        palette = style.palette(dark: dark)
    }

    var isGlass: Bool { material == .glass }

    /// The display font of the style. System families stand in for the
    /// design's typefaces: rounded, serif, mono and so on.
    func display(_ size: CGFloat) -> Font {
        let size = traits.uppercase ? size * 0.88 : size
        switch style {
        case .hop: return .system(size: size, weight: .semibold, design: .rounded)
        case .courier: return .system(size: size, weight: .bold, design: .serif)
        case .chamber: return .system(size: size, weight: .bold, design: .default).width(.expanded)
        case .glide: return .system(size: size, weight: .heavy, design: .rounded)
        case .draft: return .system(size: size, weight: .semibold, design: .monospaced)
        case .riso: return .system(size: size, weight: .black, design: .default)
        }
    }

    func title(_ s: String) -> String { traits.uppercase ? s.uppercased() : s }
}

private struct ThemeKey: EnvironmentKey {
    static let defaultValue = Theme(style: .hop, dark: false)
}

extension EnvironmentValues {
    var theme: Theme {
        get { self[ThemeKey.self] }
        set { self[ThemeKey.self] = newValue }
    }
}

extension Color {
    init(hex: UInt32) {
        self.init(
            .sRGB,
            red: Double((hex >> 16) & 0xFF) / 255,
            green: Double((hex >> 8) & 0xFF) / 255,
            blue: Double(hex & 0xFF) / 255
        )
    }

    init(r: Double, g: Double, b: Double, a: Double) {
        self.init(.sRGB, red: r / 255, green: g / 255, blue: b / 255, opacity: a)
    }
}
