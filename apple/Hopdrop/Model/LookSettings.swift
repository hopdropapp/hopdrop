import Observation
import SwiftUI

/// Style, light/dark and material, kept across launches.
@Observable
final class LookSettings {
    var style: ThemeStyle {
        didSet { defaults.set(style.rawValue, forKey: "look.style") }
    }
    var appearance: AppearanceChoice {
        didSet { defaults.set(appearance.rawValue, forKey: "look.appearance") }
    }
    var material: SurfaceMaterial {
        didSet { defaults.set(material.rawValue, forKey: "look.material") }
    }

    private let defaults: UserDefaults

    init(defaults: UserDefaults = .standard) {
        self.defaults = defaults
        style = defaults.string(forKey: "look.style").flatMap(ThemeStyle.init(rawValue:)) ?? .hop
        appearance = defaults.string(forKey: "look.appearance").flatMap(AppearanceChoice.init(rawValue:)) ?? .auto
        // Glass is the default on macOS 26 and later, which is every Mac Hopdrop runs on.
        material = defaults.string(forKey: "look.material").flatMap(SurfaceMaterial.init(rawValue:)) ?? .glass
    }

    /// The color scheme to force, or nil to follow the system.
    var colorScheme: ColorScheme? {
        switch appearance {
        case .auto: nil
        case .light: .light
        case .dark: .dark
        }
    }

    func theme(systemDark: Bool, reduceTransparency: Bool) -> Theme {
        let dark = appearance == .dark || (appearance == .auto && systemDark)
        return Theme(style: style, dark: dark, material: reduceTransparency ? .solid : material)
    }
}
