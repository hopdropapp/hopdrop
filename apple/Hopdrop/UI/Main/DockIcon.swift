import AppKit
import SwiftUI

/// Redraws the Dock icon in the current style's logo colors.
enum DockIcon {
    private static var cache: [String: NSImage] = [:]
    private static var pending: Task<Void, Never>?

    /// Sets the icon for `theme`. A new icon is drawn only once the style has
    /// stopped changing, so it never holds up the switch itself.
    static func update(for theme: Theme) {
        let key = "\(theme.style.rawValue)-\(theme.dark)"
        pending?.cancel()
        if let image = cache[key] {
            NSApplication.shared.applicationIconImage = image
            return
        }
        pending = Task { @MainActor in
            try? await Task.sleep(for: .milliseconds(900))
            guard !Task.isCancelled else { return }
            let renderer = ImageRenderer(content: IconArtwork().environment(\.theme, theme))
            // 512 points at 1x covers the largest Dock icon on Retina.
            renderer.scale = 0.5
            guard let image = renderer.nsImage else { return }
            cache[key] = image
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
