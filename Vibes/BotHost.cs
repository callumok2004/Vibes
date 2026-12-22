namespace Vibes;

public static class BotHost
{
	private static string? _lastTrackId;

	public static void Start() {
		var spotify = SpotifyService.Instance;
		var twitch  = TwitchService.Instance;

		spotify.TrackChanged += OnTrackChanged;
		spotify.TrackChanged += _ => CloudflareService.Instance.SchedulePush();
		spotify.QueueChanged += _ => CloudflareService.Instance.SchedulePush();
		twitch.LiveStatusChanged += _ => CloudflareService.Instance.SchedulePush();
		twitch.MessageReceived += msg => _ = SongRequestProcessor.Instance.HandleMessageAsync(msg);

		if (AppConfig.Instance.TwAutoConnect && twitch.IsAuthorized) _ = ConnectTwitchAsync();
		if (spotify.IsAuthorized) spotify.StartPolling();
		AppLogger.Instance.Information("Vibes started");
	}

	public static async Task<bool> ConnectTwitchAsync() {
		try {
			await TwitchService.Instance.ConnectAsync();
			return true;
		}
		catch (Exception ex) {
			AppLogger.Instance.Error($"Twitch connect failed: {ex.Message}");
			return false;
		}
	}

	private static void OnTrackChanged(SpotifyTrackInfo? track) {
		if (track == null) return;
		if (_lastTrackId != null && _lastTrackId != track.TrackId) {
			SongQueue.MarkPlayed(_lastTrackId);
			SongRequestProcessor.Instance.ResetVoteSkip();
		}
		_lastTrackId = track.TrackId;
	}
}
