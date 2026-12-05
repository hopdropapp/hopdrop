import HopdropCore
import SwiftUI

/// A plain window for exercising the core end to end. The designed main
/// window replaces it once it is wired to the same model.
struct DevShellView: View {
    @Environment(AppModel.self) private var model

    var body: some View {
        List {
            Section {
                LabeledContent("This Mac", value: model.deviceName)
                LabeledContent("Status") { StatusText(status: model.status) }
                LabeledContent("Receive into", value: model.receiveFolder.path(percentEncoded: false))
            }

            if !model.offers.isEmpty {
                Section("Incoming") {
                    ForEach(model.offers, id: \.transferId) { OfferRow(offer: $0) }
                }
            }

            Section("Nearby") {
                if model.peers.isEmpty {
                    Text("Looking for devices on this network…").foregroundStyle(.secondary)
                }
                ForEach(model.peers, id: \.id) { PeerRow(peer: $0) }
            }

            if !model.transfers.isEmpty {
                Section("Transfers") {
                    ForEach(model.transfers) { TransferRow(transfer: $0) }
                }
            }

            if !model.receivedTexts.isEmpty {
                Section("Received text") {
                    ForEach(model.receivedTexts) { item in
                        HStack(alignment: .top) {
                            VStack(alignment: .leading, spacing: 2) {
                                Text(item.text).textSelection(.enabled)
                                Text("from \(item.from)").font(.caption).foregroundStyle(.secondary)
                            }
                            Spacer()
                            Button("Copy") {
                                NSPasteboard.general.clearContents()
                                NSPasteboard.general.setString(item.text, forType: .string)
                            }
                        }
                    }
                }
            }
        }
    }
}

private struct StatusText: View {
    let status: AppModel.Status

    var body: some View {
        switch status {
        case .starting: Text("Starting…")
        case .running(let id): Text("Online · \(id.prefix(10))…").monospaced()
        case .failed(let message): Text(message).foregroundStyle(.red)
        }
    }
}

private struct PeerRow: View {
    @Environment(AppModel.self) private var model
    let peer: Peer
    @State private var text = ""
    @State private var picking = false
    @State private var targeted = false

    var body: some View {
        VStack(alignment: .leading, spacing: 8) {
            HStack {
                Image(systemName: peer.kind.symbol).frame(width: 22)
                Text(peer.name).fontWeight(.medium)
                Spacer()
                Button("Send Files…") { picking = true }
            }
            HStack {
                TextField("Text to send", text: $text)
                    .textFieldStyle(.roundedBorder)
                    .onSubmit(sendText)
                Button("Send Text", action: sendText).disabled(text.isEmpty)
            }
        }
        .padding(.vertical, 4)
        .padding(.horizontal, 6)
        .background(targeted ? Color.accentColor.opacity(0.15) : .clear, in: .rect(cornerRadius: 8))
        .dropDestination(for: URL.self) { urls, _ in
            model.send(files: urls, to: peer, scoped: false)
            return true
        } isTargeted: { targeted = $0 }
        .fileImporter(isPresented: $picking, allowedContentTypes: [.item, .folder], allowsMultipleSelection: true) { result in
            if case .success(let urls) = result {
                model.send(files: urls, to: peer, scoped: true)
            }
        }
    }

    private func sendText() {
        model.send(text: text, to: peer)
        text = ""
    }
}

private struct OfferRow: View {
    @Environment(AppModel.self) private var model
    let offer: IncomingOffer

    var body: some View {
        HStack(alignment: .top) {
            VStack(alignment: .leading, spacing: 2) {
                Text("\(offer.from.name) wants to send").fontWeight(.medium)
                Text(summary).font(.callout).foregroundStyle(.secondary)
            }
            Spacer()
            Button("Decline") { model.answer(offer, accept: false) }
            Button("Accept") { model.answer(offer, accept: true) }.keyboardShortcut(.defaultAction)
        }
    }

    private var summary: String {
        var parts: [String] = []
        if !offer.files.isEmpty {
            let size = ByteCountFormatter.string(fromByteCount: Int64(offer.totalBytes), countStyle: .file)
            parts.append("\(offer.files.count) file\(offer.files.count == 1 ? "" : "s"), \(size)")
        }
        if !offer.texts.isEmpty {
            parts.append("\(offer.texts.count) text\(offer.texts.count == 1 ? "" : "s")")
        }
        return parts.joined(separator: " · ")
    }
}

private struct TransferRow: View {
    @Environment(AppModel.self) private var model
    let transfer: AppModel.Transfer

    var body: some View {
        HStack {
            Image(systemName: transfer.direction == .outgoing ? "arrow.up.right" : "arrow.down.left")
                .frame(width: 22)
            VStack(alignment: .leading, spacing: 4) {
                Text(transfer.direction == .outgoing ? "To \(transfer.peerName)" : "From \(transfer.peerName)")
                ProgressView(value: transfer.fraction)
                Text(detail).font(.caption).foregroundStyle(.secondary)
            }
            if transfer.outcome == nil {
                Button("Cancel") { model.cancel(transfer) }
            }
        }
    }

    private var detail: String {
        let done = ByteCountFormatter.string(fromByteCount: Int64(transfer.done), countStyle: .file)
        let total = ByteCountFormatter.string(fromByteCount: Int64(transfer.total), countStyle: .file)
        switch transfer.outcome {
        case nil: return "\(done) of \(total) · \(transfer.route.label)"
        case .completed: return "Done · \(total)"
        case .declined: return "Declined"
        case .cancelled: return "Cancelled"
        case .failed(let message): return "Failed: \(message)"
        }
    }
}

extension DeviceKind {
    var symbol: String {
        switch self {
        case .mac: "laptopcomputer"
        case .iphone, .androidPhone: "iphone"
        case .ipad, .androidTablet: "ipad"
        case .windowsPc, .linux: "desktopcomputer"
        case .unknown: "questionmark.circle"
        }
    }
}

extension Route {
    var label: String {
        switch self {
        case .lan: "Local network"
        case .direct: "Direct"
        case .relay: "Relay"
        case .unknown: "Connecting"
        }
    }
}
