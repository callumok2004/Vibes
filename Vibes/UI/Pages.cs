using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Shapes;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Threading;

namespace Vibes.UI;

public class NowPlayingView : Panel
{
	private static readonly HttpClient Http = new();
	private static (string Url, Bitmap Image)? _cached;

	private readonly Image _art = new() { Stretch = Stretch.UniformToFill };
	private readonly TextBlock _title  = new() { FontSize = 22, FontWeight = FontWeight.Bold, TextAlignment = TextAlignment.Center, TextWrapping = TextWrapping.Wrap };
	private readonly TextBlock _artist = new TextBlock { FontSize = 14, TextAlignment = TextAlignment.Center, TextWrapping = TextWrapping.Wrap }.Class("dim");
	private readonly TextBlock _requester = new() { FontWeight = FontWeight.SemiBold };
	private readonly Border _badge;
	private readonly StackPanel _progress;
	private readonly Border _fill = new() { Background = Ui.Green, CornerRadius = new CornerRadius(2), HorizontalAlignment = HorizontalAlignment.Left };
	private readonly TextBlock _at = Ui.Text("", "dim"), _length = Ui.Text("", "dim");
	private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromSeconds(1) };
	private const double BarWidth = 360;

	public NowPlayingView() {
		var by = Ui.Text("Requested by");
		by.Foreground = _requester.Foreground = Ui.Brush(0xFFCDB0FF);
		_badge = new Border {
			Background = Ui.Brush(0xFF2D1B69), CornerRadius = new CornerRadius(12), Padding = new Thickness(12, 4),
			Margin = new Thickness(0, 9, 0, 0), HorizontalAlignment = HorizontalAlignment.Center, Child = Ui.Row(4, by, _requester),
		};
		var times = Ui.Columns("*,Auto", _at, _length);
		times.Margin = new Thickness(0, 8, 0, 0);
		_progress = Ui.Stack(0, new Border {
			Height = 4, Background = Ui.Line, CornerRadius = new CornerRadius(2), Child = _fill,
		}, times);
		_progress.Margin = new Thickness(0, 22, 0, 0);

		var art = new Border {
			Width = 190, Height = 190, CornerRadius = new CornerRadius(6), ClipToBounds = true,
			Background = Ui.Bar, HorizontalAlignment = HorizontalAlignment.Center, Child = _art,
		};
		_title.Margin = new Thickness(0, 20, 0, 3);
		var stack = Ui.Stack(0, art, _title, _artist, _badge, _progress);
		stack.Width = BarWidth;
		stack.VerticalAlignment = VerticalAlignment.Center;
		stack.HorizontalAlignment = HorizontalAlignment.Center;
		stack.Margin = new Thickness(0, 12);
		Children.Add(stack);

		_timer.Tick += (_, _) => Tick();
		this.WhileShown(() => {
			SpotifyService.Instance.TrackChanged += OnTrack;
			Show(SpotifyService.Instance.CurrentTrack);
			_timer.Start();
		}, () => {
			SpotifyService.Instance.TrackChanged -= OnTrack;
			_timer.Stop();
		});
	}

	private void OnTrack(SpotifyTrackInfo? track) => Dispatcher.UIThread.Post(() => Show(track));

	private async void Show(SpotifyTrackInfo? track) {
		_title.Text  = track?.Title ?? "Nothing playing";
		_artist.Text = track?.Artist ?? "";
		var requester = track == null ? null : SongQueue.GetRequester(track.TrackId);
		_requester.Text = requester;
		_badge.IsVisible = !string.IsNullOrEmpty(requester);
		_progress.IsVisible = track != null;
		_length.Text = track == null ? "" : Format(track.DurationMs);
		Tick();

		var url = track?.AlbumArt ?? "";
		if (_cached?.Url == url) { _art.Source = _cached?.Image; return; }
		_art.Source = null;
		if (url == "") return;
		try {
			var bytes = await Http.GetByteArrayAsync(url);
			if (SpotifyService.Instance.CurrentTrack?.AlbumArt != url) return;
			var image = Bitmap.DecodeToWidth(new MemoryStream(bytes), 380);
			_cached = (url, image);
			_art.Source = image;
		}
		catch (Exception ex) { AppLogger.Instance.Debug($"Album art: {ex.Message}"); }
	}

	private void Tick() {
		var track = SpotifyService.Instance.CurrentTrack;
		if (track == null || track.DurationMs <= 0) return;
		if (track.IsPlaying) track.ProgressMs = Math.Min(track.ProgressMs + 1000, track.DurationMs);
		_fill.Width = BarWidth * track.ProgressMs / track.DurationMs;
		_at.Text = Format(track.ProgressMs);
	}

	public static string Format(int ms) {
		var t = TimeSpan.FromMilliseconds(ms);
		return t.TotalHours >= 1 ? $"{(int)t.TotalHours}:{t.Minutes:D2}:{t.Seconds:D2}" : $"{t.Minutes}:{t.Seconds:D2}";
	}
}

public class QueueView : DockPanel
{
	private static bool _requestsOnly = true;

	private readonly StackPanel _rows = new();
	private readonly TextBlock _count = Ui.Text("", "dim");
	private string _shown = "";
	private const string Widths = "44,1.3*,1*,0.8*,56,64";

	public QueueView() {
		var head = Ui.Columns("*,Auto,Auto", _count, Ui.Text("Requests only"),
			Ui.Switch("Requests only", _requestsOnly, v => { _requestsOnly = v; Render(); }));
		head.ColumnSpacing = 10;
		var titles = Ui.Columns(Widths, Ui.Text("#", "dim"), Ui.Text("Title", "dim"), Ui.Text("Artist", "dim"),
			Ui.Text("Requested by", "dim"), Ui.Text("Length", "dim"));
		titles.ColumnSpacing = 8;
		var top = Ui.Stack(10, head, Ui.Ruled(titles, 26));
		top.Margin = new Thickness(20, 16, 20, 0);
		SetDock(top, Dock.Top);
		Children.Add(top);
		var list = Ui.Scroll(_rows);
		list.Padding = new Thickness(20, 0, 20, 16);
		Children.Add(list);

		this.WhileShown(() => {
			SpotifyService.Instance.QueueChanged += OnQueue;
			SpotifyService.Instance.TrackChanged += OnTrack;
			Render();
		}, () => {
			SpotifyService.Instance.QueueChanged -= OnQueue;
			SpotifyService.Instance.TrackChanged -= OnTrack;
		});
	}

	private void OnQueue(List<SpotifyTrackInfo> _) => Dispatcher.UIThread.Post(Render);
	private void OnTrack(SpotifyTrackInfo? _) => Dispatcher.UIThread.Post(Render);

	private void Render() {
		var current = SpotifyService.Instance.CurrentTrack;
		var all = SpotifyService.Instance.Queue.Select((t, i) => (Pos: $"{i + 1}", Track: t));
		if (current != null) all = all.Prepend((Pos: "Now", Track: current));
		var rows = all.Select(x => (x.Pos, x.Track, By: SongQueue.GetRequester(x.Track.TrackId) ?? ""))
			.Where(x => !_requestsOnly || x.By != "").ToList();

		var key = $"{_requestsOnly}|{string.Join('|', rows.Select(r => $"{r.Pos}{r.Track.TrackId}{r.By}"))}";
		if (key == _shown) return;
		_shown = key;

		var n = rows.Count(r => r.By != "");
		_count.Text = n == 1 ? "1 request" : $"{n} requests";
		_rows.Children.Clear();
		foreach (var (pos, track, by) in rows) {
			var row = Ui.Columns(Widths, Ui.Text(pos, pos == "Now" ? "accent" : "dim"), Ui.Ellipsis(track.Title),
				Ui.Ellipsis(track.Artist, "dim"), Ui.Ellipsis(by == "" ? "–" : by, by == "" ? "dim" : "accent"),
				Ui.Text(NowPlayingView.Format(track.DurationMs), "dim"), BlockButton(track));
			row.ColumnSpacing = 8;
			_rows.Children.Add(Ui.Ruled(row, 38));
		}
		if (rows.Count == 0) {
			var none = Ui.Text(_requestsOnly ? "No requests waiting" : "Queue is empty", "dim");
			none.Margin = new Thickness(0, 14);
			_rows.Children.Add(none);
		}
	}

	private static Button BlockButton(SpotifyTrackInfo track) {
		var button = new Button { IsEnabled = !AppConfig.Instance.IsSongBlocked(track), Padding = new Thickness(4, 0) }
			.Class("bare").Named($"Block {track.Title}");
		button.Content = button.IsEnabled ? "Block" : "Blocked";
		button.Click += (_, _) => {
			AppConfig.Instance.BlockSong(track);
			ConfigSaver.Queue();
			button.IsEnabled = false;
			button.Content = "Blocked";
		};
		return button;
	}

}

public static class StatsView
{
	public static Control Build(MainWindow window) {
		var stats = RequestStats.Instance;
		var top = Ui.Columns("*,Auto", Ui.Text($"{stats.TotalRequests:N0} requests", "dim"),
			Ui.Button("Reset", () => window.Confirm("Reset stats?", "This clears every song and requester count.", "Reset", () => {
				stats.Reset();
				window.ShowTab("Stats");
			})));
		var lists = new TwoColumns(
			List("Songs", stats.TopSongs(15).Select(s => ($"{s.Artist} - {s.Title}", s.Count))),
			List("Requesters", stats.TopRequesters(15).Select(r => (r.Name, r.Count))));
		return Ui.Scroll(Ui.Stack(16, top, lists));
	}

	private static StackPanel List(string title, IEnumerable<(string Name, int Count)> items) {
		var heading = Ui.Text(title, "h");
		heading.Margin = new Thickness(0, 0, 0, 7);
		var p = Ui.Stack(0, Ui.Ruled(heading, 0));
		var n = 0;
		foreach (var (name, count) in items)
			p.Children.Add(Ui.Ruled(Ui.Columns("28,*,Auto", Ui.Text($"{++n}", "dim"), Ui.Ellipsis(name), Ui.Text($"{count:N0}", "accent"))));
		if (n == 0) {
			var none = Ui.Text("Nothing yet", "dim");
			none.Margin = new Thickness(0, 10);
			p.Children.Add(none);
		}
		return p;
	}
}

public static class GuideView
{
	public static Control Build(MainWindow window) {
		var uri  = $"http://127.0.0.1:{AppConfig.Instance.SpotifyCallbackPort}/callback/";
		var copy = new Button { Content = "Copy" };
		copy.Click += (_, _) => { Ui.Copy(copy, uri); copy.Content = "Copied"; };
		var code = new Border {
			Background = Ui.Bar, CornerRadius = new CornerRadius(4), Padding = new Thickness(10, 0),
			Child = new SelectableTextBlock { Text = uri, VerticalAlignment = VerticalAlignment.Center },
		};
		Button Go(string text, string page) => Ui.Button(text, () => window.ShowTab("Settings", page));

		var body = Ui.Stack(24,
			Ui.Rich("Follow these steps to connect Spotify and Twitch. Spotify needs a free developer app and Spotify Premium. Twitch just needs your channel name."),
			Part("Spotify", Ui.Steps(
				Ui.Stack(6,
					Ui.Rich("**Create a Spotify app.** Go to [developer.spotify.com/dashboard](https://developer.spotify.com/dashboard) and log in. Click **Create app**. Give it any name, then under **Redirect URIs** add:"),
					Ui.Row(8, code, copy),
					Ui.Rich("Set the API to **Web API** and save. If you change the sign-in port in Settings, Spotify, update this address too.")),
				Ui.Rich("**Paste your Client ID.** On your app dashboard, copy the **Client ID** and paste it into Settings, Spotify, Client ID."),
				Ui.Rich("**Connect.** In Settings, Spotify, click **Connect** and approve access in the browser.")),
				Go("Spotify settings", "Spotify")),
			Part("Twitch", Ui.Steps(
				Ui.Rich("**Set your channel name.** Enter your Twitch username in Settings, Twitch, Channel."),
				Ui.Rich("**Connect.** Click **Connect** in Settings, Twitch. Log in with your broadcaster account and approve."),
				Ui.Rich("**Optional: add a bot account.** Turn on **Use a bot account**, enter the bot's username, then click its **Connect** button and log in with that account.")),
				Go("Twitch settings", "Twitch")),
			Part("Song requests", Ui.Stack(8,
				Ui.Rich($"Once both are connected, viewers type **{AppConfig.Instance.TwSrCommandTrigger} song name** in chat and Vibes adds it to your Spotify queue."),
				Ui.Rich("Change the command and minimum level in Settings, Requests, and cooldowns and queue limits in Settings, Limits."),
				Ui.Rich("To use channel points, set **Accept from** to Channel points or Both, then create a reward or paste a reward ID.")),
				Go("Request settings", "Requests"), Go("Limits", "Limits")),
			Part("Queue page",
				Ui.Rich("Give viewers a live page of the queue, hosted free on your own Cloudflare account. The setup steps are on its settings page."),
				Go("Queue page setup", "Queue page")));
		body.MaxWidth = 700;
		body.HorizontalAlignment = HorizontalAlignment.Left;
		return Ui.Scroll(body);
	}

	private static Control Part(string title, Control content, params Control[] buttons) {
		var heading = Ui.Text(title, "h");
		heading.FontSize = 16;
		return Ui.Stack(10, heading, content, Ui.Row(8, buttons));
	}
}
