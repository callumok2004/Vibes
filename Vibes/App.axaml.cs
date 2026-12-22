using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Vibes.UI;

namespace Vibes;

public class App : Application
{
	public override void Initialize() => AvaloniaXamlLoader.Load(this);

	public override void OnFrameworkInitializationCompleted() {
		if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop) {
			AppConfig.Load();
			Credentials.Load();
			RequestStats.Load();
			desktop.ShutdownMode = ShutdownMode.OnMainWindowClose;
			desktop.MainWindow = new MainWindow();
			desktop.Exit += (_, _) => ConfigSaver.Flush();
			BotHost.Start();
		}
		base.OnFrameworkInitializationCompleted();
	}
}
