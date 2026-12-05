import Foundation

/// One row of the ⌘K list.
struct CommandResult: Identifiable {
    enum Kind: String { case code = "CODE", send = "SEND", act = "DO" }

    var id: Int
    var label: String
    var detail: String
    var kind: Kind
    var run: () -> Void
}

extension Store {
    /// What the search field offers for the current query: codes, devices to
    /// send to, and actions.
    var commandResults: [CommandResult] {
        let raw = query.trimmingCharacters(in: .whitespaces)
        let q = raw.lowercased()
        let words = q.split(whereSeparator: { " -·.".contains($0) })
        var pool: [(String, String, CommandResult.Kind, () -> Void)] = []

        if words.count == 3 && words.allSatisfy({ $0.allSatisfy(\.isLetter) }) {
            pool.append(("Receive with “\(words.joined(separator: " "))”", "Looks the sender up on the DHT", .code, { [weak self] in
                guard let self else { return }
                if demo { startIncoming() } else { open(.me); meTab = 0; rxInput = raw }
            }))
        }
        if q.hasPrefix("hd1:") || q.contains("hopdropapp.github.io/t#") || q.hasPrefix("hopdrop://t/") {
            pool.append((q.hasPrefix("hd1:") ? "Use this manual code" : "Open this invite link", "Opens Receive with it filled in", .code, { [weak self] in
                guard let self else { return }
                open(.me)
                meTab = 0
                rxInput = raw
            }))
        }
        for id in ringIDs {
            guard let d = devices[id] else { continue }
            if q.isEmpty || d.name.lowercased().contains(q) {
                pool.append(("\(verb) pocket to \(d.name)", d.kind + (d.reach == .offline ? " · offline" : ""), .send, { [weak self] in
                    self?.send(to: id)
                }))
            }
        }

        let dark = look.appearance == .dark
        var actions: [(String, String, String, () -> Void)] = [
            ("Invite someone far away", "Pickup code, QR or link", "code invite far qr link 取件码 二维码", { [weak self] in self?.open(.invite); self?.invTab = 0 }),
            ("Receive with a code or link", "Words, invite link or hd1 code", "receive code 接收 取件码", { [weak self] in self?.open(.me); self?.meTab = 0 }),
            ("Show my QR code", "Let someone scan this Mac", "qr 二维码 scan", { [weak self] in self?.open(.me); self?.meTab = 1 }),
            ("Manual code exchange", "No relay, no DHT", "manual exchange 手动 交换", { [weak self] in self?.open(.invite); self?.invTab = 2 }),
            ("Write text to \(verbLower)", "Arrives as copyable text", "text note message 文本 文字 消息", { [weak self] in self?.closeCommand(); self?.openText() }),
            ("Paste from clipboard", "⌘V", "paste clipboard 粘贴 剪贴板", { [weak self] in self?.closeCommand(); self?.paste() }),
            ("Add files", "Choose files or folders", "files add open 文件 添加", { [weak self] in self?.closeCommand(); self?.chooseFiles() }),
            ("Open history", "Everything sent and received", "history log 历史 记录", { [weak self] in self?.open(.history) }),
            ("Flip to settings", "Network, congestion control, language", "settings 设置 brutal bbr cubic network relay vpn upnp language 语言",
             { [weak self] in self?.closeCommand(); self?.flipped = true }),
            (dark ? "Switch to light" : "Switch to dark", "Appearance", "dark light mode appearance 深色 浅色 暗色 外观 模式",
             { [weak self] in self?.closeCommand(); self?.look.appearance = dark ? .light : .dark }),
        ]
        for style in ThemeStyle.allCases {
            actions.append(("Style: \(style.traits.name)", style.traits.tagline, "theme style world 主题 风格 \(style.rawValue)",
                            { [weak self] in self?.closeCommand(); self?.look.style = style }))
        }
        if !shelf.isEmpty {
            let n = shelf.count
            actions.append(("Clear shelf", "\(n) \(n == 1 ? "batch" : "batches") · History keeps them", "clear shelf delete remove 清空 删除",
                            { [weak self] in self?.closeCommand(); self?.confirm = .shelfAll(count: n) }))
        }
        for b in shelf {
            actions.append(("Use \(b.name)", "From the shelf" + (b.sentTo.isEmpty ? "" : " · sent to \(b.sentTo.count)"),
                            "shelf batch pocket 口袋 \(b.name)", { [weak self] in self?.closeCommand(); self?.activate(b) }))
        }
        for a in actions where q.isEmpty || (a.0 + " " + a.2).lowercased().contains(q) {
            pool.append((a.0, a.1, .act, a.3))
        }

        if q.isEmpty {
            // A few devices first, then actions to fill the list.
            let targets = Array(pool.filter { $0.2 != .act }.prefix(4))
            pool = targets + Array(pool.filter { $0.2 == .act }.prefix(7 - targets.count))
        }
        return pool.prefix(7).enumerated().map { i, r in
            CommandResult(id: i, label: r.0, detail: r.1, kind: r.2, run: r.3)
        }
    }

    func closeCommand() {
        cmdOpen = false
        query = ""
    }

    func runCommand(at index: Int? = nil) {
        let results = commandResults
        let i = min(index ?? cmdIndex, results.count - 1)
        guard i >= 0 else { return }
        let r = results[i]
        closeCommand()
        r.run()
    }

    func moveCommand(_ delta: Int) {
        let n = commandResults.count
        guard n > 0 else { return }
        cmdIndex = max(0, min(n - 1, cmdIndex + delta))
    }
}
