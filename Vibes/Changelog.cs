namespace Vibes;

public static class Changelog
{
	public static readonly (string Version, string[] Changes)[] Entries = [
		("v2.0.0", [
			"Add annoying changelog popup",
			"New UI system to allow Linux support",
			"Add Linux support",
			"Switch to a native build: smaller download and lower memory use",
			"Block songs with a Spotify link",
			"Fix Twitch showing connected when the sign-in had expired",
			"Keep retrying when Twitch drops the connection",
		]),
	];

	public static string Latest => Entries[0].Version;
}
