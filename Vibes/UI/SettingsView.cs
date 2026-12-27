using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;

namespace Vibes.UI;

public record Setting(string Text, Control View);

public record Section(string Title, int Column, params Setting[] Rows);

public class SettingsView : DockPanel
{
	private static AppConfig Cfg => AppConfig.Instance;

	private readonly (string Name, Func<Section[]> Build)[] _pages;
	private readonly StackPanel _tabs = new() { Orientation = Orientation.Horizontal, Spacing = 2 };
	private readonly ContentControl _body = new();
	private readonly TextBox _search;
	private readonly MainWindow _window;
	private int _page;

	public SettingsView(MainWindow window, string? page) {
		_window = window;
		_pages = [
			("Twitch", Twitch), ("Spotify", Spotify), ("Requests", Requests), ("Limits", Limits),
			("Commands", Commands), ("Responses", Responses), ("Blocked", Blocked),
			("Queue page", QueuePage), ("App", AppPage),
		];

		for (var i = 0; i < _pages.Length; i++) {
			var n = i;
			_tabs.Children.Add(Ui.Button(_pages[i].Name, () => Show(n), "sub"));
		}
		_search = Ui.Input("Search settings", "", _ => Render(), "Search");
		_search.Width = 140;

		var bar = new Border {
			Padding = new Thickness(14, 7), BorderBrush = Ui.Line, BorderThickness = new Thickness(0, 0, 0, 1),
			Child = Ui.Columns("*,Auto", new ScrollViewer {
				Content = _tabs, VerticalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled,
				HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Hidden,
				Margin = new Thickness(0, 0, 10, 0),
			}, _search),
		};
		SetDock(bar, Dock.Top);
		Children.Add(bar);
		Children.Add(_body);
		Show(Math.Max(0, Array.FindIndex(_pages, p => p.Name == page)));
	}

	public string PageName => _pages[_page].Name;

	private void Show(int page) {
		_page = page;
		if (string.IsNullOrEmpty(_search.Text)) Render();
		else _search.Text = "";
	}

	private void Render() {
		var q = _search.Text?.Trim() ?? "";
		for (var i = 0; i < _tabs.Children.Count; i++)
			_tabs.Children[i].Classes.Set("on", q == "" && i == _page);

		var sections = q == ""
			? _pages[_page].Build()
			: _pages.SelectMany(p => p.Build())
				.Select(s => s with {
					Rows = s.Rows.Where(r => r.Text.Contains(q, StringComparison.OrdinalIgnoreCase)
					                      || s.Title.Contains(q, StringComparison.OrdinalIgnoreCase)).ToArray(),
				})
				.Where(s => s.Rows.Length > 0).ToArray();

		Control content = sections.Length == 0 ? Ui.Text("No matches", "dim") : Layout(sections);
		content.VerticalAlignment = VerticalAlignment.Top;
		_body.Content = Ui.Scroll(content);
	}

	private static Control Layout(Section[] sections) {
		StackPanel left = Ui.Stack(22), right = Ui.Stack(22), full = Ui.Stack(22);
		foreach (var s in sections) {
			var group = new StackPanel();
			if (s.Title != "") {
				var title = Ui.Text(s.Title, "h");
				title.Margin = new Thickness(0, 0, 0, 7);
				var head = Ui.Ruled(title, 0);
				head.Margin = new Thickness(0, 0, 0, 4);
				group.Children.Add(head);
			}
			foreach (var r in s.Rows) group.Children.Add(r.View);
			(s.Column switch { 0 => left, 1 => right, _ => full }).Children.Add(group);
		}
		var columns = left.Children.Count + right.Children.Count > 0;
		if (!columns) return full;
		if (full.Children.Count == 0) return new TwoColumns(left, right);
		return Ui.Stack(26, new TwoColumns(left, right), full);
	}

	private static Setting Row(string label, string tip, params Control[] controls) {
		var name = Ui.Row(7, Ui.Text(label, "label"));
		if (tip != "") name.Children.Add(Ui.Help(tip));
		var right = Ui.Row(10, controls);
		right.HorizontalAlignment = HorizontalAlignment.Right;
		var grid = Ui.Columns("*,Auto", name, right);
		grid.MinHeight = 38;
		return new Setting($"{label} {tip}", grid);
	}

	private static void Save() => ConfigSaver.Queue();

	private static Setting Toggle(string label, bool value, Action<bool> set, string tip = "") =>
		Row(label, tip, Ui.Switch(label, value, v => { set(v); Save(); }));

	private static Setting Number(string label, Func<int> get, Action<int> set, string tip = "", int min = 0, int max = 1_000_000) =>
		Row(label, tip, Ui.Number(label, get, v => { set(v); Save(); }, min, max));

	private static Setting Text(string label, string value, Action<string> set, string tip = "", string placeholder = "", bool secret = false) {
		var box = Ui.Input(label, value, v => { set(v.Trim()); Save(); }, placeholder, secret);
		box.Width = 190;
		return Row(label, tip, box);
	}

	private static Setting Select(string label, string[] options, int selected, Action<int> set, string tip = "") {
		var box = Ui.Select(label, options, selected, v => { set(v); Save(); });
		box.Width = 190;
		return Row(label, tip, box);
	}

	private Section[] Twitch() {
		var twitch = TwitchService.Instance;
		var status = Ui.Text("", "dim");
		var again  = Ui.AsyncButton("Sign in again", async () => {
			await twitch.AuthorizeAsync();
			await BotHost.ConnectTwitchAsync();
		});
		var connect = Ui.AsyncButton("Connect", async () => {
			if (!twitch.IsAuthorized || twitch.AuthFailed) await twitch.AuthorizeAsync();
			await BotHost.ConnectTwitchAsync();
		});
		var botStatus = Ui.Text("", "dim");
		var botButton = new Button();
		void RefreshBot() {
			botStatus.Text = !twitch.IsBotAuthorized ? "Not signed in"
				: twitch.BotAuthFailed ? "Sign-in expired"
				: twitch.IsBotConnected ? "Connected" : "Signed in";
			botButton.Content = twitch.IsBotAuthorized ? "Sign in again" : "Connect";
		}
		void Refresh(string? s) => Dispatcher.UIThread.Post(() => {
			status.Text = twitch.AuthFailed ? "Sign-in expired"
				: twitch.IsConnected ? "Connected"
				: s == null || s.StartsWith("Bot") ? "Disconnected" : s;
			connect.Content = twitch.AuthFailed ? "Sign in again" : twitch.IsConnected ? "Reconnect" : "Connect";
			again.IsVisible = twitch.IsAuthorized && !twitch.AuthFailed;
			RefreshBot();
		});
		var connection = Row("Connection", "", status, connect, again);
		connection.View.WhileShown(() => { twitch.StatusChanged += Refresh; Refresh(null); }, () => twitch.StatusChanged -= Refresh);

		botButton.Click += async (_, _) => {
			botButton.IsEnabled = false;
			try {
				await twitch.AuthorizeBotAsync();
				await twitch.ApplyBotToggleAsync();
			}
			catch (Exception ex) { AppLogger.Instance.Error($"Bot sign-in failed: {ex.Message}"); }
			botButton.IsEnabled = true;
			RefreshBot();
		};
		RefreshBot();
		var botName  = Text("Username", Cfg.BotAccountName, v => Cfg.BotAccountName = v);
		var botLogin = Row("Connection", "", botStatus, botButton);
		void ShowBot() => botName.View.IsVisible = botLogin.View.IsVisible = Cfg.UseBotAccount;
		ShowBot();

		return [
			new("Account", 0, connection,
				Text("Channel", Cfg.TwitchChannel, v => Cfg.TwitchChannel = v, placeholder: "Twitch username"),
				Toggle("Connect on start", Cfg.TwAutoConnect, v => Cfg.TwAutoConnect = v)),
			new("Chat", 0,
				Toggle("Reply in chat", Cfg.AnnounceInChat, v => Cfg.AnnounceInChat = v,
					"Turn off to take requests without posting anything in chat."),
				Toggle("Hide songs when offline", Cfg.HideWhenOffline, v => { Cfg.HideWhenOffline = v; CloudflareService.Instance.SchedulePush(); },
					"While you're not live, !song and the queue page won't show what you're playing.")),
			new("Bot account", 1,
				Toggle("Use a bot account", Cfg.UseBotAccount, v => {
					Cfg.UseBotAccount = v;
					ShowBot();
					_window.RefreshStatus();
					_ = ApplyBot();
				}, "Replies come from a second Twitch account instead of your own."),
				botName, botLogin),
		];
	}

	private static async Task ApplyBot() {
		try { await TwitchService.Instance.ApplyBotToggleAsync(); }
		catch (Exception ex) { AppLogger.Instance.Error($"Bot connect failed: {ex.Message}"); }
	}

	private Section[] Spotify() {
		var spotify = SpotifyService.Instance;
		var status  = Ui.Text("", "dim");
		var connect = new Button();
		void Refresh(string? s) => Dispatcher.UIThread.Post(() => {
			status.Text = s ?? (spotify.IsAuthorized ? "Connected" : "Disconnected");
			connect.Content = spotify.IsAuthorized ? "Reconnect" : "Connect";
		});
		connect.Click += async (_, _) => {
			connect.IsEnabled = false;
			try { await spotify.AuthorizeAsync(); }
			catch (Exception ex) {
				AppLogger.Instance.Error($"Spotify sign-in failed: {ex.Message}");
				Refresh(string.IsNullOrWhiteSpace(Cfg.SpotifyClientId) ? "Enter a client ID first" : "Sign-in failed");
			}
			connect.IsEnabled = true;
		};
		var connection = Row("Connection", "", status, connect);
		connection.View.WhileShown(() => { spotify.StatusChanged += Refresh; Refresh(null); }, () => spotify.StatusChanged -= Refresh);

		return [
			new("Account", 0, connection,
				Text("Client ID", Cfg.SpotifyClientId, v => Cfg.SpotifyClientId = v,
					"From your app at developer.spotify.com. The Guide tab has the steps.")),
			new("Advanced", 0,
				Number("Update every (sec)", () => Cfg.SpotifyFetchRate, v => { Cfg.SpotifyFetchRate = v; if (spotify.IsAuthorized) spotify.StartPolling(); },
					"How often Vibes checks what's playing. Higher is lighter but slower to react.", 1, 60),
				Number("Sign-in port", () => Cfg.SpotifyCallbackPort, v => Cfg.SpotifyCallbackPort = v,
					"Used when you connect. If you change it, update the redirect URI in your Spotify app too.", 1024, 65535)),
			new("Queue", 1,
				Toggle("Sync removals", Cfg.PruneRemovedFromSpotify, v => Cfg.PruneRemovedFromSpotify = v,
					"If you remove a request from the queue in Spotify, Vibes drops it too.")),
		];
	}

	private static readonly string[] Levels =
		["Viewer", "Follower", "Subscriber", "Subscriber T2", "Subscriber T3", "VIP", "Moderator", "Broadcaster"];

	private Section[] Requests() {
		var command = Text("Command", Cfg.TwSrCommandTrigger, v => Cfg.TwSrCommandTrigger = v);

		CustomReward? owned = null;
		var name    = Ui.Ellipsis("", "dim");
		name.MaxWidth = 190;
		var edit    = new Button { Content = "Edit", IsVisible = false };
		var create  = new Button { Content = "Create" };
		var id = Ui.Input("Reward ID", Cfg.TwRewardId, v => { Cfg.TwRewardId = v.Trim(); Save(); }, "Any reward");
		id.Width = 190;
		id.LostFocus += (_, _) => _ = Lookup();

		edit.Click   += (_, _) => _window.ShowDialog(new RewardDialog(_window, owned, Adopt));
		create.Click += (_, _) => {
			if (TwitchService.Instance.IsAuthorized) _window.ShowDialog(new RewardDialog(_window, null, Adopt));
			else name.Text = "Connect Twitch first";
		};

		void Adopt(CustomReward r) { id.Text = r.Id; _ = Lookup(); }
		async Task Lookup() {
			owned = null;
			name.Text = "";
			if (Cfg.TwRewardId != "" && TwitchService.Instance.IsAuthorized)
				try {
					var match = (await TwitchService.Instance.GetManageableRewardsAsync()).FirstOrDefault(r => r.Id == Cfg.TwRewardId);
					owned = match;
					name.Text = match != null ? $"{match.Title}, {match.Cost:N0}" : "Not made by Vibes";
				}
				catch (Exception ex) { AppLogger.Instance.Debug($"Reward lookup: {ex.Message}"); }
			edit.IsVisible   = owned != null;
			create.IsVisible = owned == null;
		}
		_ = Lookup();

		Setting[] points = [
			Row("Reward", "Vibes has to create the reward itself, or Twitch won't let it refund points. Needs Affiliate or Partner.",
				name, edit, create),
			Row("Reward ID", "Filled in when Vibes creates the reward. Leave blank to accept any reward.", id),
			Toggle("Complete when added", Cfg.AutoFulfillOnSuccess, v => Cfg.AutoFulfillOnSuccess = v,
				"Marks the redemption as done once the song is queued, so it leaves your reward queue."),
			Toggle("Refund when turned down", Cfg.AutoDenyOnFail, v => Cfg.AutoDenyOnFail = v,
				"Gives the points back if the song can't be added."),
		];
		void ShowMode() {
			command.View.IsVisible = Cfg.RequestMode != RequestMode.ChannelReward;
			foreach (var p in points) p.View.IsEnabled = Cfg.RequestMode != RequestMode.ChatCommand;
		}
		ShowMode();

		return [
			new("Source", 0,
				Select("Accept from", ["Chat", "Channel points", "Both"], (int)Cfg.RequestMode, v => { Cfg.RequestMode = (RequestMode)v; ShowMode(); }),
				command,
				Select("Minimum level", Levels, Math.Clamp(Cfg.TwSrUserLevel, 0, 7), v => Cfg.TwSrUserLevel = v,
					"Everyone at this level and above can request.")),
			new("Channel points", 0, points),
			new("Songs", 1,
				Number("Max length (min)", () => Cfg.MaxSongLength, v => Cfg.MaxSongLength = v, "0 means no limit."),
				Toggle("Block explicit", Cfg.BlockAllExplicitSongs, v => Cfg.BlockAllExplicitSongs = v)),
			new("Vote skip", 1,
				Number("Votes needed", () => Cfg.VoteSkipCount, v => Cfg.VoteSkipCount = v,
					"How many different viewers have to use the vote skip command.", 1)),
		];
	}

	private Section[] Limits() => [
		new("Requests per user", 0,
			Number("Viewer", () => Cfg.TwSrMaxReqViewer, v => Cfg.TwSrMaxReqViewer = v,
				"How many songs one person can have waiting at once. 0 means no limit, for every level here."),
			Number("Follower", () => Cfg.TwSrMaxReqFollower, v => Cfg.TwSrMaxReqFollower = v),
			Number("Subscriber", () => Cfg.TwSrMaxReqSubscriber, v => Cfg.TwSrMaxReqSubscriber = v),
			Number("Subscriber T2", () => Cfg.TwSrMaxReqSubscriberT2, v => Cfg.TwSrMaxReqSubscriberT2 = v),
			Number("Subscriber T3", () => Cfg.TwSrMaxReqSubscriberT3, v => Cfg.TwSrMaxReqSubscriberT3 = v),
			Number("VIP", () => Cfg.TwSrMaxReqVip, v => Cfg.TwSrMaxReqVip = v),
			Number("Moderator", () => Cfg.TwSrMaxReqModerator, v => Cfg.TwSrMaxReqModerator = v),
			Number("Broadcaster", () => Cfg.TwSrMaxReqBroadcaster, v => Cfg.TwSrMaxReqBroadcaster = v)),
		new("Cooldowns", 1,
			Number("Everyone (sec)", () => Cfg.TwSrCooldown, v => Cfg.TwSrCooldown = v,
				"Gap between any two requests, whoever sends them. 0 turns it off."),
			Number("Per user (sec)", () => Cfg.TwSrPerUserCooldown, v => Cfg.TwSrPerUserCooldown = v,
				"How long one person waits before requesting again. 0 turns it off.")),
		new("Queue", 1,
			Number("Max requests waiting", () => Cfg.MaxQueueLength, v => Cfg.MaxQueueLength = v,
				"Across everyone. 0 means no limit.")),
	];

	private const string CommandColumns = "48,1.3*,1*,168,122,1.6*";

	private Section[] Commands() {
		var head = Ui.Columns(CommandColumns, Ui.Text(""), Ui.Text("Command", "dim"), Ui.Text("Trigger", "dim"),
			Ui.Text("Cooldown (sec)", "dim"), Ui.Text("Minimum level", "dim"), Ui.Text("Aliases", "dim"));
		head.ColumnSpacing = 8;

		var boxes  = Cfg.Commands.Select(CooldownBox).ToList();
		var global = Ui.Number("Global cooldown", () => Cfg.CommandCooldown, v => {
			Cfg.CommandCooldown = v;
			foreach (var box in boxes) box.PlaceholderText = $"{v}";
			Save();
		});
		var apply = Ui.Button("Apply to all", () => {
			foreach (var cmd in Cfg.Commands) cmd.CooldownSeconds = 0;
			foreach (var box in boxes) box.Text = "";
			Save();
		});
		const string tip = "Leave a command blank to use this, or 0 for no cooldown.";
		var top = Ui.Row(7, Ui.Text("Global cooldown (sec)", "label"), Ui.Help(tip), global, apply);
		top.HorizontalAlignment = HorizontalAlignment.Right;
		top.Margin = new Thickness(0, 0, 0, 8);

		var rows = new List<Setting> { new($"Global cooldown (sec) {tip}", top), new("", Ui.Ruled(head, 26)) };
		rows.AddRange(Cfg.Commands.Select((cmd, i) => CommandRow(cmd, boxes[i])));
		return [new("", 2, [.. rows])];
	}

	private static TextBox CooldownBox(TwitchCommand cmd) {
		string Shown() => cmd.CooldownSeconds switch { 0 => "", < 0 => "0", var own => $"{own}" };
		void Set(int stored) {
			if (stored == cmd.CooldownSeconds) return;
			cmd.CooldownSeconds = stored;
			Save();
		}

		var box = new TextBox { Text = Shown(), PlaceholderText = $"{Cfg.CommandCooldown}" }.Named($"{cmd.Name} cooldown");
		box.TextChanged += (_, _) => {
			if (string.IsNullOrWhiteSpace(box.Text)) Set(0);
			else if (int.TryParse(box.Text, out var v) && v is >= 0 and <= 1_000_000) Set(v == 0 ? -1 : v);
		};
		box.LostFocus += (_, _) => box.Text = Shown();
		box.KeyDown += (_, e) => {
			var step = e.Key == Key.Up ? 1 : e.Key == Key.Down ? -1 : 0;
			if (step == 0) return;
			var v = Math.Clamp(cmd.CooldownOr(Cfg.CommandCooldown) + step, 0, 1_000_000);
			Set(v == 0 ? -1 : v);
			box.Text = Shown();
			e.Handled = true;
		};
		return box;
	}

	private static Setting CommandRow(TwitchCommand cmd, TextBox cooldown) {
		var min   = cmd.AllowedUserLevels.Count > 0 ? cmd.AllowedUserLevels.Min() : 0;
		var plain = min is >= 0 and <= 7 && cmd.AllowedUserLevels.Distinct().Count() == 8 - min;
		var level = Ui.Select($"{cmd.Name} minimum level", Levels, plain ? min : -1, v => {
			cmd.AllowedUserLevels = [.. Enumerable.Range(v, 8 - v)];
			Save();
		});
		if (!plain) level.PlaceholderText = "Custom";

		var scope = Ui.Select($"{cmd.Name} cooldown applies to", ["Everyone", "Per user"], cmd.IsPerUser() ? 1 : 0, v => {
			cmd.CooldownPerUser = v == 1;
			Save();
		});
		var timing = Ui.Columns("*,104", cooldown, scope);
		timing.ColumnSpacing = 4;

		var grid = Ui.Columns(CommandColumns,
			Ui.Switch(cmd.Name, cmd.IsEnabled, v => { cmd.IsEnabled = v; Save(); }),
			Ui.Ellipsis(cmd.Name),
			Ui.Input($"{cmd.Name} trigger", cmd.Trigger, v => { cmd.Trigger = v.Trim(); Save(); }),
			timing, level, Aliases(cmd));
		grid.ColumnSpacing = 8;
		grid.Children[0].HorizontalAlignment = HorizontalAlignment.Left;
		grid.Margin = new Thickness(0, 4);
		return new($"{cmd.Name} {cmd.Trigger} {string.Join(' ', cmd.Aliases)} command", Ui.Ruled(grid, 40));
	}

	private const int MaxAliases = 5;

	private static Control Aliases(TwitchCommand cmd) {
		var wrap  = new WrapPanel { ItemSpacing = 4, LineSpacing = 4 };
		var input = new TextBox { MinWidth = 60 }.Class("inline").Named($"Add alias for {cmd.Name}");
		ToolTip.SetTip(input, "Press Enter to add");

		void Build() {
			wrap.Children.Clear();
			foreach (var alias in cmd.Aliases) {
				var x = Ui.Button("×", () => { cmd.Aliases = [.. cmd.Aliases.Where(a => a != alias)]; Save(); Build(); }, "bare")
					.Named($"Remove {alias}");
				x.Padding = new Thickness(6, 0);
				x.MinHeight = 22;
				var text = Ui.Text(alias);
				text.Margin = new Thickness(7, 0, 0, 0);
				wrap.Children.Add(new Border { Background = Ui.Chip, CornerRadius = new CornerRadius(3), Height = 22, Child = Ui.Row(0, text, x) });
			}
			if (cmd.Aliases.Count < MaxAliases) wrap.Children.Add(input);
		}
		void Commit(bool refocus) {
			var v = input.Text?.Trim() ?? "";
			if (v == "") return;
			input.Text = "";
			if (cmd.Aliases.Contains(v, StringComparer.OrdinalIgnoreCase)) return;
			cmd.Aliases = [.. cmd.Aliases, v];
			Save();
			Build();
			if (refocus) input.Focus();
		}
		input.KeyDown   += (_, e) => { if (e.Key == Key.Enter) { Commit(true); e.Handled = true; } };
		input.LostFocus += (_, _) => Commit(false);
		Build();

		var box = new Border {
			Child = wrap, Background = Ui.Bar, BorderBrush = Ui.Line, BorderThickness = new Thickness(1),
			CornerRadius = new CornerRadius(4), Padding = new Thickness(5, 3), MinHeight = 30, Cursor = new Cursor(StandardCursorType.Ibeam),
		};
		box.PointerPressed += (_, _) => input.Focus();
		return box;
	}

	private record Reply(string Name, string Tags, Func<AppConfig, string> Get, Action<AppConfig, string> Set);

	private static readonly (string Title, Reply[] Items)[] Replies = [
		("Requests", [
			new("Song added", "user artist title song pos", c => c.BotRespSuccess, (c, v) => c.BotRespSuccess = v),
			new("Error adding song", "user", c => c.BotRespError, (c, v) => c.BotRespError = v),
			new("No song found", "user", c => c.BotRespNoSong, (c, v) => c.BotRespNoSong = v),
			new("Not a track link", "user", c => c.BotRespNotATrack, (c, v) => c.BotRespNotATrack = v),
			new("Song, artist or user blocked", "user", c => c.BotRespBlacklist, (c, v) => c.BotRespBlacklist = v),
			new("Song is explicit", "user", c => c.BotRespExplicit, (c, v) => c.BotRespExplicit = v),
			new("Song too long", "user max", c => c.BotRespTooLong, (c, v) => c.BotRespTooLong = v),
			new("Song already in queue", "user", c => c.BotRespIsInQueue, (c, v) => c.BotRespIsInQueue = v),
		]),
		("Limits", [
			new("Global cooldown", "user cd", c => c.BotRespCooldown, (c, v) => c.BotRespCooldown = v),
			new("User cooldown", "user cd", c => c.BotRespUserCooldown, (c, v) => c.BotRespUserCooldown = v),
			new("Max requests reached", "user max", c => c.BotRespMaxReq, (c, v) => c.BotRespMaxReq = v),
			new("Queue full", "user max", c => c.BotRespQueueFull, (c, v) => c.BotRespQueueFull = v),
			new("User level too low", "user level", c => c.BotRespLevelTooLow, (c, v) => c.BotRespLevelTooLow = v),
		]),
		("Commands", [
			new("Now playing", "artist title song requester url", c => c.BotRespSong, (c, v) => c.BotRespSong = v),
			new("Next song", "user artist title song", c => c.BotRespNext, (c, v) => c.BotRespNext = v),
			new("Queue position", "user pos ttp", c => c.BotRespPos, (c, v) => c.BotRespPos = v),
			new("Queue", "queue", c => c.BotRespQueue, (c, v) => c.BotRespQueue = v),
			new("Queue empty", "", c => c.BotRespNoQueue, (c, v) => c.BotRespNoQueue = v),
			new("Request removed", "user", c => c.BotRespRemove, (c, v) => c.BotRespRemove = v),
			new("Song skipped", "user", c => c.BotRespSkip, (c, v) => c.BotRespSkip = v),
			new("Vote skip", "user votes needed", c => c.BotRespVoteSkip, (c, v) => c.BotRespVoteSkip = v),
			new("Song liked", "user", c => c.BotRespSongLike, (c, v) => c.BotRespSongLike = v),
			new("Requests toggled", "state", c => c.BotRespToggleSr, (c, v) => c.BotRespToggleSr = v),
			new("Volume changed", "user vol", c => c.BotRespVolume, (c, v) => c.BotRespVolume = v),
			new("Play/pause", "user state", c => c.BotRespPlayPause, (c, v) => c.BotRespPlayPause = v),
		]),
	];

	private static readonly (string Tag, string Value)[] Samples = [
		("{user}", "Viewer123"), ("{artist}", "Daft Punk"), ("{title}", "Get Lucky"), ("{song}", "Daft Punk - Get Lucky"),
		("{requester}", ", requested by @Viewer123"), ("{url}", "https://open.spotify.com/track/69kOkLUCkxIZYexIgSG8rq"),
		("{queue}", "#1 Daft Punk - Get Lucky | #2 Avicii - Levels"), ("{state}", "enabled"), ("{level}", "Subscriber"),
		("{pos}", "3"), ("{ttp}", "7"), ("{cd}", "30"), ("{max}", "5"), ("{votes}", "2"), ("{needed}", "5"), ("{vol}", "67"),
	];

	private Section[] Responses() {
		var defaults = new AppConfig();
		return [.. Replies.Select(g => new Section(g.Title, 2, [.. g.Items.Select(r => ReplyRow(r, r.Get(defaults)))]))];
	}

	private static Setting ReplyRow(Reply reply, string original) {
		var preview = Ui.Text("", "dim");
		preview.TextWrapping = TextWrapping.Wrap;
		var input = new TextBox { Text = reply.Get(Cfg) }.Named($"{reply.Name} response");
		var reset = Ui.Button("Reset", () => input.Text = original, "bare");

		void Update() {
			var text = input.Text ?? "";
			foreach (var (tag, value) in Samples) text = text.Replace(tag, value);
			preview.Text = text;
			reset.Opacity = input.Text == original ? 0 : 1;
			reset.IsHitTestVisible = reset.Focusable = input.Text != original;
		}
		input.TextChanged += (_, _) => { reply.Set(Cfg, input.Text ?? ""); Save(); Update(); };
		Update();

		var tags = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 5 };
		foreach (var tag in reply.Tags.Split(' ', StringSplitOptions.RemoveEmptyEntries))
			tags.Children.Add(Ui.Button($"{{{tag}}}", () => {
				var text = input.Text ?? "";
				var at   = Math.Clamp(input.CaretIndex, 0, text.Length);
				input.Text = text.Insert(at, $"{{{tag}}}");
				input.CaretIndex = at + tag.Length + 2;
				input.Focus();
			}, "tag").Named($"Insert {tag}"));

		var view = Ui.Stack(6, Ui.Columns("*,Auto,Auto", Ui.Text(reply.Name, "h"), tags, reset), input, preview);
		view.Margin = new Thickness(0, 7, 0, 11);
		view.MaxWidth = 860;
		return new($"{reply.Name} response {original}", view);
	}

	private Section[] Blocked() {
		var grid = Ui.Columns("*,*,*",
			BlockList("Artists", Cfg.BlockedArtists), BlockedSongList(), BlockList("Users", Cfg.BlockedUsers));
		grid.ColumnSpacing = 24;
		return [new("", 2, new Setting("Blocked artists songs users blacklist", grid))];
	}

	private static Control BlockedSongList() {
		var items = new StackPanel();
		var input = new TextBox { PlaceholderText = "Spotify link" }.Named("Block a song by Spotify link");
		var error = new TextBlock { Foreground = Ui.Red, TextWrapping = TextWrapping.Wrap, IsVisible = false };
		var add   = new Button { Content = "Add" };

		void AddRow(string text, Action remove) =>
			items.Children.Add(Ui.Ruled(Ui.Columns("*,Auto", Ui.Ellipsis(text),
				Ui.Button("×", () => { remove(); Save(); Build(); }, "bare").Named($"Unblock {text}"))));

		void Build() {
			items.Children.Clear();
			foreach (var track in Cfg.BlockedTracks)
				AddRow($"{track.Artist} - {track.Title}", () => Cfg.BlockedTracks.Remove(track));
			foreach (var title in Cfg.BlockedSongs)
				AddRow(title, () => Cfg.BlockedSongs.Remove(title));
		}

		void Fail(string message) {
			error.Text = message;
			error.IsVisible = true;
		}

		async Task Add() {
			var link = input.Text?.Trim() ?? "";
			if (link == "" || !add.IsEnabled) return;
			error.IsVisible = false;
			var (_, id) = SongRequestProcessor.ParseSpotifyLink(link);
			if (id == null) { Fail("Paste a Spotify track link"); return; }
			if (!SpotifyService.Instance.IsAuthorized) { Fail("Connect Spotify first"); return; }

			add.IsEnabled = false;
			var track = await SpotifyService.Instance.GetTrackAsync(id);
			add.IsEnabled = true;
			if (track == null) { Fail("Couldn't find that song"); return; }
			Cfg.BlockSong(track);
			Save();
			input.Text = "";
			Build();
		}

		add.Click     += async (_, _) => await Add();
		input.KeyDown += async (_, e) => {
			if (e.Key != Key.Enter) return;
			e.Handled = true;
			await Add();
		};
		Build();

		var row = Ui.Columns("*,Auto", input, add);
		row.ColumnSpacing = 6;
		return Ui.Stack(8, Ui.Text("Songs", "h"), row, error, items);
	}

	private static Control BlockList(string title, List<string> list) {
		var items = new StackPanel();
		var input = new TextBox().Named($"Block {title.ToLowerInvariant()}");

		void Build() {
			items.Children.Clear();
			foreach (var item in list)
				items.Children.Add(Ui.Ruled(Ui.Columns("*,Auto", Ui.Ellipsis(item),
					Ui.Button("×", () => { list.Remove(item); Save(); Build(); }, "bare").Named($"Unblock {item}"))));
		}
		void Add() {
			var v = (input.Text ?? "").Trim();
			if (title == "Users") v = v.TrimStart('@');
			input.Text = "";
			if (v == "" || list.Contains(v, StringComparer.OrdinalIgnoreCase)) return;
			list.Add(v);
			Save();
			Build();
		}
		input.KeyDown += (_, e) => { if (e.Key == Key.Enter) { Add(); e.Handled = true; } };
		Build();

		var add = Ui.Columns("*,Auto", input, Ui.Button("Add", Add));
		add.ColumnSpacing = 6;
		return Ui.Stack(8, Ui.Text(title, "h"), add, items);
	}

	private Section[] QueuePage() {
		var address = Ui.Ellipsis("", "dim");
		address.MaxWidth = 210;
		var open    = Ui.Button("Open", () => Ui.Open(Cfg.CloudflareQueueUrl));
		var status  = Ui.Ellipsis("", "dim");
		status.MaxWidth = 210;
		var usage   = Ui.Text("", "dim");

		void Refresh() {
			var url = Cfg.CloudflareQueueUrl;
			address.Text   = url == "" ? "Not deployed" : url.Replace("https://", "");
			open.IsEnabled = url != "";
			if (status.Text is "" or null) status.Text = Cfg.CloudflareWorkerUrl == "" ? "Not deployed" : "Deployed";
		}
		async Task LoadUsage() {
			if (Cfg.CloudflareWorkerUrl == "") { usage.Text = "–"; return; }
			usage.Text = "Loading…";
			try {
				var n = await CloudflareService.GetTodayRequestCountAsync(
					Cfg.CloudflareAccountId, Credentials.Instance.CloudflareApiToken, Cfg.CloudflareWorkerName);
				usage.Text = n.HasValue ? $"{n:N0} / 100,000" : "Unavailable";
			}
			catch { usage.Text = "Unavailable"; }
		}
		var deploy = Ui.AsyncButton("Deploy", async () => {
			var (account, token) = (Cfg.CloudflareAccountId.Trim(), Credentials.Instance.CloudflareApiToken.Trim());
			if (account == "" || token == "") { status.Text = "Needs account ID and token"; return; }
			status.Text = "Deploying…";
			try {
				Cfg.CloudflareWorkerUrl = await CloudflareService.Instance.DeployAsync(account, token, Cfg.CloudflareWorkerName.Trim());
				AppConfig.Save();
				status.Text = "Deployed";
				Refresh();
			}
			catch (Exception ex) {
				status.Text = "Failed, see Logs";
				AppLogger.Instance.Error($"Cloudflare deploy failed: {ex.Message}");
			}
		});
		Refresh();
		_ = LoadUsage();

		var guide = Ui.Stack(10,
			Ui.Rich("Host a live queue page your viewers can open. It uses Cloudflare Workers, which is free. You deploy your own instance, so Vibes never sees your data."),
			Ui.Steps(
				Ui.Rich("Create a free account at [cloudflare.com](https://cloudflare.com)."),
				Ui.Rich("Go to [My Profile → API Tokens → Create Token](https://dash.cloudflare.com/profile/api-tokens)."),
				Ui.Rich("Select the **Edit Cloudflare Workers** template. This grants **Workers Scripts: Edit** and **Workers KV Storage: Edit**, and both are required. Scope it to your account and click **Continue to summary**."),
				Ui.Rich("Copy your **Account ID** from the right sidebar of the [Workers dashboard](https://dash.cloudflare.com/?to=/:account/workers)."),
				Ui.Rich("Paste both above and click **Deploy**. Vibes handles the rest."),
				Ui.Rich("Optionally add a custom subdomain with **Open dashboard**.")));
		guide.Margin = new Thickness(0, 8, 0, 0);
		guide.MaxWidth = 760;
		guide.HorizontalAlignment = HorizontalAlignment.Left;

		return [
			new("Page", 0,
				Toggle("Send link for !queue", Cfg.CloudflareQueueEnabled, v => { Cfg.CloudflareQueueEnabled = v; CloudflareService.Instance.SchedulePush(); },
					"The queue command replies with the page link instead of listing songs in chat."),
				Text("Custom address", Cfg.CloudflareCustomUrl, v => { Cfg.CloudflareCustomUrl = v; Refresh(); },
					"Only if you've pointed your own domain at the worker.", "https://queue.example.com"),
				Row("Address", "", address, open)),
			new("Cloudflare", 1,
				Text("Account ID", Cfg.CloudflareAccountId, v => Cfg.CloudflareAccountId = v, "On the Workers page of your Cloudflare dashboard."),
				Text("API token", Credentials.Instance.CloudflareApiToken, v => Credentials.Instance.CloudflareApiToken = v,
					"Create one with the \"Edit Cloudflare Workers\" template.", secret: true),
				Text("Worker name", Cfg.CloudflareWorkerName, v => Cfg.CloudflareWorkerName = v, "Becomes the first part of the page address."),
				Row("Status", "", status, deploy),
				Row("Requests today", "Page views count towards Cloudflare's free daily limit.", usage, Ui.AsyncButton("Refresh", LoadUsage)),
				Row("Dashboard", "Opens this worker in Cloudflare, where you can add a custom subdomain.", Ui.Button("Open dashboard", () => {
					var (account, worker) = (Cfg.CloudflareAccountId.Trim(), Cfg.CloudflareWorkerName.Trim());
					Ui.Open(account == ""
						? "https://dash.cloudflare.com/?to=/:account/workers"
						: $"https://dash.cloudflare.com/{account}/workers/services/view/{worker}/production");
				}))),
			new("Setup guide", 2, new Setting("Setup guide cloudflare token deploy", guide)),
		];
	}

	private Section[] AppPage() {
		var version = Ui.Text(VersionInfo.CurrentVersion.Split('+')[0], "dim");
		return [
			new("General", 0,
				Toggle("Start on login", Cfg.StartWithWindows, v => { Cfg.StartWithWindows = v; StartupEntry.Apply(v); }),
				Toggle("Minimise to tray", Cfg.MinimizeToTray, v => Cfg.MinimizeToTray = v),
				Toggle("Track stats", Cfg.TrackStats, v => { Cfg.TrackStats = v; _window.RefreshTabs(); CloudflareService.Instance.SchedulePush(); },
					"Counts top songs and requesters. Turning it off hides the Stats tab.")),
			new("Updates", 1,
				Row("Version", "", version, Ui.AsyncButton("Check now", async () => {
					version.Text = "Checking…";
					var result = await _window.CheckForUpdatesAsync();
					version.Text = result switch { null => "Check failed", "" => "Up to date", _ => $"{result} available" };
				})),
				Row("Changelog", "", Ui.Button("View", _window.ShowChangelog)),
				Number("Check every (h)", () => Cfg.UpdateCheckHours, v => { Cfg.UpdateCheckHours = v; _window.ApplyUpdateInterval(); }, "", 1, 168)),
		];
	}
}
