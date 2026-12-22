using Microsoft.Win32;

namespace Vibes;

public static class StartupEntry
{
	public static void Apply(bool enable) {
		try {
			var exe = Environment.ProcessPath ?? "";
			if (string.IsNullOrEmpty(exe) ||
			    Path.GetFileNameWithoutExtension(exe).Equals("dotnet", StringComparison.OrdinalIgnoreCase))
				exe = Path.Combine(AppContext.BaseDirectory, OperatingSystem.IsWindows() ? "Vibes.exe" : "Vibes");
			if (enable && !File.Exists(exe)) {
				AppLogger.Instance.Warning($"Start on login: app not found at {exe}");
				return;
			}

			if (OperatingSystem.IsWindows()) {
				using var key = Registry.CurrentUser.CreateSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Run");
				if (enable) key.SetValue("Vibes", $"\"{exe}\"");
				else        key.DeleteValue("Vibes", throwOnMissingValue: false);
				return;
			}

			var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
			if (OperatingSystem.IsMacOS())
				WriteOrDelete(enable, Path.Combine(home, "Library", "LaunchAgents", "com.vibes.app.plist"), $"""
					<?xml version="1.0" encoding="UTF-8"?>
					<!DOCTYPE plist PUBLIC "-//Apple//DTD PLIST 1.0//EN" "http://www.apple.com/DTDs/PropertyList-1.0.dtd">
					<plist version="1.0"><dict>
						<key>Label</key><string>com.vibes.app</string>
						<key>ProgramArguments</key><array><string>{System.Security.SecurityElement.Escape(exe)}</string></array>
						<key>RunAtLoad</key><true/>
					</dict></plist>
					""");
			else
				WriteOrDelete(enable, Path.Combine(
					Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "autostart", "vibes.desktop"), $"""
					[Desktop Entry]
					Type=Application
					Name=Vibes
					Exec="{exe}"
					""");
		}
		catch (Exception ex) {
			AppLogger.Instance.Warning($"Start on login failed: {ex.Message}");
		}
	}

	private static void WriteOrDelete(bool enable, string path, string content) {
		if (!enable) { File.Delete(path); return; }
		Directory.CreateDirectory(Path.GetDirectoryName(path)!);
		File.WriteAllText(path, content);
	}
}
