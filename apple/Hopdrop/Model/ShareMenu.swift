import AppKit

/// "Hopdrop" in the Share menu: the share extension in Contents/PlugIns.
/// macOS adds it switched off, and only System Settings can switch it on:
/// a sandboxed app can't elect extensions itself.
enum ShareMenu {
    /// The extension's name in the Share menu, its CFBundleDisplayName.
    private static let title = "Hopdrop"

    /// Whether the Share menu shows Hopdrop for a file. sharingServices(forItems:)
    /// is deprecated, but its replacement, the picker's standard menu item,
    /// no longer lists the services, so this is the only way to tell.
    static var isOn: Bool {
        let probe = URL(fileURLWithPath: NSTemporaryDirectory(), isDirectory: true)
        return NSSharingService.sharingServices(forItems: [probe]).contains { $0.title == title }
    }

    /// Opens System Settings at the list of Share menu extensions.
    static func openSettings() {
        if let url = URL(string: "x-apple.systempreferences:com.apple.ExtensionsPreferences?extensionPointIdentifier=com.apple.share-services") {
            NSWorkspace.shared.open(url)
        }
    }
}
