using System.Text.Json;
using System.Text.Json.Nodes;

namespace WhileYouWereOut.Bots;

/// <summary>
/// The bot window: three test players on the live server, with buttons. Only works on the PC running the server, and the
/// server only lets key-signed-in accounts be driven this way. Their keys are kept in bots.json next to this, so they're the
/// same three players every time.
/// </summary>
static class Program
{
    [STAThread]
    static void Main(string[] args)
    {
        // For the server tests: one bot, no window, following the account named. Runs until its input closes.
        // WhileYouWereOut.Bots.exe --headless http://localhost:5180 <leader id> <leader name>
        // With "invited" on the end, it waits to be asked into a crew, outside the lot after that, if there is one.
        if (args.Length is >= 4 and <= 6 && args[0] == "--headless")
        {
            var key = Convert.ToBase64String(System.Security.Cryptography.RandomNumberGenerator.GetBytes(32)).TrimEnd('=').Replace('+', '-').Replace('/', '_');
            var bot = new Bot("[bot] Test", key, ["lock_picks"], 3.5f, args[1], line => { Console.WriteLine(line); Console.Out.Flush(); })
                { Leader = long.Parse(args[2]), LeaderName = args[3], Home = args.Length == 6 ? int.Parse(args[5]) : null };
            Task.Run(async () => { await bot.Start(); if (args.Length == 4) await bot.CrewUp(); await bot.ArmUp(); }).Wait();
            Console.In.ReadToEnd();
            bot.Stop();
            return;
        }
        ApplicationConfiguration.Initialize();
        Application.Run(new Window());
    }
}

sealed class Window : Form
{
    static readonly (string name, string[] kit, float behind, (string home, string job, string van) clothes)[] Crew =
    [
        ("[bot] Ash", ["lock_picks", "wire_cutters", "brick"], 3.5f, ("male_punk+mohawk_green", "male_burglar_red", "van_skin_statik")), // everybody has a crowbar anyway
        ("[bot] Bea", ["saw", "doorstop", "gas_mask"], 5f, ("female_aerobics", "female_burglar_purple", "van_skin_party_lion")),
        ("[bot] Cy", ["sledgehammer", "welding_torch", "drugged_steak", "plank"], 6.5f, ("male_pizza_guy", "male_burglar_camo", "van_skin_undertone")),
    ];

    readonly List<Bot> _bots = [];
    readonly List<CheckBox> _picked = [];
    readonly List<Label> _status = [];
    readonly ComboBox _leader = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 260 };
    readonly TextBox _log = new() { Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Vertical, Dock = DockStyle.Fill, Font = new Font("Consolas", 9) };
    readonly string _server;
    List<(long id, string name, int? lot)> _people = [];

    public Window()
    {
        Text = "While You Were Out: test bots";
        (Width, Height) = (900, 640);
        _server = Environment.GetEnvironmentVariable("WYWO_BOTS_SERVER") ?? $"http://localhost:{Port()}"; // cloud.ps1 says where, once the server's on a rented machine
        var keys = Keys();
        foreach (var (name, kit, behind, clothes) in Crew) _bots.Add(new Bot(name, keys[name], kit, behind, _server, Log) { Clothes = clothes });

        var top = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, Padding = new Padding(8) };
        top.Controls.Add(new Label { Text = "Follow:", AutoSize = true, Padding = new Padding(0, 6, 0, 0) });
        top.Controls.Add(_leader);
        top.Controls.Add(Button("Refresh players", async () => await LoadPeople()));
        _leader.SelectedIndexChanged += (_, _) => Pick();

        var who = new TableLayoutPanel { Dock = DockStyle.Top, AutoSize = true, ColumnCount = 3, Padding = new Padding(8, 0, 8, 0) };
        foreach (var bot in _bots)
        {
            var box = new CheckBox { Text = bot.Name, Checked = true, AutoSize = true };
            var status = new Label { Text = bot.Status, AutoSize = true, Padding = new Padding(0, 4, 0, 0) };
            _picked.Add(box);
            _status.Add(status);
            who.Controls.Add(box);
            who.Controls.Add(new Label { Text = string.Join(", ", bot.Kit), AutoSize = true, ForeColor = Color.Gray, Padding = new Padding(0, 4, 12, 0) });
            who.Controls.Add(status);
        }

        var buttons = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, Padding = new Padding(8) };
        void Row(string title, params Control[] controls)
        {
            buttons.Controls.Add(new Label { Text = title, AutoSize = true, Font = new Font(Font, FontStyle.Bold), Padding = new Padding(0, 8, 0, 0) });
            buttons.SetFlowBreak(buttons.Controls[^1], false);
            foreach (var c in controls) buttons.Controls.Add(c);
            buttons.SetFlowBreak(buttons.Controls[^1], true);
        }
        Row("Get going:",
            Button("Sign in", () => Each(b => b.Start())),
            Button("Crew up with them", () => Each(b => b.CrewUp())),
            Button("Arm up", () => Each(b => b.ArmUp())),
            Button("All three at once", () => Each(async b => { await b.Start(); await b.CrewUp(); await b.ArmUp(); })),
            Button("Leave the crew", () => Each(b => b.LeaveCrew())),
            Button("Sign off", () => Each(b => { b.Stop(); return Task.CompletedTask; })));
        Row("Orders:",
            Button("Follow", () => Tell(Order.Follow)),
            Button("Stay put", () => Tell(Order.Stay)),
            Button("Freeze inside (get caught)", () => Tell(Order.Freeze)),
            Button("Pull the plug (bail test)", () => Tell(Order.Unplugged)),
            Button("Plug back in", () => Tell(Order.Follow)),
            Button("Get out now", () => Each(b => { b.LeaveNow(); return Task.CompletedTask; })));
        Row("Habits:",
            Toggle("Say yes to invites", true, on => ForEach(b => b.SayYes = on)),
            Toggle("Join your robberies", true, on => ForEach(b => b.JoinRobberies = on)),
            Toggle("Grab loot near them", true, on => ForEach(b => b.GrabLoot = on)));

        var split = new Panel { Dock = DockStyle.Fill, Padding = new Padding(8) };
        split.Controls.Add(_log);
        Controls.Add(split);
        Controls.Add(buttons);
        Controls.Add(who);
        Controls.Add(top);

        var timer = new System.Windows.Forms.Timer { Interval = 500 };
        timer.Tick += (_, _) => { for (int i = 0; i < _bots.Count; i++) _status[i].Text = _bots[i].Status; };
        timer.Start();
        Shown += async (_, _) => await LoadPeople();
        FormClosing += (_, _) => ForEach(b => b.Stop());
    }

    Button Button(string text, Action act) => Button(text, () => { act(); return Task.CompletedTask; });

    Button Button(string text, Func<Task> act)
    {
        var button = new Button { Text = text, AutoSize = true, Padding = new Padding(4, 2, 4, 2) };
        button.Click += async (_, _) =>
        {
            try { await act(); }
            catch (Exception e) { Log(e.Message); }
        };
        return button;
    }

    static CheckBox Toggle(string text, bool on, Action<bool> changed)
    {
        var box = new CheckBox { Text = text, Checked = on, AutoSize = true, Padding = new Padding(0, 4, 8, 0) };
        box.CheckedChanged += (_, _) => changed(box.Checked);
        return box;
    }

    IEnumerable<Bot> Picked() => _bots.Where((_, i) => _picked[i].Checked);
    void ForEach(Action<Bot> act) { foreach (var bot in Picked()) act(bot); }
    void Tell(Order order) => ForEach(b => b.Order = order);

    async Task Each(Func<Bot, Task> act)
    {
        foreach (var bot in Picked())
        {
            try { await act(bot); }
            catch (Exception e) { Log($"{bot.Name}: {e.Message}"); }
        }
    }

    void Pick()
    {
        if (_leader.SelectedIndex < 0 || _leader.SelectedIndex >= _people.Count) return;
        var (id, name, lot) = _people[_leader.SelectedIndex];
        foreach (var bot in _bots) (bot.Leader, bot.LeaderName, bot.Home) = (id, name, lot);
    }

    /// <summary>Everybody signed in now who isn't one of ours, from the admin window's list.</summary>
    async Task LoadPeople()
    {
        try
        {
            using var http = new HttpClient();
            using var ask = new HttpRequestMessage(HttpMethod.Get, _server + "/admin/accounts");
            ask.Headers.Add("X-WYWO-Admin", "1");
            var list = JsonDocument.Parse(await (await http.SendAsync(ask)).Content.ReadAsStringAsync()).RootElement.GetProperty("people");
            _people = list.EnumerateArray().Where(p => p.GetProperty("on").GetBoolean() && !p.GetProperty("name").GetString()!.StartsWith("[bot]"))
                .Select(p => (p.GetProperty("id").GetInt64(), p.GetProperty("name").GetString()!, LotOf(p))).ToList();
            _leader.Items.Clear();
            foreach (var (id, name, _) in _people) _leader.Items.Add($"{name} (#{id})");
            if (_people.Count > 0) _leader.SelectedIndex = 0;
            Log(_people.Count == 0 ? "Nobody's signed in to follow. Get in the game, then Refresh players." : $"{_people.Count} signed in.");
        }
        catch (Exception e) { Log($"Can't reach the server at {_server}: {e.Message}"); }
    }

    /// <summary>Where they live. Null if they've no house, or the server's from before it said.</summary>
    static int? LotOf(JsonElement person) => person.TryGetProperty("lot", out var lot) && lot.ValueKind == JsonValueKind.Number ? lot.GetInt32() : null;

    void Log(string line)
    {
        if (InvokeRequired) { BeginInvoke(() => Log(line)); return; }
        _log.AppendText($"{DateTime.Now:HH:mm:ss}  {line}{Environment.NewLine}");
    }

    /// <summary>The port the server listens on, from its own settings, as run.ps1 reads it.</summary>
    static int Port()
    {
        string file = Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "Server", "server.json");
        try
        {
            if (File.Exists(file) && JsonNode.Parse(File.ReadAllText(file))?["listen"]?.GetValue<string>() is { } listen && Uri.TryCreate(listen.Replace("*", "localhost").Replace("+", "localhost"), UriKind.Absolute, out var uri))
                return uri.Port;
        }
        catch (JsonException) { }
        return 5180;
    }

    /// <summary>The bots' sign-in keys, made once and kept, so they stay the same players.</summary>
    static Dictionary<string, string> Keys()
    {
        string file = Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "bots.json");
        var keys = File.Exists(file) ? JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(file)) ?? [] : [];
        foreach (var (name, _, _, _) in Crew)
            if (!keys.ContainsKey(name))
                keys[name] = Convert.ToBase64String(System.Security.Cryptography.RandomNumberGenerator.GetBytes(32)).TrimEnd('=').Replace('+', '-').Replace('/', '_');
        File.WriteAllText(file, JsonSerializer.Serialize(keys, new JsonSerializerOptions { WriteIndented = true }));
        return keys;
    }
}
