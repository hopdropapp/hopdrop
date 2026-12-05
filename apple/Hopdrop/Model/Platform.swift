import AppKit
import CoreImage.CIFilterBuiltins
import UniformTypeIdentifiers

/// Count, size and kinds of a set of files and folders.
struct FileStats {
    var count = 0
    var bytes: Int64 = 0
    /// Up to three distinct extensions, uppercased, padded with "".
    var exts: [String] = []
    /// "4 files" or the folder's name.
    var name = ""

    init(_ urls: [URL]) {
        var kinds: [String] = []
        let fm = FileManager.default
        for url in urls {
            var isDir: ObjCBool = false
            guard fm.fileExists(atPath: url.path(percentEncoded: false), isDirectory: &isDir) else { continue }
            if isDir.boolValue {
                let walker = fm.enumerator(at: url, includingPropertiesForKeys: [.fileSizeKey, .isRegularFileKey],
                                           options: [.skipsHiddenFiles])
                while let f = walker?.nextObject() as? URL {
                    let v = try? f.resourceValues(forKeys: [.fileSizeKey, .isRegularFileKey])
                    guard v?.isRegularFile == true else { continue }
                    count += 1
                    bytes += Int64(v?.fileSize ?? 0)
                    kinds.append(f.pathExtension)
                }
            } else {
                count += 1
                bytes += Int64((try? url.resourceValues(forKeys: [.fileSizeKey]).fileSize) ?? 0)
                kinds.append(url.pathExtension)
            }
        }
        exts = kinds.map { $0.isEmpty ? "FILE" : String($0.uppercased().prefix(4)) }.uniqued()
        exts = Array(exts.prefix(3)) + Array(repeating: "", count: max(0, 3 - exts.count))
        if urls.count == 1, let only = urls.first {
            name = only.lastPathComponent
        } else {
            name = String(localized: "\(count) files")
        }
    }
}

/// What ⌘V found on the clipboard.
enum Clip {
    case files([URL])
    case image(URL)
    case text(String)
    case nothing
}

/// Panels, the clipboard, Finder and the browser.
enum Platform {
    static func chooseFiles(_ done: @escaping ([URL]) -> Void) {
        let panel = NSOpenPanel()
        panel.canChooseFiles = true
        panel.canChooseDirectories = true
        panel.allowsMultipleSelection = true
        panel.prompt = String(localized: "Add to Pocket")
        panel.message = String(localized: "Choose files or folders to send")
        panel.begin { response in
            guard response == .OK else { return }
            done(panel.urls)
        }
    }

    static func chooseFolder(_ done: @escaping (SavedFolder) -> Void) {
        let panel = NSOpenPanel()
        panel.canChooseFiles = false
        panel.canChooseDirectories = true
        panel.canCreateDirectories = true
        panel.allowsMultipleSelection = false
        panel.prompt = String(localized: "Choose", comment: "Open panel button that picks the receive folder")
        panel.message = String(localized: "Choose where received files go")
        panel.begin { response in
            guard response == .OK, let url = panel.url else { return }
            let bookmark = try? url.bookmarkData(options: .withSecurityScope, includingResourceValuesForKeys: nil, relativeTo: nil)
            done(SavedFolder(path: url.path(percentEncoded: false), bookmark: bookmark))
        }
    }

    static func readPasteboard() -> Clip {
        let pb = NSPasteboard.general
        if let urls = pb.readObjects(forClasses: [NSURL.self], options: [.urlReadingFileURLsOnly: true]) as? [URL],
           !urls.isEmpty {
            return .files(urls)
        }
        if let image = NSImage(pasteboard: pb), let tiff = image.tiffRepresentation,
           let png = NSBitmapImageRep(data: tiff)?.representation(using: .png, properties: [:]) {
            let url = URL.temporaryDirectory.appending(path: String(localized: "Pasted image \(Date.now.formatted(.iso8601.time(includingFractionalSeconds: false))).png", comment: "File name of an image pasted from the clipboard; the time follows")
                .replacingOccurrences(of: ":", with: "."))
            if (try? png.write(to: url)) != nil { return .image(url) }
        }
        if let s = pb.string(forType: .string)?.trimmingCharacters(in: .whitespacesAndNewlines), !s.isEmpty {
            return .text(s)
        }
        return .nothing
    }

    @discardableResult
    static func open(_ urls: [URL]) -> Bool {
        let existing = urls.filter { FileManager.default.fileExists(atPath: $0.path(percentEncoded: false)) }
        guard !existing.isEmpty else { return false }
        existing.forEach { NSWorkspace.shared.open($0) }
        return true
    }

    @discardableResult
    static func reveal(_ urls: [URL]) -> Bool {
        let existing = urls.filter { FileManager.default.fileExists(atPath: $0.path(percentEncoded: false)) }
        guard !existing.isEmpty else { return false }
        NSWorkspace.shared.activateFileViewerSelecting(existing)
        return true
    }

    static func browse(_ link: String) {
        if let url = URL(string: link) { NSWorkspace.shared.open(url) }
    }

    /// A QR code for `text`, with crisp modules at any size.
    /// Quits and opens again once this copy has gone, so the new one gets
    /// the network ports and the language picked in the meantime.
    static func relaunch() {
        let wait = Process()
        wait.executableURL = URL(filePath: "/bin/sh")
        wait.arguments = ["-c", "while /bin/kill -0 \"$1\" 2>/dev/null; do /bin/sleep 0.1; done; /usr/bin/open \"$0\"",
                          Bundle.main.bundleURL.path(percentEncoded: false), String(ProcessInfo.processInfo.processIdentifier)]
        do {
            try wait.run()
        } catch {
            return
        }
        NSApp.terminate(nil)
    }

    static func qrCode(_ text: String) -> NSImage? {
        let filter = CIFilter.qrCodeGenerator()
        filter.message = Data(text.utf8)
        filter.correctionLevel = "M"
        guard let output = filter.outputImage?.transformed(by: CGAffineTransform(scaleX: 10, y: 10)) else { return nil }
        let rep = NSCIImageRep(ciImage: output)
        let image = NSImage(size: rep.size)
        image.addRepresentation(rep)
        return image
    }
}
