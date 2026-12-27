namespace Vibes;

public class SongRequestProcessor
{
	public static SongRequestProcessor Instance { get; } = new();

	public bool SrEnabled { get; private set; } = true;
	public event Action? SrEnabledChanged;

	private DateTime _lastGlobalSr = DateTime.MinValue;
	private readonly Dictionary<string, DateTime> _lastUserSr = new(StringComparer.OrdinalIgnoreCase);
	private readonly Dictionary<(CommandType Type, string User), DateTime> _lastCommandUse = [];
	private readonly HashSet<string> _voteSkipUsers = new(StringComparer.OrdinalIgnoreCase);

	private SongRequestProcessor() { }

	public void ResetVoteSkip() => _voteSkipUsers.Clear();

	// -- Entry point -----------------------------------------------------------

	public async Task HandleMessageAsync(TwitchChatMessage msg) {
		var cfg = AppConfig.Instance;

		// Check all enabled commands first
		foreach (var cmd in cfg.Commands.Where(c => c.IsEnabled)) {
			var triggers = cmd.Aliases.Select(a => a.Trim()).Prepend(cmd.Trigger.Trim());
			var matched = triggers.Any(t =>
				msg.Message.Equals(t, StringComparison.OrdinalIgnoreCase) ||
				msg.Message.StartsWith(t + " ", StringComparison.OrdinalIgnoreCase));
			if (!matched) continue;

			// Only worth a follower lookup if this command allows one of the two levels
			// but not the other.
			var followerMatters = cmd.AllowedUserLevels.Contains((int)TwitchUserLevel.Follower)
			                   != cmd.AllowedUserLevels.Contains((int)TwitchUserLevel.Viewer);
			var level = await GetUserLevel(msg, followerMatters);
			if (!cmd.AllowedUserLevels.Contains((int)level)) return;

			var cooldown = cmd.CooldownOr(cfg.CommandCooldown);
			var use      = (cmd.CommandType, cmd.IsPerUser() ? msg.Login : "");
			if (cooldown > 0 &&
			    _lastCommandUse.TryGetValue(use, out var lastUse) &&
			    (DateTime.Now - lastUse).TotalSeconds < cooldown)
				return;
			_lastCommandUse[use] = DateTime.Now;

			var matchedTrigger = triggers.First(t =>
				msg.Message.Equals(t, StringComparison.OrdinalIgnoreCase) ||
				msg.Message.StartsWith(t + " ", StringComparison.OrdinalIgnoreCase));
			var args = msg.Message.Length > matchedTrigger.Length
				? msg.Message[(matchedTrigger.Length + 1)..].Trim()
				: "";

			await HandleCommandAsync(cmd.CommandType, msg, args);
			return;
		}

		// Song request via chat command
		var mode = cfg.RequestMode;
		if (mode is RequestMode.ChatCommand or RequestMode.Both) {
			var srTrigger = cfg.TwSrCommandTrigger.Trim();
			if (msg.Message.StartsWith(srTrigger, StringComparison.OrdinalIgnoreCase)) {
				var query = msg.Message[srTrigger.Length..].Trim();
				if (!string.IsNullOrEmpty(query))
					await ProcessAsync(msg, query, SongRequestSource.Command);
				return;
			}
		}

		// Song request via channel reward
		if (mode is RequestMode.ChannelReward or RequestMode.Both) {
			if (!string.IsNullOrEmpty(msg.RewardId)) {
				var rewardId = cfg.TwRewardId.Trim();
				if (string.IsNullOrEmpty(rewardId) || rewardId == msg.RewardId) {
					var query = msg.Message.Trim();
					if (!string.IsNullOrEmpty(query))
						await ProcessAsync(msg, query, SongRequestSource.Reward);
				}
			}
		}
	}

	// -- Command dispatch ------------------------------------------------------

	private async Task HandleCommandAsync(CommandType type, TwitchChatMessage msg, string args) {
		var cfg   = AppConfig.Instance;
		var user  = msg.DisplayName;
		var login = msg.Login;

		switch (type) {
			case CommandType.Song: {
				var track = TwitchService.HideNowPlaying ? null : SpotifyService.Instance.CurrentTrack;
				if (track == null) { await ReplyAsync("Nothing is playing right now."); return; }
				var req = SongQueue.Pending.FirstOrDefault(r => r.TrackId == track.TrackId);
				var requester = req != null ? $", requested by @{req.Requester}" : "";
				await ReplyAsync(Format(cfg.BotRespSong, artist: track.Artist, title: track.Title, requester: requester,
					url: string.IsNullOrEmpty(track.TrackId) ? "" : $"https://open.spotify.com/track/{track.TrackId}"));
				break;
			}
			case CommandType.Next: {
				var next = SongQueue.Pending.FirstOrDefault();
				if (next == null) { await ReplyAsync(cfg.BotRespNoQueue); return; }
				await ReplyAsync(Format(cfg.BotRespNext, user: next.Requester, artist: next.Artist, title: next.Title));
				break;
			}
			case CommandType.Queue: {
				if (cfg.CloudflareQueueEnabled && !string.IsNullOrEmpty(cfg.CloudflareQueueUrl)) {
					await ReplyAsync(cfg.CloudflareQueueUrl);
					return;
				}
				var pending = SongQueue.Pending.Take(5).ToList();
				if (pending.Count == 0) { await ReplyAsync(cfg.BotRespNoQueue); return; }
				var list = string.Join(" | ", pending.Select((r, i) => $"#{i + 1} {r.Artist} - {r.Title}"));
				await ReplyAsync(Format(cfg.BotRespQueue, queue: list));
				break;
			}
			case CommandType.Position: {
				var idx = SongQueue.Pending.FindIndex(r =>
					r.Requester.Equals(user, StringComparison.OrdinalIgnoreCase));
				if (idx < 0) { await ReplyAsync(Format("@{user} You don't have a song in the queue.", user: user)); return; }
				var req = SongQueue.Pending[idx];
				var ttp = SongQueue.Pending.Take(idx)
					.Sum(r => r.DurationMs > 0 ? r.DurationMs : 210_000) / 60_000;
				if (SpotifyService.Instance.CurrentTrack is { } ct)
					ttp += (ct.DurationMs - ct.ProgressMs) / 60_000;
				await ReplyAsync(Format(cfg.BotRespPos, user: user, pos: idx + 1, ttp: (int)ttp));
				break;
			}
			case CommandType.Remove: {
				var req = SongQueue.Pending.FirstOrDefault(r =>
					r.Requester.Equals(user, StringComparison.OrdinalIgnoreCase));
				if (req == null) { await ReplyAsync(Format("@{user} You don't have a song in the queue.", user: user)); return; }
				SongQueue.Pending.Remove(req);
				await ReplyAsync(Format(cfg.BotRespRemove, user: user));
				break;
			}
			case CommandType.Skip: {
				_voteSkipUsers.Clear();
				await SpotifyService.Instance.SkipAsync();
				await ReplyAsync(Format(cfg.BotRespSkip, user: user));
				break;
			}
			case CommandType.Voteskip: {
				_voteSkipUsers.Add(login);
				var needed = cfg.VoteSkipCount;
				var votes  = _voteSkipUsers.Count;
				if (votes >= needed) {
					_voteSkipUsers.Clear();
					await SpotifyService.Instance.SkipAsync();
					await ReplyAsync(Format(cfg.BotRespSkip, user: user));
				} else {
					await ReplyAsync(Format(cfg.BotRespVoteSkip, user: user, votes: votes, needed: needed));
				}
				break;
			}
			case CommandType.Songlike: {
				var track = SpotifyService.Instance.CurrentTrack;
				if (track == null) return;
				await SpotifyService.Instance.LikeCurrentTrackAsync();
				await ReplyAsync(Format(cfg.BotRespSongLike, user: user));
				break;
			}
			case CommandType.BanSong: {
				var track = SpotifyService.Instance.CurrentTrack;
				if (track == null) return;
				cfg.BlockSong(track);
				AppConfig.Save();
				await SpotifyService.Instance.SkipAsync();
				await ReplyAsync($"Banned and skipped: {track.Artist} - {track.Title}");
				break;
			}
			case CommandType.ToggleSr: {
				SrEnabled = !SrEnabled;
				SrEnabledChanged?.Invoke();
				await ReplyAsync(Format(cfg.BotRespToggleSr, state: SrEnabled ? "enabled" : "disabled"));
				break;
			}
			case CommandType.Commands: {
				var triggers = cfg.Commands.Where(c => c.IsEnabled).Select(c => c.Trigger);
				await ReplyAsync("Commands: " + string.Join(", ", triggers));
				break;
			}
			case CommandType.Volume: {
				if (!int.TryParse(args.Trim().TrimEnd('%'), out var vol)) {
					await ReplyAsync(Format("@{user} Usage: set a volume 0-100.", user: user));
					return;
				}
				vol = Math.Clamp(vol, 0, 100);
				var ok = await SpotifyService.Instance.SetVolumeAsync(vol);
				if (!ok) { await ReplyAsync(Format(cfg.BotRespError, user: user)); return; }
				await ReplyAsync(Format(cfg.BotRespVolume, user: user, vol: vol));
				break;
			}
			case CommandType.PlayPause: {
				var playing = SpotifyService.Instance.CurrentTrack?.IsPlaying ?? false;
				var ok = await SpotifyService.Instance.SetPlayingAsync(!playing);
				if (!ok) { await ReplyAsync(Format(cfg.BotRespError, user: user)); return; }
				await ReplyAsync(Format(cfg.BotRespPlayPause, user: user, state: !playing ? "playing" : "paused"));
				break;
			}
		}
	}

	// -- Core validation + queue -----------------------------------------------

	private static bool IsSameSong(string trackIdA, string artistA, string titleA,
	                               string trackIdB, string artistB, string titleB) =>
		trackIdA == trackIdB ||
		(titleA.Equals(titleB, StringComparison.OrdinalIgnoreCase) &&
		 artistA.Equals(artistB, StringComparison.OrdinalIgnoreCase));

	private static bool IsAlreadyQueued(SpotifyTrackInfo track) {
		if (SongQueue.Pending.Any(r => !r.IsPlayed &&
		        IsSameSong(r.TrackId, r.Artist, r.Title, track.TrackId, track.Artist, track.Title)))
			return true;

		var current = SpotifyService.Instance.CurrentTrack;
		if (current != null &&
		    IsSameSong(current.TrackId, current.Artist, current.Title, track.TrackId, track.Artist, track.Title))
			return true;

		// Songs queued directly in Spotify (not through a request) aren't tracked in SongQueue
		return SpotifyService.Instance.Queue.Any(t =>
			IsSameSong(t.TrackId, t.Artist, t.Title, track.TrackId, track.Artist, track.Title));
	}

	private async Task ProcessAsync(TwitchChatMessage msg, string query, SongRequestSource source) {
		var cfg   = AppConfig.Instance;
		var user  = msg.DisplayName;
		var login = msg.Login;

		if (!SrEnabled) return;

		bool isReward = source == SongRequestSource.Reward;

		async Task Refund(RefundCondition cond) {
			if (!isReward || !cfg.AutoDenyOnFail || !cfg.RefundConditions.Contains(cond)) return;
			AppLogger.Instance.Information($"Refunding redemption for {user}: {cond}");
			await TwitchService.Instance.ManageRedemptionAsync(msg.RewardId, login, query, fulfill: false);
		}

		async Task Fulfill() {
			if (!isReward || !cfg.AutoFulfillOnSuccess) return;
			AppLogger.Instance.Information($"Fulfilling redemption for {user}");
			await TwitchService.Instance.ManageRedemptionAsync(msg.RewardId, login, query, fulfill: true);
		}

		// Blocked user
		if (cfg.BlockedUsers.Any(u => u.Equals(login, StringComparison.OrdinalIgnoreCase))) {
			await ReplyAsync(Format(cfg.BotRespBlacklist, user: user));
			await Refund(RefundCondition.UserBlocked);
			return;
		}

		// User level. The follower lookup only changes the outcome if followers are
		// gated differently from viewers - either by the minimum level, or by the
		// per-user request cap below.
		var followerMatters = cfg.TwSrUserLevel == (int)TwitchUserLevel.Follower
		                   || cfg.TwSrMaxReqFollower != cfg.TwSrMaxReqViewer;
		var level = await GetUserLevel(msg, followerMatters);
		if ((int)level < cfg.TwSrUserLevel) {
			await ReplyAsync(Format(cfg.BotRespLevelTooLow, user: user,
				level: LevelName((TwitchUserLevel)cfg.TwSrUserLevel)));
			await Refund(RefundCondition.UserLevelTooLow);
			return;
		}

		var now = DateTime.Now;

		// Global cooldown
		if (cfg.TwSrCooldown > 0) {
			var remaining = cfg.TwSrCooldown - (now - _lastGlobalSr).TotalSeconds;
			if (remaining > 0) {
				await ReplyAsync(Format(cfg.BotRespCooldown, user: user, cd: (int)Math.Ceiling(remaining)));
				await Refund(RefundCondition.Cooldown);
				return;
			}
		}

		// Per-user cooldown
		if (cfg.TwSrPerUserCooldown > 0 && _lastUserSr.TryGetValue(login, out var lastUser)) {
			var remaining = cfg.TwSrPerUserCooldown - (now - lastUser).TotalSeconds;
			if (remaining > 0) {
				await ReplyAsync(Format(cfg.BotRespUserCooldown, user: user, cd: (int)Math.Ceiling(remaining)));
				await Refund(RefundCondition.UserCooldown);
				return;
			}
		}

		// Per-user max requests
		var maxReq = GetMaxRequests(level, cfg);
		if (maxReq > 0) {
			var count = SongQueue.Pending.Count(r =>
				r.Requester.Equals(user, StringComparison.OrdinalIgnoreCase) && !r.IsPlayed);
			if (count >= maxReq) {
				await ReplyAsync(Format(cfg.BotRespMaxReq, user: user, max: maxReq));
				await Refund(RefundCondition.MaxRequestsReached);
				return;
			}
		}

		// Queue length cap
		if (cfg.MaxQueueLength > 0 && SongQueue.Pending.Count(r => !r.IsPlayed) >= cfg.MaxQueueLength) {
			await ReplyAsync(Format(cfg.BotRespQueueFull, user: user, max: cfg.MaxQueueLength));
			await Refund(RefundCondition.QueueLimitReached);
			return;
		}

		// Resolve query - URL/URI or search term
		var (isSpotifyLink, trackId) = ParseSpotifyLink(query);
		if (isSpotifyLink && trackId == null) {
			await ReplyAsync(Format(cfg.BotRespNotATrack, user: user));
			await Refund(RefundCondition.SongUnavailable);
			return;
		}

		SpotifyTrackInfo? track;
		if (trackId != null)
			track = await SpotifyService.Instance.GetTrackAsync(trackId);
		else
			track = await SpotifyService.Instance.SearchTrackAsync(query);

		if (track == null || string.IsNullOrEmpty(track.TrackId)) {
			await ReplyAsync(Format(cfg.BotRespNoSong, user: user));
			await Refund(RefundCondition.SongUnavailable);
			return;
		}

		// Blocked artist / song
		if (cfg.BlockedArtists.Any(a => track.Artist.Contains(a, StringComparison.OrdinalIgnoreCase)) ||
		    cfg.IsSongBlocked(track)) {
			await ReplyAsync(Format(cfg.BotRespBlacklist, user: user));
			await Refund(RefundCondition.SongBlocked);
			return;
		}

		// Explicit
		if (cfg.BlockAllExplicitSongs && track.IsExplicit) {
			await ReplyAsync(Format(cfg.BotRespExplicit, user: user));
			await Refund(RefundCondition.TrackIsExplicit);
			return;
		}

		// Song length
		if (cfg.MaxSongLength > 0 && track.DurationMs > cfg.MaxSongLength * 60_000) {
			await ReplyAsync(Format(cfg.BotRespTooLong, user: user, max: cfg.MaxSongLength));
			await Refund(RefundCondition.SongTooLong);
			return;
		}

		// Already queued
		if (IsAlreadyQueued(track)) {
			await ReplyAsync(Format(cfg.BotRespIsInQueue, user: user));
			await Refund(RefundCondition.SongAlreadyInQueue);
			return;
		}

		// Add to Spotify queue
		var ok = await SpotifyService.Instance.AddToQueueAsync(track.TrackId);
		if (!ok) {
			await ReplyAsync(Format(cfg.BotRespError, user: user));
			await Refund(RefundCondition.SongUnavailable);
			return;
		}

		SongQueue.Add(new RequestObject {
			TrackId     = track.TrackId,
			Title       = track.Title,
			Artist      = track.Artist,
			AlbumCover  = track.AlbumArt,
			DurationMs  = track.DurationMs,
			Requester   = user,
			Source      = source,
		});

		_lastGlobalSr      = now;
		_lastUserSr[login] = now;

		var pos = SongQueue.Pending.Count(r => !r.IsPlayed);
		await ReplyAsync(Format(cfg.BotRespSuccess,
			user: user, artist: track.Artist, title: track.Title, pos: pos));

		if (cfg.TrackStats) RequestStats.Instance.Record(track, user);

		AppLogger.Instance.Information($"SR: {user} -> {track.Artist} - {track.Title} (#{pos})");
		await Fulfill();
	}

	// -- Helpers ---------------------------------------------------------------

	private static Task ReplyAsync(string msg) =>
		AppConfig.Instance.AnnounceInChat
			? TwitchService.Instance.SendMessageAsync(msg)
			: Task.CompletedTask;

	// Everything above Follower comes from the chat badges. Twitch has no follower
	// badge, so Follower needs a Helix lookup - only done when the caller actually
	// treats followers differently from plain viewers.
	private static async Task<TwitchUserLevel> GetUserLevel(TwitchChatMessage msg, bool checkFollower) {
		var badges = msg.Tags.GetValueOrDefault("badges") ?? "";
		if (badges.Contains("broadcaster"))     return TwitchUserLevel.Broadcaster;
		if (badges.Contains("moderator"))       return TwitchUserLevel.Moderator;
		if (badges.Contains("vip"))             return TwitchUserLevel.Vip;
		if (badges.Contains("subscriber/3000")) return TwitchUserLevel.SubscriberT3;
		if (badges.Contains("subscriber/2000")) return TwitchUserLevel.SubscriberT2;
		if (badges.Contains("subscriber"))      return TwitchUserLevel.Subscriber;

		if (checkFollower &&
		    await TwitchService.Instance.IsFollowerAsync(msg.Tags.GetValueOrDefault("user-id") ?? ""))
			return TwitchUserLevel.Follower;

		return TwitchUserLevel.Viewer;
	}

	private static int GetMaxRequests(TwitchUserLevel level, AppConfig cfg) => level switch {
		TwitchUserLevel.Broadcaster  => cfg.TwSrMaxReqBroadcaster,
		TwitchUserLevel.Moderator    => cfg.TwSrMaxReqModerator,
		TwitchUserLevel.Vip          => cfg.TwSrMaxReqVip,
		TwitchUserLevel.SubscriberT3 => cfg.TwSrMaxReqSubscriberT3,
		TwitchUserLevel.SubscriberT2 => cfg.TwSrMaxReqSubscriberT2,
		TwitchUserLevel.Subscriber   => cfg.TwSrMaxReqSubscriber,
		TwitchUserLevel.Follower     => cfg.TwSrMaxReqFollower,
		_                            => cfg.TwSrMaxReqViewer,
	};

	private static string LevelName(TwitchUserLevel level) => level switch {
		TwitchUserLevel.Broadcaster  => "Broadcaster",
		TwitchUserLevel.Moderator    => "Moderator",
		TwitchUserLevel.Vip          => "VIP",
		TwitchUserLevel.SubscriberT3 => "Tier 3 Subscriber",
		TwitchUserLevel.SubscriberT2 => "Tier 2 Subscriber",
		TwitchUserLevel.Subscriber   => "Subscriber",
		TwitchUserLevel.Follower     => "Follower",
		_                            => "Viewer",
	};

	// IsSpotifyLink separates "not a link, search for it" from "a Spotify link that
	// isn't a track" - the latter must be rejected, since searching for an album URL
	// returns an arbitrary track.
	public static (bool IsSpotifyLink, string? TrackId) ParseSpotifyLink(string query) {
		var q = query.Trim();

		if (q.StartsWith("spotify:", StringComparison.OrdinalIgnoreCase)) {
			if (!q.StartsWith("spotify:track:", StringComparison.OrdinalIgnoreCase)) return (true, null);
			var id = q["spotify:track:".Length..].Split('?')[0].Trim();
			return (true, id.Length > 0 ? id : null);
		}

		if (!q.StartsWith("http", StringComparison.OrdinalIgnoreCase)) return (false, null);
		if (!Uri.TryCreate(q, UriKind.Absolute, out var uri)) return (false, null);
		if (!uri.Host.Equals("open.spotify.com", StringComparison.OrdinalIgnoreCase) &&
		    !uri.Host.Equals("spotify.link", StringComparison.OrdinalIgnoreCase)) return (false, null);

		var segments = uri.AbsolutePath.Split('/', StringSplitOptions.RemoveEmptyEntries);
		if (segments.Length >= 2 && segments[^2].Equals("track", StringComparison.OrdinalIgnoreCase))
			return (true, segments[^1]);
		return (true, null);
	}

	private static string Format(string template,
		string user = "", string artist = "", string title = "", string queue = "",
		string state = "", string level = "", string requester = "", string url = "",
		int pos = 0, int cd = 0, int max = 0, int ttp = 0, int votes = 0, int needed = 0, int vol = 0) {
		return template
			.Replace("{user}",      user)
			.Replace("{artist}",    artist)
			.Replace("{title}",     title)
			.Replace("{song}",      string.IsNullOrEmpty(artist) ? title : $"{artist} - {title}")
			.Replace("{queue}",     queue)
			.Replace("{state}",     state)
			.Replace("{level}",     level)
			.Replace("{requester}", requester)
			.Replace("{url}",       url)
			.Replace("{pos}",       pos.ToString())
			.Replace("{cd}",        cd.ToString())
			.Replace("{max}",       max.ToString())
			.Replace("{ttp}",       ttp.ToString())
			.Replace("{votes}",     votes.ToString())
			.Replace("{needed}",    needed.ToString())
			.Replace("{vol}",       vol.ToString());
	}
}
