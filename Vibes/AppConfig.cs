using System.Text.Json;

namespace Vibes;

public class AppConfig
{
	public static AppConfig Instance { get; private set; } = new();

	// -- TWITCH ----------------------------------------------------------------
	public string TwitchChannel { get; set; } = "";
	public string BotAccountName { get; set; } = "";
	public bool UseBotAccount { get; set; } = false;
	public bool TwAutoConnect { get; set; } = true;
	public bool AnnounceInChat { get; set; } = true;
	public bool HideWhenOffline { get; set; } = true;

	// -- SPOTIFY ---------------------------------------------------------------
	public string SpotifyClientId { get; set; } = "";
	public string SpotifyClientSecret { get; set; } = "";
	public string SpotifyPlaylistId { get; set; } = "";
	public int SpotifyFetchRate { get; set; } = 2;
	public int SpotifyCallbackPort { get; set; } = 8888;
	public bool AddSrToPlaylist { get; set; } = false;
	public bool LimitSrToPlaylist { get; set; } = false;

	// -- SONG REQUESTS ---------------------------------------------------------
	public RequestMode RequestMode { get; set; } = RequestMode.ChatCommand;
	public bool TwSrCommand { get; set; } = true;
	public bool TwSrReward { get; set; } = false;
	public string TwSrCommandTrigger { get; set; } = "!sr";
	public string TwRewardId { get; set; } = "";
	public int TwSrUserLevel { get; set; } = (int)TwitchUserLevel.Viewer;
	public int TwSrCooldown { get; set; } = 5;
	public int TwSrPerUserCooldown { get; set; } = 0;
	public int MaxSongLength { get; set; } = 10;
	public int MaxQueueLength { get; set; } = 0;
	public bool BlockAllExplicitSongs { get; set; } = false;
	// Drop tracked requests when they disappear from the Spotify queue (e.g. removed directly in Spotify)
	public bool PruneRemovedFromSpotify { get; set; } = true;

	// Per user-level max requests (0 = unlimited)
	public int TwSrMaxReqViewer { get; set; } = 3;
	public int TwSrMaxReqFollower { get; set; } = 3;
	public int TwSrMaxReqSubscriber { get; set; } = 5;
	public int TwSrMaxReqSubscriberT2 { get; set; } = 5;
	public int TwSrMaxReqSubscriberT3 { get; set; } = 10;
	public int TwSrMaxReqVip { get; set; } = 5;
	public int TwSrMaxReqModerator { get; set; } = 0;
	public int TwSrMaxReqBroadcaster { get; set; } = 0;

	// Vote skip threshold
	public int VoteSkipCount { get; set; } = 5;

	public bool AutoFulfillOnSuccess { get; set; } = false;
	public bool AutoDenyOnFail       { get; set; } = false;

	// Refund channel points on these conditions
	public List<RefundCondition> RefundConditions { get; set; } = [
		RefundCondition.UserLevelTooLow,
		RefundCondition.UserBlocked,
		RefundCondition.SongUnavailable,
		RefundCondition.SongTooLong,
		RefundCondition.SongAlreadyInQueue,
		RefundCondition.TrackIsExplicit,
		RefundCondition.SongBlocked,
		RefundCondition.QueueLimitReached,
		RefundCondition.Cooldown,
		RefundCondition.UserCooldown,
		RefundCondition.MaxRequestsReached,
	];

	// -- BOT RESPONSES ---------------------------------------------------------
	// Placeholders: {user} {artist} {title} {song} {url} {pos} {ttp} {cd} {max} {level} {votes} {needed} {state} {vol}
	public string BotRespSuccess { get; set; } = "@{user} - {artist} - {title} added to queue at #{pos}!";
	public string BotRespError { get; set; } = "@{user} Something went wrong adding that song.";
	public string BotRespNoSong { get; set; } = "@{user} No song found for that search.";
	public string BotRespNotATrack { get; set; } = "@{user} Only track links work.";
	public string BotRespBlacklist { get; set; } = "@{user} That artist or song is blocked.";
	public string BotRespExplicit { get; set; } = "@{user} Explicit songs are not allowed.";
	public string BotRespTooLong { get; set; } = "@{user} Song is too long (max {max} min).";
	public string BotRespCooldown { get; set; } = "@{user} Requests are on cooldown. Try again in {cd}s.";
	public string BotRespUserCooldown { get; set; } = "@{user} You can request again in {cd}s.";
	public string BotRespMaxReq { get; set; } = "@{user} You've reached your max of {max} requests.";
	public string BotRespQueueFull { get; set; } = "@{user} The queue is full ({max} songs).";
	public string BotRespIsInQueue { get; set; } = "@{user} That song is already in the queue.";
	public string BotRespLevelTooLow { get; set; } = "@{user} You need to be at least {level} to request songs.";
	public string BotRespSong { get; set; } = "Now playing: {artist} - {title}{requester}";
	public string BotRespNext { get; set; } = "Up next: {artist} - {title} (requested by @{user})";
	public string BotRespPos { get; set; } = "@{user} Your song is at position #{pos} (~{ttp} min).";
	public string BotRespQueue { get; set; } = "Queue: {queue}";
	public string BotRespRemove { get; set; } = "@{user} Removed your request from the queue.";
	public string BotRespNoQueue { get; set; } = "The queue is empty.";
	public string BotRespSkip { get; set; } = "Skipped by @{user}.";
	public string BotRespVoteSkip { get; set; } = "@{user} voted to skip! ({votes}/{needed})";
	public string BotRespSongLike { get; set; } = "@{user} Added to liked songs!";
	public string BotRespToggleSr { get; set; } = "Song requests are now {state}.";
	public string BotRespVolume { get; set; } = "Volume set to {vol}%.";
	public string BotRespPlayPause { get; set; } = "Playback is now {state}.";

	// -- COMMANDS --------------------------------------------------------------
	public List<TwitchCommand> Commands { get; set; } = TwitchCommand.Defaults();

	// -- BLOCKLISTS ------------------------------------------------------------
	public List<string> BlockedArtists { get; set; } = [];
	public List<string> BlockedSongs { get; set; } = [];
	public List<BlockedTrack> BlockedTracks { get; set; } = [];
	public List<string> BlockedUsers { get; set; } = [];

	// -- CLOUDFLARE QUEUE PAGE -------------------------------------------------
	public bool   CloudflareQueueEnabled { get; set; } = false;
	public string CloudflareAccountId   { get; set; } = "";
	public string CloudflareWorkerName  { get; set; } = "vibes-queue";
	public string CloudflareWorkerUrl   { get; set; } = "";
	public string CloudflareCustomUrl   { get; set; } = "";

	public string CloudflareQueueUrl => !string.IsNullOrEmpty(CloudflareCustomUrl)
		? CloudflareCustomUrl.TrimEnd('/')
		: CloudflareWorkerUrl.TrimEnd('/');

	// -- APP SETTINGS ----------------------------------------------------------
	public bool StartWithWindows { get; set; } = false;
	public bool MinimizeToTray { get; set; } = true;
	public bool TrackStats { get; set; } = true;
	public int UpdateCheckHours { get; set; } = 1;
	public string LastSeenChangelog { get; set; } = "";

	public static bool IsFirstRun { get; private set; }

	public bool IsSongBlocked(SpotifyTrackInfo track) =>
		BlockedTracks.Any(b => b.Matches(track)) ||
		BlockedSongs.Any(s => track.Title.Contains(s, StringComparison.OrdinalIgnoreCase));

	public void BlockSong(SpotifyTrackInfo track) {
		if (BlockedTracks.Any(b => b.Matches(track))) return;
		BlockedTracks.Add(new BlockedTrack { TrackId = track.TrackId, Title = track.Title, Artist = track.Artist });
	}

	// -------------------------------------------------------------------------

	static readonly string ConfigPath = AppPaths.File("config.json");

	public static void Load() {
		IsFirstRun = !File.Exists(ConfigPath);
		if (IsFirstRun) return;
		try {
			var loaded = JsonSerializer.Deserialize<AppConfig>(File.ReadAllText(ConfigPath), JsonOpts);
			if (loaded == null) return;
			if (loaded.Commands.Count == 0)
				loaded.Commands = TwitchCommand.Defaults();
			else
				foreach (var cmd in TwitchCommand.Defaults().Where(d => loaded.Commands.All(c => c.CommandType != d.CommandType))) {
					cmd.IsEnabled = false;
					loaded.Commands.Add(cmd);
				}
			Instance = loaded;
		}
		catch (Exception ex) {
			try { File.Copy(ConfigPath, AppPaths.File("config.broken.json"), overwrite: true); } catch { }
			AppLogger.Instance.Error($"Settings could not be read, using defaults: {ex.Message}");
			Instance = new();
		}
	}

	public static void Save() {
		lock (_saveLock)
			AppPaths.WriteAtomic(ConfigPath, JsonSerializer.Serialize(Instance, JsonOpts));
	}

	static readonly Lock _saveLock = new();

	static readonly JsonSerializerOptions JsonOpts = new() { WriteIndented = true };
}
