import AppKit
import SwiftUI

/// Redraws the Dock icon in the current style's logo colors.
enum DockIcon {
    /// The last style drawn, so switching back and forth doesn't re-render.
    private static var drawn: String?

    static func update(for theme: Theme) {
        let key = "\(theme.style.rawValue)-\(theme.dark)"
        guard key != drawn else { return }
        drawn = key
        let renderer = ImageRenderer(content: IconArtwork().environment(\.theme, theme))
        renderer.scale = 1
        if let image = renderer.nsImage {
            NSApplication.shared.applicationIconImage = image
        }
    }
}

/// The logo tile on macOS's 1024-point icon grid: an 824-point body with
/// room around it for the shadow.
private struct IconArtwork: View {
    var body: some View {
        LogoTile(size: 824)
            .shadow(color: .black.opacity(0.3), radius: 14, y: 10)
            .frame(width: 1024, height: 1024)
    }
}
