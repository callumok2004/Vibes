using Avalonia.Threading;

namespace Vibes.UI;

public static class ConfigSaver
{
	private static DispatcherTimer? _timer;

	public static void Queue() {
		if (_timer == null) {
			_timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(400) };
			_timer.Tick += (_, _) => Flush();
		}
		_timer.Stop();
		_timer.Start();
	}

	public static void Flush() {
		if (_timer is not { IsEnabled: true }) return;
		_timer.Stop();
		try {
			AppConfig.Save();
			Credentials.Save();
		}
		catch (Exception ex) {
			AppLogger.Instance.Error($"Couldn't save settings: {ex.Message}");
		}
	}
}
