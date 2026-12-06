import AppKit
import UniformTypeIdentifiers

/// "Hopdrop" in the Share menu. It has nothing to show: it opens what was
/// shared in Hopdrop, which puts it in the pocket, ready to send.
final class ShareViewController: NSViewController {
    override func loadView() {
        view = NSView(frame: .zero)
    }

    override func viewDidLoad() {
        super.viewDidLoad()
        let providers = (extensionContext?.inputItems as? [NSExtensionItem] ?? []).flatMap { $0.attachments ?? [] }
        Self.fileURLs(in: providers) { urls in
            Task { @MainActor in self.open(urls) }
        }
    }

    private func open(_ urls: [URL]) {
        guard !urls.isEmpty else { return finish() }
        // This extension lives in Hopdrop.app/Contents/PlugIns.
        let app = Bundle.main.bundleURL
            .deletingLastPathComponent().deletingLastPathComponent().deletingLastPathComponent()
        NSWorkspace.shared.open(urls, withApplicationAt: app, configuration: NSWorkspace.OpenConfiguration()) { _, error in
            if let error { NSLog("Hopdrop share: %@", error.localizedDescription) }
            Task { @MainActor in self.finish() }
        }
    }

    private func finish() {
        extensionContext?.completeRequest(returningItems: nil)
    }

    /// The file URLs the providers hold. Their callbacks come on other queues,
    /// so this stays off the main actor.
    private nonisolated static func fileURLs(in providers: [NSItemProvider], then done: @escaping @Sendable ([URL]) -> Void) {
        let type = UTType.fileURL.identifier
        let found = Found()
        let group = DispatchGroup()
        for provider in providers where provider.hasItemConformingToTypeIdentifier(type) {
            group.enter()
            provider.loadItem(forTypeIdentifier: type) { item, _ in
                if let url = item as? URL {
                    found.add(url)
                } else if let data = item as? Data, let url = URL(dataRepresentation: data, relativeTo: nil) {
                    found.add(url)
                }
                group.leave()
            }
        }
        group.notify(queue: .global()) { done(found.urls) }
    }
}

/// The files the providers handed over, collected from their queues.
private final class Found: @unchecked Sendable {
    private let lock = NSLock()
    private var list: [URL] = []

    var urls: [URL] { lock.withLock { list } }

    func add(_ url: URL) {
        lock.withLock { list.append(url) }
    }
}
