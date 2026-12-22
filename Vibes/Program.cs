using Avalonia;

namespace Vibes;

static class Program
{
	[STAThread]
	public static void Main(string[] args) {
		NativeLibs.Load();
		BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);
	}

	public static AppBuilder BuildAvaloniaApp() =>
		AppBuilder.Configure<App>().UsePlatformDetect();
}
