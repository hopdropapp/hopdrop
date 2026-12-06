using Hopdrop.UI;

namespace Hopdrop.Model;

/// <summary>
/// The design's scenario: a handful of devices, one transfer under way, and
/// events from the prototype bar (a knock, two NATs, a crowded network).
/// </summary>
public sealed partial class Store
{
    private static Device Dev(string id, string name, DeviceIcon icon, Ring ring, double angle, string kind, Reach reach,
        bool paired = false, bool ls = false, string? owner = null) =>
        new() { Id = id, Name = name, Icon = icon, Ring = ring, Angle = angle, Kind = kind, Reach = reach, Paired = paired, LocalSend = ls, Owner = owner };

    public static readonly Device[] DemoDevices =
    [
        Dev("iphone", "My iPhone", DeviceIcon.Phone, Ring.Near, -145, "iPhone", Reach.Lan, paired: true),
        Dev("pixel", "Pixel 9", DeviceIcon.Phone, Ring.Near, -35, "Android", Reach.Lan),
        Dev("desk", "MacBook Pro", DeviceIcon.Laptop, Ring.Near, 35, "macOS", Reach.Lan),
        Dev("tab", "Galaxy Tab", DeviceIcon.Tablet, Ring.Near, 145, "LocalSend", Reach.Lan, ls: true),
        Dev("mini", "Studio Mac mini", DeviceIcon.Mini, Ring.Far, -70, "Office", Reach.Direct, paired: true),
        Dev("homepc", "Home PC", DeviceIcon.Desktop, Ring.Far, -10, "Behind 2 NATs", Reach.Relay, paired: true),
        Dev("ipad", "Old iPad", DeviceIcon.Tablet, Ring.Far, 190, "Seen 3 days ago", Reach.Offline, paired: true),
        Dev("sam", "Sam’s ThinkPad", DeviceIcon.Laptop, Ring.Far, 75, "Paired by code", Reach.Direct, paired: true),
        Dev("lina", "Lina’s MacBook Air", DeviceIcon.Laptop, Ring.Far, 140, "Via code", Reach.Direct, paired: true, owner: "Lina"),
    ];

    public static readonly Device[] CrowdDevices = MakeCrowd();

    private static Device[] MakeCrowd()
    {
        Device N(string id, string name, DeviceIcon icon, string kind, bool ls = false, bool recent = false) =>
            new() { Id = id, Name = name, Icon = icon, Ring = Ring.Near, Kind = kind, Reach = Reach.Lan, LocalSend = ls, Stranger = !recent, Recent = recent };
        Device Lina(string id, string name, DeviceIcon icon) =>
            new() { Id = id, Name = name, Icon = icon, Ring = Ring.Far, Kind = "Via code", Reach = Reach.Direct, Paired = true, Owner = "Lina" };
        return
        [
            N("ana", "Ana’s MacBook Air", DeviceIcon.Laptop, "Mac", recent: true),
            N("kenji", "Kenji’s Pixel 8", DeviceIcon.Phone, "Android", recent: true),
            Lina("lina2", "Lina’s iPhone", DeviceIcon.Phone), Lina("lina3", "Lina’s iPad mini", DeviceIcon.Tablet), Lina("lina4", "Lina’s MacBook Air", DeviceIcon.Laptop),
            N("x1", "Reception iMac", DeviceIcon.Desktop, "Mac"), N("x2", "Meeting room iPad", DeviceIcon.Tablet, "iPad"),
            N("x3", "DEV-LINUX-04", DeviceIcon.Desktop, "LocalSend", ls: true), N("x4", "Jordan’s Galaxy S24", DeviceIcon.Phone, "LocalSend", ls: true),
            N("x5", "Priya’s iPhone", DeviceIcon.Phone, "iPhone"), N("x6", "HR-LAPTOP-2", DeviceIcon.Laptop, "Windows"),
            N("x7", "Tom’s MacBook Pro", DeviceIcon.Laptop, "Mac"), N("x8", "Design iPad Pro", DeviceIcon.Tablet, "iPad"),
            N("x9", "QA Pixel 7", DeviceIcon.Phone, "Android"), N("x10", "Marco’s Surface", DeviceIcon.Laptop, "Windows"),
            N("x11", "FRONT-DESK-PC", DeviceIcon.Desktop, "LocalSend", ls: true), N("x12", "Lab Mac Studio", DeviceIcon.Mini, "Mac"),
            N("x13", "Mia’s iPhone 15", DeviceIcon.Phone, "iPhone"), N("x14", "build-server", DeviceIcon.Desktop, "LocalSend", ls: true),
            N("x15", "Chen’s ThinkPad", DeviceIcon.Laptop, "Windows"), N("x16", "Wei’s Xiaomi 14", DeviceIcon.Phone, "LocalSend", ls: true),
            new() { Id = "oldmac", Name = "MacBook (2019)", Icon = DeviceIcon.Laptop, Ring = Ring.Far, Kind = "Seen 2 weeks ago", Reach = Reach.Offline, Paired = true },
            new() { Id = "oldpx", Name = "Pixel 4a", Icon = DeviceIcon.Phone, Ring = Ring.Near, Kind = "Seen last month", Reach = Reach.Offline, Paired = true },
        ];
    }

    private static readonly (string Name, int Files, long Bytes, string[] Exts)[] DemoBundles =
    [
        ("Launch kit", 3, 1_400_000_000, ["MOV", "PSD", "DOC"]),
        ("Trip photos", 48, 620_000_000, ["JPG", "HEIC", "MOV"]),
        ("Signed contract", 3, 6_000_000, ["PDF", "JPG", "JPG"]),
    ];

    private int _demoBundle = 1;

    public void SeedDemo()
    {
        Devices = DemoDevices.ToDictionary(d => d.Id);
        RingIds = ["iphone", "pixel", "desk", "tab", "mini", "homepc", "ipad"];
        Pins.Clear();
        Sam = SamState.None;
        LinaPaired = false;
        Knock = null;
        Lane = Lane.Log;
        Pocket = new Batch { Id = "b0", Name = "Launch kit", Files = 3, Bytes = 1_400_000_000, Exts = ["MOV", "PSD", "DOC"] };
        var assets = new Batch { Id = "pa", Name = "Project Assets", Files = 212, Bytes = 3_200_000_000, Exts = ["AI", "PNG", "ZIP"], SentTo = ["mini"] };
        Shelf = [assets];
        Flights = [new Flight { Id = "t1", DeviceId = "mini", Outgoing = true, Title = "Project Assets", Meta = "212 files · 3.2 GB", Batch = assets, Progress = 38, Reach = Reach.Direct }];
        DetailId = "t1";
        var now = DateTime.Now;
        _history =
        [
            new() { Id = "h1", Outgoing = true, Title = "Holiday.zip", DeviceName = "My iPhone", Detail = "1.1 GB", How = L.T("LAN"), Date = now.AddMinutes(-2) },
            new() { Id = "h2", IsText = true, Title = "“Door code is 4417”", Text = "Door code is 4417", DeviceName = "Pixel 9", Detail = L.T("text"), How = L.T("LAN"), Date = now.AddHours(-1) },
            new() { Id = "h3", Title = "Scan 0412.pdf", DeviceName = "Home PC", Detail = "3 MB", Folder = "Downloads", How = "Relay → Direct", Date = now.AddDays(-1) },
            new() { Id = "h4", Outgoing = true, Title = "Signed contract", DeviceName = "MacBook Pro", Detail = "6 MB", How = L.T("LAN"), Date = now.AddDays(-1) },
            new() { Id = "h5", Title = "3 photos", DeviceName = "Pixel 9", Detail = "14 MB", Folder = "Desktop", How = L.T("LAN"), Date = now.AddDays(-4) },
            new() { Id = "h6", Outgoing = true, IsText = true, Title = "“meet at gate B12”", Text = "meet at gate B12", DeviceName = "My iPhone", Detail = L.T("text"), How = L.T("Direct"), Date = now.AddDays(-4) },
            new() { Id = "h7", Title = "Invoice-Nov.pdf", DeviceName = "Galaxy Tab", Detail = "1 MB", Folder = "Documents", How = "LocalSend", Date = now.AddDays(-7) },
        ];
        StartTicking();
    }

    /// <summary>Advances the simulated transfers every 0.4 s while any is flowing.</summary>
    public void StartTicking()
    {
        if (!Demo) return;
        if (_tickTimer is null)
        {
            _tickTimer = _ui.CreateTimer();
            _tickTimer.Interval = TimeSpan.FromMilliseconds(400);
            _tickTimer.IsRepeating = true;
            _tickTimer.Tick += (_, _) =>
            {
                if (!Demo || !Tick()) _tickTimer.Stop();
                Touch();
            };
        }
        if (!_tickTimer.IsRunning) _tickTimer.Start();
    }

    /// <summary>One step of the simulation. Returns false when nothing is left to move.</summary>
    private bool Tick()
    {
        if (!Flights.Any(f => !f.Done && !f.Paused)) return Flights.Any(f => !f.Done);
        string? message = null;
        foreach (var t in Flights)
        {
            if (t.Done || t.Paused) continue;
            t.Ticks++;
            if (t.Asking > 0)
            {
                if (t.Asking == 1) message = $"{NameOf(t.DeviceId)} accepted";
                t.Asking--;
                continue;
            }
            if (t.Reach == Reach.Relay && t.Ticks > 12)
            {
                t.Reach = Reach.Direct;
                message = $"Hole punched. {NameOf(t.DeviceId)} is now direct";
            }
            var step = t.Reach == Reach.Lan ? 5 : t.Reach == Reach.Direct ? 2.2 : 0.7;
            t.Progress = Math.Min(100, t.Progress + step);
            if (t.Progress >= 100)
            {
                t.Done = true;
                message = t.Outgoing ? L.F("%@ landed on %@", t.Title, NameOf(t.DeviceId)) : L.F("%@ arrived from %@", t.Title, NameOf(t.DeviceId));
                Sound.Play(t.Outgoing ? Cue.Land : Cue.Received);
                Record(t);
            }
        }
        if (message is not null) Say(message);
        return true;
    }

    // ---- prototype events ----

    /// <summary>Lina knocks, wanting to send two things.</summary>
    public void StartIncoming()
    {
        QuickOpen = false;
        CmdOpen = false;
        Query = "";
        Flipped = false;
        if (Knock is not null) { Lane = Lane.Incoming; return; }
        if (Flights.Any(f => f.DeviceId == "lina" && !f.Done)) return;
        Knock = new Knock
        {
            Id = "lina", DeviceName = "Lina’s MacBook Air", Owner = "Lina", Icon = DeviceIcon.Laptop,
            Items = [new("Wedding Photos", "1,204 files · 18.6 GB"), new("Edit notes.txt", "4 KB")],
            Summary = "2 items · first time · direct P2P", SafetyNumber = "482 913",
        };
        Sound.Play(Cue.Knock);
        KeepVisitor = true;
        Lane = Lane.Incoming;
    }

    /// <summary>Sends to the PC behind two NATs: starts on the relay, then punches through.</summary>
    public void SendAcrossNats()
    {
        if (Pocket is null)
        {
            var (name, files, bytes, exts) = DemoBundles[_demoBundle++ % DemoBundles.Length];
            Activate(new Batch { Id = NextKey("b"), Name = name, Files = files, Bytes = bytes, Exts = [.. exts] });
        }
        Send("homepc");
    }

    public void ToggleCrowd()
    {
        Crowded = !Crowded;
        if (Crowded) foreach (var d in CrowdDevices) Devices[d.Id] = d;
        else
        {
            foreach (var d in CrowdDevices) Devices.Remove(d.Id);
            foreach (var d in DemoDevices) Devices[d.Id] = d;
        }
        Lane = Lane.Log;
        CrowdFilter = null;
        CrowdQuery = "";
    }

    public void ResetDemo()
    {
        _tickTimer?.Stop();
        Crowded = false;
        Toast = null;
        Confirm = null;
        Flipped = false;
        SeedDemo();
    }

    // ---- a crowded ring ----

    /// <summary>All the ids that exist on the orbit or in the list.</summary>
    public List<string> EveryoneIds =>
        RingIds.Concat(Crowded && Demo ? CrowdDevices.Select(d => d.Id) : Devices.Keys).Distinct().Where(Devices.ContainsKey).ToList();

    /// <summary>
    /// Picks who sits on the ring: busy and pinned devices first, then your
    /// own, then recent ones. Strangers only sit if pinned or busy.
    /// </summary>
    public CrowdLayout Layout()
    {
        var o = new CrowdLayout();
        var ids = EveryoneIds;
        var live = ids.Where(id => Devices[id].Reach != Reach.Offline).ToList();
        o.Offline = ids.Where(id => Devices[id].Reach == Reach.Offline).ToList();
        bool Busy(string id) => LastFlight(id) is { Done: false };
        bool Pinned(string id) => Pins.Contains(id);

        var owners = new Dictionary<string, List<string>>();
        foreach (var id in live)
            if (Devices[id].Owner is { } ow && !Busy(id) && !Pinned(id))
                (owners.TryGetValue(ow, out var l) ? l : owners[ow] = []).Add(id);

        var units = new List<(List<string> Ids, string? Group, Ring Ring)>();
        foreach (var id in live)
        {
            if (Devices[id].Owner is { } ow && owners.TryGetValue(ow, out var list) && list.Count > 1 && list.Contains(id)) continue;
            units.Add(([id], null, Devices[id].Ring));
        }
        foreach (var (ow, list) in owners.OrderBy(kv => kv.Key))
            if (list.Count > 1) units.Add((list, ow, list.All(id => Devices[id].Ring == Ring.Far) ? Ring.Far : Ring.Near));

        int Score((List<string> Ids, string? Group, Ring Ring) u) => u.Ids.Max(id =>
        {
            var d = Devices[id];
            return (Busy(id) ? 1000 : 0) + (Pinned(id) ? 500 : 0) + (d.Paired ? 200 : 0) + (d.Recent || LastFlight(id) is not null ? 100 : 0);
        });
        bool Seatable((List<string> Ids, string? Group, Ring Ring) u) =>
            u.Ids.Any(id => !Devices[id].Stranger || Pinned(id) || LastFlight(id) is not null);
        List<(List<string> Ids, string? Group, Ring Ring)> Pick(Ring ring, int cap) =>
            units.Where(u => u.Ring == ring && Seatable(u)).OrderByDescending(Score).Take(cap)
                .OrderBy(u => ids.IndexOf(u.Ids[0])).ToList();

        var near = Pick(Ring.Near, 4);
        var far = Pick(Ring.Far, 6);
        var seated = near.Concat(far).SelectMany(u => u.Ids).ToHashSet();
        void Place(List<(List<string> Ids, string? Group, Ring Ring)> list, Ring ring, double[] angles)
        {
            for (int i = 0; i < list.Count; i++)
            {
                var u = list[i];
                var a = angles[i % angles.Length];
                if (u.Group is { } g) o.Groups.Add(new CrowdLayout.Group(g, u.Ids, ring, a));
                else o.Seated.Add(Devices[u.Ids[0]] with { Ring = ring, Angle = a });
            }
        }
        Place(near, Ring.Near, CrowdLayout.NearSlots);
        Place(far, Ring.Far, CrowdLayout.FarSlots);
        o.Rest = live.Where(id => !seated.Contains(id)).ToList();
        return o;
    }

    /// <summary>Sections of the All devices list.</summary>
    public List<(string Title, List<string> Ids)> CrowdSections()
    {
        var q = CrowdQuery.Trim().ToLowerInvariant();
        var all = EveryoneIds;
        bool Match(string id)
        {
            var d = Devices[id];
            if (q.Length > 0 && !d.Name.ToLowerInvariant().Contains(q)) return false;
            return CrowdFilter switch
            {
                null => true,
                "off" => d.Reach == Reach.Offline,
                var f => d.Owner == f[6..],
            };
        }
        bool On(string id) => Devices[id].Reach != Reach.Offline;
        var sections = new List<(string, List<string>)>
        {
            (L.T("Pinned"), all.Where(Pins.Contains).ToList()),
            (L.T("Paired"), all.Where(id => !Pins.Contains(id) && Devices[id].Paired && On(id)).ToList()),
            (L.T("Recent"), all.Where(id => !Pins.Contains(id) && !Devices[id].Paired && !Devices[id].Stranger && On(id)).ToList()),
            (L.T("Nearby"), all.Where(id => !Pins.Contains(id) && Devices[id].Stranger && On(id)).ToList()),
            (L.T("Offline"), all.Where(id => !Pins.Contains(id) && !On(id)).ToList()),
        };
        return sections.Select(s => (s.Item1, s.Item2.Where(Match).ToList())).Where(s => s.Item2.Count > 0).ToList();
    }
}
