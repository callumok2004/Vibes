using System.IO.Compression;
using System.Runtime.InteropServices;

namespace Vibes;

public static class NativeLibs
{
	public static void Load() {
		var assembly = typeof(NativeLibs).Assembly;
		using var stream = assembly.GetManifestResourceStream("natives.zip");
		if (stream == null) return;

		var root = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Vibes", "native");
		var dir  = Path.Combine(root, assembly.ManifestModule.ModuleVersionId.ToString("N"));
		if (!Directory.Exists(dir)) Extract(stream, root, dir);
		foreach (var file in Directory.GetFiles(dir, "*.dll")) NativeLibrary.Load(file);
	}

	private static void Extract(Stream zip, string root, string dir) {
		var tmp = $"{dir}.{Environment.ProcessId}";
		ZipFile.ExtractToDirectory(zip, tmp, overwriteFiles: true);
		try { Directory.Move(tmp, dir); }
		catch (IOException) when (Directory.Exists(dir)) { }

		foreach (var old in Directory.GetDirectories(root).Where(d => d != dir)) {
			try { Directory.Delete(old, recursive: true); }
			catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
		}
	}
}
