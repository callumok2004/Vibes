using System.Text.Json;
using System.Text.Json.Serialization.Metadata;

namespace Vibes;

public static class AppPaths
{
	public static string DataDir { get; } =
		Environment.GetEnvironmentVariable("VIBES_DATA") is { Length: > 0 } dir
			? dir
			: Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Vibes");

	public static string File(string name) => Path.Combine(DataDir, name);

	public static T? ReadJson<T>(string path, JsonTypeInfo<T> type) {
		using var stream = System.IO.File.OpenRead(path);
		return JsonSerializer.Deserialize(stream, type);
	}

	public static void WriteJson<T>(string path, T value, JsonTypeInfo<T> type) {
		Directory.CreateDirectory(DataDir);
		var tmp = path + ".tmp";
		System.IO.File.WriteAllBytes(tmp, JsonSerializer.SerializeToUtf8Bytes(value, type));
		System.IO.File.Move(tmp, path, overwrite: true);
	}
}
