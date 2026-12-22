using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;

namespace Vibes.UI;

public class RewardDialog : StackPanel
{
	public RewardDialog(MainWindow window, CustomReward? existing, Action<CustomReward> done) {
		Spacing = 12;
		Width = 320;

		var title  = new TextBox { Text = existing?.Title ?? "Song Request" };
		var cost   = new TextBox { Text = (existing?.Cost ?? 500).ToString() };
		var prompt = new TextBox { Text = existing?.Prompt ?? "Enter a song name or Spotify link" };
		var needsText = existing == null || existing.Prompt != "";
		var error  = new TextBlock { TextWrapping = TextWrapping.Wrap, Foreground = Ui.Red, IsVisible = false };

		void Fail(string msg) { error.Text = msg; error.IsVisible = true; }

		var save = Ui.AsyncButton(existing == null ? "Create" : "Save", async () => {
			error.IsVisible = false;
			var name = title.Text?.Trim() ?? "";
			if (name == "") { Fail("Enter a reward name."); return; }
			if (!int.TryParse(cost.Text?.Trim(), out var price) || price < 1) { Fail("Cost must be a whole number of at least 1."); return; }
			var text = prompt.Text?.Trim() ?? "";
			var result = existing == null
				? await TwitchService.Instance.CreateRewardAsync(name, price, text, needsText)
				: await TwitchService.Instance.UpdateRewardAsync(existing.Id, name, price, text, needsText);
			if (!result.Success || result.Reward == null) { Fail(result.Message); return; }
			window.CloseDialog();
			done(result.Reward);
		}, "accent");

		var heading = Ui.Text("Channel point reward", "h");
		heading.FontSize = 15;
		var buttons = Ui.Row(8, Ui.Button("Cancel", window.CloseDialog), save);
		buttons.HorizontalAlignment = HorizontalAlignment.Right;
		Children.AddRange([
			heading,
			Ui.Stack(5, Ui.Text("Name", "label"), title),
			Ui.Stack(5, Ui.Text("Cost", "label"), cost),
			Ui.Stack(5, Ui.Text("Prompt", "label"), prompt),
			Ui.Columns("*,Auto", Ui.Text("Viewers must enter text", "label"),
				Ui.Switch("Viewers must enter text", needsText, v => needsText = v)),
			error, buttons,
		]);
	}
}
