namespace Vibes;

public static class AppPaths
{
	public static string DataDir { get; } =
		Environment.GetEnvironmentVariable("VIBES_DATA") is { Length: > 0 } dir
			? dir
			: Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Vibes");

	public static string File(string name) => Path.Combine(DataDir, name);

	public static void WriteAtomic(string path, string text) {
		Directory.CreateDirectory(DataDir);
		var tmp = path + ".tmp";
		System.IO.File.WriteAllText(tmp, text);
		System.IO.File.Move(tmp, path, overwrite: true);
	}
}
