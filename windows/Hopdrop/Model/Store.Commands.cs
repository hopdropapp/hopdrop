using Hopdrop.Theming;

namespace Hopdrop.Model;

/// <summary>The Ctrl+K search: codes, devices to send to, and actions.</summary>
public sealed partial class Store
{
    public List<CommandResult> CommandResults
    {
        get
        {
            var raw = Query.Trim();
            var q = raw.ToLowerInvariant();
            var words = q.Split([' ', '-', '·', '.'], StringSplitOptions.RemoveEmptyEntries);
            var pool = new List<(string Label, string Detail, string Kind, Action Run)>();

            if (words.Length == 3 && words.All(w => w.All(char.IsLetter)))
            {
                pool.Add((L.F("Receive with “%@”", string.Join(' ', words)), "Looks the sender up on the DHT", "CODE", () =>
                {
                    if (Demo) StartIncoming();
                    else { Open(Lane.Me); MeTab = 0; RxInput = raw; }
                }));
            }
            if (q.StartsWith("hd1:") || q.Contains("hopdropapp.github.io/t#") || q.StartsWith("hopdrop://t/"))
            {
                pool.Add((q.StartsWith("hd1:") ? L.T("Use this manual code") : L.T("Open this invite link"), L.T("Opens Receive with it filled in"), "CODE", () =>
                {
                    Open(Lane.Me);
                    MeTab = 0;
                    RxInput = raw;
                }));
            }
            foreach (var id in RingIds)
            {
                if (!Devices.TryGetValue(id, out var d)) continue;
                if (q.Length == 0 || d.Name.ToLowerInvariant().Contains(q))
                    pool.Add((L.F("%@ pocket to %@", Verb, d.Name), (d.Reach == Reach.Offline ? L.F("%@ · offline", d.Kind) : d.Kind), "SEND", () => Send(id)));
            }

            var dark = Theme.Dark;
            var actions = new List<(string Label, string Detail, string Keys, Action Run)>
            {
                (L.T("Invite someone far away"), L.T("Pickup code, QR or link"), "code invite far qr link 取件码 二维码", () => { Open(Lane.Invite); InvTab = 0; }),
                (L.T("Receive with a code or link"), L.T("Words, invite link or hd1 code"), "receive code 接收 取件码", () => { Open(Lane.Me); MeTab = 0; }),
                (L.T("Show my QR code"), L.T("Let someone scan this PC"), "qr 二维码 scan", () => { Open(Lane.Me); MeTab = 1; }),
                (L.T("Manual code exchange"), L.T("No relay, no DHT"), "manual exchange 手动 交换", () => { Open(Lane.Invite); InvTab = 2; }),
                (L.F("Write text to %@", VerbLower), L.T("Arrives as copyable text"), "text note message 文本 文字 消息", () => { CloseCommand(); OpenText(); }),
                (L.T("Paste from clipboard"), "Ctrl+V", "paste clipboard 粘贴 剪贴板", () => { CloseCommand(); Paste(); }),
                (L.T("Add files"), L.T("Choose files or folders"), "files add open 文件 添加", () => { CloseCommand(); ChooseFiles(); }),
                (L.T("Open history"), L.T("Everything sent and received"), "history log 历史 记录", () => Open(Lane.History)),
                (L.T("Flip to settings"), L.T("Network, congestion control, language"), "settings 设置 brutal bbr cubic network relay vpn upnp language 语言",
                    () => { CloseCommand(); Flipped = true; }),
                (dark ? L.T("Switch to light") : L.T("Switch to dark"), L.T("Appearance"), "dark light mode appearance 深色 浅色 暗色 外观 模式",
                    () => { CloseCommand(); SetLook(appearance: dark ? AppearanceChoice.Light : AppearanceChoice.Dark); }),
            };
            foreach (var style in Enum.GetValues<ThemeStyle>())
            {
                var t = new Theme(style, dark);
                actions.Add((L.F("Style: %@", t.Name), t.Tagline, $"theme style world 主题 风格 {style.ToString().ToLowerInvariant()}",
                    () => { CloseCommand(); SetLook(style: style); }));
            }
            if (Shelf.Count > 0)
            {
                var n = Shelf.Count;
                actions.Add((L.T("Clear shelf"), L.F("%lld batches · History keeps them", n), "clear shelf delete remove 清空 删除",
                    () => { CloseCommand(); Confirm = new Confirmation.ShelfAll(n); }));
            }
            foreach (var b in Shelf)
            {
                actions.Add((L.F("Use %@", b.Name), b.SentTo.Count == 0 ? L.T("From the shelf") : L.F("From the shelf · sent to %lld", b.SentTo.Count),
                    $"shelf batch pocket 口袋 {b.Name}", () => { CloseCommand(); Activate(b); }));
            }
            foreach (var a in actions)
                if (q.Length == 0 || (a.Label + " " + a.Keys).ToLowerInvariant().Contains(q))
                    pool.Add((a.Label, a.Detail, "DO", a.Run));

            if (q.Length == 0)
            {
                // A few devices first, then actions to fill the list.
                var targets = pool.Where(p => p.Kind != "DO").Take(4).ToList();
                pool = targets.Concat(pool.Where(p => p.Kind == "DO").Take(7 - targets.Count)).ToList();
            }
            return pool.Take(7).Select((r, i) => new CommandResult(i, r.Label, r.Detail, r.Kind, r.Run)).ToList();
        }
    }

    public void CloseCommand()
    {
        CmdOpen = false;
        Query = "";
    }

    public void RunCommand(int? index = null)
    {
        var results = CommandResults;
        var i = Math.Min(index ?? CmdIndex, results.Count - 1);
        if (i < 0) return;
        var r = results[i];
        CloseCommand();
        r.Run();
    }

    public void MoveCommand(int delta)
    {
        var n = CommandResults.Count;
        if (n == 0) return;
        CmdIndex = Math.Max(0, Math.Min(n - 1, CmdIndex + delta));
    }
}
