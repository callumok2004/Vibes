using System.Collections.ObjectModel;
using System.Collections.Specialized;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Threading;

namespace Vibes.UI;

public class LogsView : DockPanel
{
	private static readonly bool[] Shown = [true, true, true, true];
	private static readonly string[] Names = ["Debug", "Info", "Warning", "Error"];
	private static readonly IBrush[] Colours = [Ui.Brush(0xFFADADB8), Ui.Brush(0xFFB58CFF), Ui.Brush(0xFFFFC24D), Ui.Brush(0xFFFF8A7D)];
	private static readonly FontFamily Mono = new("Cascadia Mono,Consolas,Menlo,DejaVu Sans Mono,monospace");

	private readonly ObservableCollection<LogEntry> _items = [];
	private readonly ListBox _list;
	private readonly TextBox _search;

	public LogsView() {
		_search = Ui.Input("Search logs", "", _ => Refill(), "Search");
		var filters = Ui.Row(4);
		for (var i = 0; i < Names.Length; i++) {
			var n = i;
			var b = new Button { Content = Names[i] }.Class("sub");
			b.Classes.Set("on", Shown[n]);
			b.Click += (_, _) => { Shown[n] = !Shown[n]; b.Classes.Set("on", Shown[n]); Refill(); };
			filters.Children.Add(b);
		}
		var copy = new Button { Content = "Copy all" };
		copy.Click += (_, _) => { Ui.Copy(this, Join(_items)); copy.Content = "Copied"; };
		var bar = Ui.Columns("*,Auto,Auto", _search, filters, copy);
		bar.ColumnSpacing = 10;
		bar.Margin = new Thickness(20, 14, 20, 10);
		SetDock(bar, Dock.Top);
		Children.Add(bar);

		_list = new ListBox {
			ItemsSource = _items, SelectionMode = SelectionMode.Multiple, FontFamily = Mono, FontSize = 12.5,
			ItemTemplate = new FuncDataTemplate<LogEntry>((e, _) => e == null ? null : Row(e)),
		}.Class("log");
		ScrollViewer.SetHorizontalScrollBarVisibility(_list, Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled);
		_list.KeyDown += (_, e) => {
			if (e.Key != Key.C || (e.KeyModifiers & (KeyModifiers.Control | KeyModifiers.Meta)) == 0) return;
			CopySelected();
			e.Handled = true;
		};
		var menuCopy = new MenuItem { Header = "Copy" };
		menuCopy.Click += (_, _) => CopySelected();
		_list.ContextMenu = new ContextMenu { ItemsSource = new[] { menuCopy } };
		Children.Add(new Border {
			Child = _list, Background = Ui.Bar, BorderBrush = Ui.Line, BorderThickness = new Thickness(0, 1, 0, 0),
			Padding = new Thickness(0, 6, 0, 4),
		});

		this.WhileShown(() => {
			AppLogger.Instance.Entries.CollectionChanged += OnEntries;
			Refill();
		}, () => AppLogger.Instance.Entries.CollectionChanged -= OnEntries);
	}

	private static int Group(LogLevel l) => l switch {
		LogLevel.Verbose or LogLevel.Debug => 0, LogLevel.Information => 1, LogLevel.Warning => 2, _ => 3,
	};

	private static Control Row(LogEntry e) {
		var group = Group(e.Level);
		var text  = new TextBlock { Text = e.Message, TextWrapping = TextWrapping.Wrap };
		if (group >= 2) text.Foreground = Colours[group];
		var row = Ui.Columns("98,38,*",
			new TextBlock { Text = e.Timestamp.ToString("HH:mm:ss.ff"), Foreground = Colours[0] },
			new TextBlock { Text = e.LevelShort, Foreground = Colours[group] },
			text);
		row.Margin = new Thickness(10, 1);
		return row;
	}

	private bool Matches(LogEntry e) =>
		Shown[Group(e.Level)] &&
		(string.IsNullOrWhiteSpace(_search.Text) || e.Message.Contains(_search.Text.Trim(), StringComparison.OrdinalIgnoreCase));

	private void Refill() {
		_items.Clear();
		foreach (var e in AppLogger.Instance.Entries) if (Matches(e)) _items.Add(e);
		ScrollToEnd();
	}

	private void OnEntries(object? _, NotifyCollectionChangedEventArgs e) {
		if (e.Action == NotifyCollectionChangedAction.Remove && e.OldItems?[0] is LogEntry old) { _items.Remove(old); return; }
		if (e.Action != NotifyCollectionChangedAction.Add || e.NewItems?[0] is not LogEntry entry || !Matches(entry)) return;
		var follow = _list.Scroll is not { } s || s.Offset.Y + s.Viewport.Height >= s.Extent.Height - 40;
		_items.Add(entry);
		if (follow) ScrollToEnd();
	}

	private void ScrollToEnd() => Dispatcher.UIThread.Post(() => {
		if (_items.Count > 0) _list.ScrollIntoView(_items.Count - 1);
	}, DispatcherPriority.Background);

	private void CopySelected() {
		var picked = _items.Where(i => _list.SelectedItems!.Contains(i)).ToList();
		if (picked.Count > 0) Ui.Copy(this, Join(picked));
	}

	private static string Join(IEnumerable<LogEntry> entries) =>
		string.Join(Environment.NewLine, entries.Select(e => $"{e.Timestamp:HH:mm:ss.ff} [{e.LevelShort}] {e.Message}"));
}
