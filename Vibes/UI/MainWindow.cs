using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Chrome;
using Avalonia.Controls.Shapes;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform;
using Avalonia.Threading;

namespace Vibes.UI;

public class MainWindow : Window
{
	private readonly record struct Tab(string Name, string Icon, Func<Control> Build);

	private readonly Tab[] _tabs;
	private readonly Dictionary<string, Button> _tabButtons = [];
	private readonly ContentControl _content = new() { HorizontalContentAlignment = HorizontalAlignment.Stretch, VerticalContentAlignment = VerticalAlignment.Stretch };
	private readonly Panel _overlay = new() { IsVisible = false, Background = Ui.Brush(0x99000000) };
	private readonly Border _dialog;
	private readonly Border _updateToast;
	private readonly TextBlock _updateToastText = new() { FontSize = 12, FontWeight = FontWeight.SemiBold, Text = "Update available" };
	private readonly Button _updateNotice;
	private readonly Dictionary<string, (Ellipse Dot, TextBlock Text)> _status = [];
	private readonly TextBlock _nowPlaying = Ui.Ellipsis("", "dim");
	private readonly DispatcherTimer _updateTimer = new();
	private TrayIcon? _tray;
	private string _current = "", _settingsPage = "Twitch";
	private string? _releaseUrl;
	private bool _updateAvailable;
	private bool _updateToastDismissed;

	public MainWindow() {
		Title = "Vibes";
		Width = 980; Height = 660; MinWidth = 680; MinHeight = 500;
		WindowStartupLocation = WindowStartupLocation.CenterScreen;
		Icon = LoadIcon();
		ExtendClientAreaToDecorationsHint = true;
		ExtendClientAreaTitleBarHeightHint = 36;
		if (!OperatingSystem.IsMacOS()) WindowDecorations = WindowDecorations.BorderOnly;

		_tabs = [
			new("Now playing", "M9,18V5L20,3V16M9,18A3,3 0 1 1 3,18A3,3 0 0 1 9,18ZM20,16A3,3 0 1 1 14,16A3,3 0 0 1 20,16Z", () => new NowPlayingView()),
			new("Requests", "M4,14V12A8,8 0 0 1 20,12V14M4,14H7V20H5A1,1 0 0 1 4,19ZM20,14H17V20H19A1,1 0 0 0 20,19Z", () => new QueueView()),
			new("Stats", "M5,20V13M12,20V4M19,20V9", () => StatsView.Build(this)),
			new("Logs", "M6,3H14L19,8V21H6ZM14,3V8H19M9.5,13H15.5M9.5,17H15.5", () => new LogsView()),
			new("Guide", "M12,6C10,4.4 7,4 3,4V18C7,18 10,18.4 12,20C14,18.4 17,18 21,18V4C17,4 14,4.4 12,6ZM12,6V20", () => GuideView.Build(this)),
			new("Settings", "M4,7H12.5M17.5,7H20M4,17H6.5M11.5,17H20M15,4.5A2.5,2.5 0 1 1 15,9.5A2.5,2.5 0 0 1 15,4.5ZM9,14.5A2.5,2.5 0 1 1 9,19.5A2.5,2.5 0 0 1 9,14.5Z", () => new SettingsView(this, _settingsPage)),
		];

		_updateNotice = Ui.Button("", OpenRelease, "link");
		_updateNotice.IsVisible = false;
		_updateNotice.FontSize = 12;
		_updateToast = UpdateToast();
		_dialog = new Border {
			Background = Ui.Brush(0xFF1F1F23), BorderBrush = Ui.Brush(0xFF43434E), BorderThickness = new Thickness(1),
			CornerRadius = new CornerRadius(6), Padding = new Thickness(18),
			HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
		};
		_overlay.Children.Add(_dialog);

		var layout = new Grid { RowDefinitions = RowDefinitions.Parse("36,Auto,*,Auto") };
		Control[] rows = [TitleBar(), TabBar(), _content, StatusBar()];
		for (var i = 0; i < rows.Length; i++) { Grid.SetRow(rows[i], i); layout.Children.Add(rows[i]); }
		Grid.SetRow(_updateToast, 2);
		layout.Children.Add(_updateToast);
		Content = new Panel { Children = { layout, _overlay } };

		KeyDown += (_, e) => { if (e.Key == Key.Escape && _overlay.IsVisible) { CloseDialog(); e.Handled = true; } };

		RefreshTabs();
		ShowTab("Now playing");
		HookStatus();

		ApplyUpdateInterval();
		_updateTimer.Tick += (_, _) => _ = CheckForUpdatesAsync();
		_updateTimer.Start();
		_ = CheckForUpdatesAsync();

		if (AppConfig.Instance.LastSeenChangelog != Changelog.Latest) {
			if (!AppConfig.IsFirstRun) ShowChangelog();
			AppConfig.Instance.LastSeenChangelog = Changelog.Latest;
			ConfigSaver.Queue();
		}
	}

	private static WindowIcon LoadIcon() => new(AssetLoader.Open(new Uri("avares://Vibes/icon.ico")));

	private Control TitleBar() {
		var name = Ui.Text("VIBES");
		name.FontSize = 14;
		name.FontWeight = FontWeight.Bold;
		name.Foreground = Ui.Brush(0xFFA368FF);
		var version = Ui.Text(VersionInfo.CurrentVersion.Split('+')[0], "dim");
		version.FontSize = 12;
		var left = Ui.Row(8, name, version);
		left.Margin = new Thickness(OperatingSystem.IsMacOS() ? 78 : 14, 0, 0, 0);

		var bar = Ui.Columns("*,Auto", left);
		bar.Background = Ui.Bar;
		WindowDecorationProperties.SetElementRole(bar, WindowDecorationsElementRole.TitleBar);
		if (OperatingSystem.IsMacOS()) return bar;

		Button Caption(string label, string icon, Action click, WindowDecorationsElementRole? role = null) {
			var path = Ui.Icon(icon, 10, 1.1);
			path.Stretch = Stretch.None;
			var b = Ui.Button(path, click, "caption").Named(label);
			if (role is { } r) WindowDecorationProperties.SetElementRole(b, r);
			return b;
		}
		var toTray = Caption("Hide to tray", "M0,2.5L5,7.5L10,2.5", HideToTray, WindowDecorationsElementRole.User);
		ToolTip.SetTip(toTray, "Hide to tray");
		var close = Caption("Close", "M0,0L10,10M10,0L0,10", Close, WindowDecorationsElementRole.CloseButton).Class("close");
		bar.Children.Add(Ui.Row(0, toTray,
			Caption("Minimise", "M0,5H10", () => WindowState = WindowState.Minimized, WindowDecorationsElementRole.MinimizeButton),
			Caption("Maximise", "M0,0H10V10H0Z", () => WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized,
				WindowDecorationsElementRole.MaximizeButton),
			close).Col(1));
		return bar;
	}

	private Control TabBar() {
		StackPanel left = Ui.Row(0), right = Ui.Row(0);
		for (var i = 0; i < _tabs.Length; i++) {
			var tab = _tabs[i];
			var b = Ui.Button(Ui.Row(8, Ui.Icon(tab.Icon), Ui.Text(tab.Name)), () => ShowTab(tab.Name), "tab").Named(tab.Name);
			_tabButtons[tab.Name] = b;
			(i < 3 ? left : right).Children.Add(b);
		}
		return new Border {
			Background = Ui.Bar, BorderBrush = Ui.Line, BorderThickness = new Thickness(0, 0, 0, 1),
			Padding = new Thickness(4, 0), Child = Ui.Columns("*,Auto", left, right),
		};
	}

	private Control StatusBar() {
		var items = Ui.Row(18);
		foreach (var name in new[] { "Twitch", "Spotify", "Bot", "Stream", "Requests" }) {
			var dot  = new Ellipse { Width = 7, Height = 7, VerticalAlignment = VerticalAlignment.Center };
			var text = Ui.Text("");
			text.FontSize = 12;
			_status[name] = (dot, text);
			items.Children.Add(Ui.Row(6, dot, text));
		}
		_nowPlaying.FontSize = 12;
		_nowPlaying.TextAlignment = TextAlignment.Right;
		_nowPlaying.Margin = new Thickness(18, 0, 0, 0);
		_updateNotice.Margin = new Thickness(14, 0, 0, 0);
		return new Border {
			Background = Ui.Bar, BorderBrush = Ui.Line, BorderThickness = new Thickness(0, 1, 0, 0),
			Height = 28, Padding = new Thickness(14, 0), Child = Ui.Columns("Auto,*,Auto", items, _nowPlaying, _updateNotice),
		};
	}

	public void ShowTab(string name, string? settingsPage = null) {
		if (_content.Content is SettingsView open) _settingsPage = open.PageName;
		if (settingsPage != null) _settingsPage = settingsPage;
		_current = name;
		foreach (var (key, button) in _tabButtons) button.Classes.Set("on", key == name);
		_content.Content = _tabs.First(t => t.Name == name).Build();
		RefreshUpdateNotice();
	}

	public void RefreshTabs() {
		_tabButtons["Stats"].IsVisible = AppConfig.Instance.TrackStats;
		if (!AppConfig.Instance.TrackStats && _current == "Stats") ShowTab("Now playing");
	}

	private void HookStatus() {
		void Post() => Dispatcher.UIThread.Post(RefreshStatus);
		TwitchService.Instance.StatusChanged     += _ => Post();
		TwitchService.Instance.LiveStatusChanged += _ => Post();
		SpotifyService.Instance.StatusChanged    += _ => Post();
		SpotifyService.Instance.TrackChanged     += _ => Post();
		SongRequestProcessor.Instance.SrEnabledChanged += Post;
		RefreshStatus();
	}

	public void RefreshStatus() {
		var twitch = TwitchService.Instance;
		var useBot = AppConfig.Instance.UseBotAccount;
		Set("Twitch", twitch.IsConnected && !twitch.AuthFailed, twitch.AuthFailed ? "sign-in expired" : twitch.IsConnected ? "connected" : "disconnected");
		Set("Spotify", SpotifyService.Instance.IsAuthorized, SpotifyService.Instance.IsAuthorized ? "connected" : "disconnected", Ui.Green);
		Set("Bot", useBot && twitch.IsBotConnected,
			!useBot ? "off" : !twitch.IsBotAuthorized ? "not signed in" : twitch.BotAuthFailed ? "sign-in expired" : twitch.IsBotConnected ? "connected" : "disconnected");
		Set("Stream", twitch.IsStreamLive, twitch.LiveStatus switch { true => "live", false => "offline", null => "unknown" }, Ui.Green);
		var on = SongRequestProcessor.Instance.SrEnabled;
		Set("Requests", on, on ? "on" : "off");
		var track = SpotifyService.Instance.CurrentTrack;
		_nowPlaying.Text = track == null ? "" : $"{track.Artist} - {track.Title}";

		void Set(string name, bool active, string text, IBrush? colour = null) {
			_status[name].Dot.Fill  = active ? colour ?? Ui.Purple : Ui.Idle;
			_status[name].Text.Text = $"{name}: {text}";
		}
	}

	public void ShowDialog(Control content) {
		_dialog.Child = content;
		_overlay.IsVisible = true;
	}

	public void CloseDialog() {
		_overlay.IsVisible = false;
		_dialog.Child = null;
	}

	public void Confirm(string title, string text, string action, Action yes) {
		var heading = Ui.Text(title, "h");
		heading.FontSize = 15;
		var buttons = Ui.Row(8, Ui.Button("Cancel", CloseDialog), Ui.Button(action, () => { CloseDialog(); yes(); }, "accent"));
		buttons.HorizontalAlignment = HorizontalAlignment.Right;
		buttons.Margin = new Thickness(0, 6, 0, 0);
		ShowDialog(Ui.Stack(8, heading, Ui.Text(text, "label"), buttons));
	}

	private Border UpdateToast() {
		var hint = Ui.Text("Click to open the release", "dim");
		hint.FontSize = 11;
		var open = new StackPanel {
			Spacing = 2, Background = Brushes.Transparent, Cursor = new Cursor(StandardCursorType.Hand),
			Children = { _updateToastText, hint },
		};
		open.PointerReleased += (_, _) => OpenRelease();
		var cross = Ui.Icon("M0,0L10,10M10,0L0,10", 8, 1.2);
		cross.Stroke = Ui.Idle;
		var dismiss = Ui.Button(cross, () => { _updateToastDismissed = true; RefreshUpdateNotice(); }, "link").Named("Dismiss");
		dismiss.Padding = new Thickness(4);
		dismiss.VerticalAlignment = VerticalAlignment.Top;
		dismiss.Margin = new Thickness(6, 0, 0, 0);
		return new Border {
			Background = Ui.Brush(0xFF1F1F23), BorderBrush = Ui.Purple, BorderThickness = new Thickness(1),
			CornerRadius = new CornerRadius(6), Padding = new Thickness(14, 10), Margin = new Thickness(0, 16, 16, 0),
			HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top, IsVisible = false,
			Child = Ui.Row(10, new Ellipse { Width = 7, Height = 7, Fill = Ui.Purple, VerticalAlignment = VerticalAlignment.Center }, open, dismiss),
		};
	}

	private void RefreshUpdateNotice() {
		var onMain = _current == "Now playing";
		_updateToast.IsVisible  = _updateAvailable && onMain && !_updateToastDismissed;
		_updateNotice.IsVisible = _updateAvailable && !onMain;
	}

	private void OpenRelease() {
		if (_releaseUrl != null) Ui.Open(_releaseUrl);
	}

	public void ShowChangelog() {
		var heading = Ui.Text("What's new", "h");
		heading.FontSize = 15;
		var list = Ui.Stack(16);
		foreach (var (version, changes) in Changelog.Entries) {
			var entry = Ui.Stack(5, Ui.Text(version, "accent"));
			foreach (var change in changes)
				entry.Children.Add(Ui.Columns("14,*", Ui.Text("•", "dim"), new TextBlock { Text = change, TextWrapping = TextWrapping.Wrap }));
			list.Children.Add(entry);
		}
		var close = Ui.Button("Close", CloseDialog, "accent");
		close.HorizontalAlignment = HorizontalAlignment.Right;
		var body = Ui.Stack(14, heading, new ScrollViewer { Content = list, MaxHeight = 320 }, close);
		body.Width = 400;
		ShowDialog(body);
	}

	public void ApplyUpdateInterval() =>
		_updateTimer.Interval = TimeSpan.FromHours(Math.Clamp(AppConfig.Instance.UpdateCheckHours, 1, 168));

	public async Task<string?> CheckForUpdatesAsync() {
		try {
			var (available, latest, url) = await VersionInfo.CheckForUpdateAsync();
			if (!available) return "";
			_releaseUrl = url;
			_updateNotice.Content = $"Update available: {latest}";
			_updateToastText.Text = $"Update available: {latest}";
			_updateAvailable = true;
			RefreshUpdateNotice();
			return latest;
		}
		catch { return null; }
	}

	private void HideToTray() {
		if (_tray == null) {
			var open = new NativeMenuItem("Open Vibes");
			open.Click += (_, _) => ShowFromTray();
			var exit = new NativeMenuItem("Exit");
			exit.Click += (_, _) => Close();
			_tray = new TrayIcon { Icon = LoadIcon(), ToolTipText = "Vibes", Menu = new NativeMenu { open, new NativeMenuItemSeparator(), exit } };
			_tray.Clicked += (_, _) => ShowFromTray();
			TrayIcon.SetIcons(Application.Current!, [_tray]);
		}
		_tray.IsVisible = true;
		_content.Content = null;
		Hide();
	}

	private void ShowFromTray() {
		ShowTab(_current);
		Show();
		WindowState = WindowState.Normal;
		Activate();
		_tray!.IsVisible = false;
	}

	protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change) {
		base.OnPropertyChanged(change);
		if (change.Property == WindowStateProperty && WindowState == WindowState.Minimized && AppConfig.Instance.MinimizeToTray)
			Dispatcher.UIThread.Post(HideToTray);
		else if (change.Property == OffScreenMarginProperty)
			Padding = OffScreenMargin;
	}

	protected override void OnClosed(EventArgs e) {
		_tray?.Dispose();
		base.OnClosed(e);
	}
}
