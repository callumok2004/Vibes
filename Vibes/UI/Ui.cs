using System.Diagnostics;
using System.Text.RegularExpressions;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Immutable;
using Path = Avalonia.Controls.Shapes.Path;

namespace Vibes.UI;

public static partial class Ui
{
	public static readonly IBrush Line   = Brush(0xFF2D2D35);
	public static readonly IBrush Bar    = Brush(0xFF0E0E10);
	public static readonly IBrush Chip   = Brush(0xFF33333D);
	public static readonly IBrush Purple = Brush(0xFF9146FF);
	public static readonly IBrush Green  = Brush(0xFF1DB954);
	public static readonly IBrush Idle   = Brush(0xFF5A5A66);
	public static readonly IBrush Red    = Brush(0xFFFF8A7D);
	public static readonly IBrush Link   = Brush(0xFFC4A1FF);
	public static readonly IBrush White  = Brushes.White;

	private static readonly Cursor Hand = new(StandardCursorType.Hand);

	public static IBrush Brush(uint argb) => new ImmutableSolidColorBrush(argb);

	public static T Class<T>(this T c, params string[] names) where T : StyledElement {
		c.Classes.AddRange(names);
		return c;
	}

	public static T Col<T>(this T c, int column) where T : Control { Grid.SetColumn(c, column); return c; }

	public static T Named<T>(this T c, string name) where T : Control {
		Avalonia.Automation.AutomationProperties.SetName(c, name);
		return c;
	}

	public static TextBlock Text(string text, string? cls = null) {
		var t = new TextBlock { Text = text, VerticalAlignment = VerticalAlignment.Center };
		return cls == null ? t : t.Class(cls);
	}

	public static TextBlock Ellipsis(string text, string? cls = null) {
		var t = Text(text, cls);
		t.TextTrimming = TextTrimming.CharacterEllipsis;
		return t;
	}

	public static Button Button(object content, Action click, string? cls = null) {
		var b = new Button { Content = content };
		if (cls != null) b.Class(cls);
		b.Click += (_, _) => click();
		return b;
	}

	public static Button AsyncButton(string content, Func<Task> click, string? cls = null) {
		var b = new Button { Content = content };
		if (cls != null) b.Class(cls);
		b.Click += async (_, _) => {
			b.IsEnabled = false;
			try { await click(); }
			catch (Exception ex) { AppLogger.Instance.Error($"{content}: {ex.Message}"); }
			finally { b.IsEnabled = true; }
		};
		return b;
	}

	public static Path Icon(string data, double size = 16, double stroke = 1.3) => new() {
		Data = Geometry.Parse(data), Width = size, Height = size, Stretch = Stretch.Uniform,
		StrokeThickness = stroke, StrokeLineCap = PenLineCap.Round, StrokeJoin = PenLineJoin.Round,
		VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center,
	};

	public static StackPanel Row(double gap, params Control[] items) {
		var p = new StackPanel { Orientation = Orientation.Horizontal, Spacing = gap };
		p.Children.AddRange(items);
		return p;
	}

	public static StackPanel Stack(double gap, params Control[] items) {
		var p = new StackPanel { Spacing = gap };
		p.Children.AddRange(items);
		return p;
	}

	public static Grid Columns(string columns, params Control[] items) {
		var g = new Grid { ColumnDefinitions = ColumnDefinitions.Parse(columns) };
		for (var i = 0; i < items.Length; i++) g.Children.Add(items[i].Col(i));
		return g;
	}

	public static ScrollViewer Scroll(Control content) => new() {
		Content = content, Padding = new Thickness(20, 18, 20, 24),
		HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
	};

	public static Border Ruled(Control child, double minHeight = 34) => new() {
		Child = child, MinHeight = minHeight, BorderBrush = Line, BorderThickness = new Thickness(0, 0, 0, 1),
	};

	public static T WhileShown<T>(this T c, Action on, Action off) where T : Control {
		c.AttachedToVisualTree   += (_, _) => on();
		c.DetachedFromVisualTree += (_, _) => off();
		return c;
	}

	public static void Open(string url) {
		try { Process.Start(new ProcessStartInfo(url) { UseShellExecute = true }); }
		catch (Exception ex) { AppLogger.Instance.Warning($"Couldn't open {url}: {ex.Message}"); }
	}

	public static void Copy(Control from, string text) {
		if (TopLevel.GetTopLevel(from)?.Clipboard is { } clipboard) _ = clipboard.SetTextAsync(text);
	}

	public static ToggleButton Switch(string name, bool value, Action<bool> set) {
		var t = new ToggleButton { IsChecked = value }.Class("switch").Named(name);
		t.IsCheckedChanged += (_, _) => set(t.IsChecked == true);
		return t;
	}

	public static TextBox Input(string name, string value, Action<string> set, string placeholder = "", bool secret = false) {
		var t = new TextBox { Text = value, PlaceholderText = placeholder }.Named(name);
		if (secret) t.PasswordChar = '•';
		t.TextChanged += (_, _) => set(t.Text ?? "");
		return t;
	}

	public static TextBox Number(string name, Func<int> get, Action<int> set, int min = 0, int max = 1_000_000) {
		var t = new TextBox { Text = get().ToString(), Width = 84 }.Named(name);
		t.TextChanged += (_, _) => {
			if (int.TryParse(t.Text, out var v) && v >= min && v <= max && v != get()) set(v);
		};
		t.LostFocus += (_, _) => t.Text = get().ToString();
		t.KeyDown += (_, e) => {
			var step = e.Key == Key.Up ? 1 : e.Key == Key.Down ? -1 : 0;
			if (step == 0) return;
			set(Math.Clamp(get() + step, min, max));
			t.Text = get().ToString();
			e.Handled = true;
		};
		return t;
	}

	public static ComboBox Select(string name, string[] options, int selected, Action<int> set) {
		var c = new ComboBox {
			ItemsSource = options, SelectedIndex = selected, HorizontalAlignment = HorizontalAlignment.Stretch,
		}.Named(name);
		c.SelectionChanged += (_, _) => { if (c.SelectedIndex >= 0) set(c.SelectedIndex); };
		return c;
	}

	public static Button Help(string tip) {
		var b = new Button { Content = "?" }.Class("help").Named(tip);
		ToolTip.SetTip(b, new TextBlock { Text = tip, TextWrapping = TextWrapping.Wrap });
		b.Click += (_, _) => ToolTip.SetIsOpen(b, true);
		return b;
	}

	public static TextBlock Rich(string text) {
		var block = new TextBlock { TextWrapping = TextWrapping.Wrap, LineHeight = 22 }.Class("label");
		var links = new List<(int Start, int End, string Url)>();
		var length = 0;

		void Add(Run run) {
			block.Inlines!.Add(run);
			length += run.Text!.Length;
		}

		foreach (Match m in RichRegex().Matches(text)) {
			if (m.Groups["bold"].Success)
				Add(new Run(m.Groups["bold"].Value) { FontWeight = FontWeight.SemiBold, Foreground = White });
			else if (m.Groups["label"].Success) {
				links.Add((length, length + m.Groups["label"].Length, m.Groups["url"].Value));
				Add(new Run(m.Groups["label"].Value) { Foreground = Link });
			}
			else Add(new Run(m.Value));
		}
		if (links.Count == 0) return block;

		string? UrlAt(PointerEventArgs e) {
			var hit = block.TextLayout.HitTestPoint(e.GetPosition(block));
			if (!hit.IsInside) return null;
			return links.FirstOrDefault(l => hit.TextPosition >= l.Start && hit.TextPosition < l.End).Url;
		}
		block.Background = Brushes.Transparent;
		block.PointerMoved    += (_, e) => block.Cursor = UrlAt(e) != null ? Hand : Cursor.Default;
		block.PointerReleased += (_, e) => { if (UrlAt(e) is { } url) Open(url); };
		return block;
	}

	[GeneratedRegex(@"\*\*(?<bold>.+?)\*\*|\[(?<label>[^\]]+)\]\((?<url>[^)]+)\)|[^*\[]+|.")]
	private static partial Regex RichRegex();

	public static StackPanel Steps(params Control[] steps) {
		var p = new StackPanel { Spacing = 9 };
		for (var i = 0; i < steps.Length; i++) {
			var n = Text($"{i + 1}.", "dim");
			n.VerticalAlignment = VerticalAlignment.Top;
			n.LineHeight = 22;
			p.Children.Add(Columns("24,*", n, steps[i]));
		}
		return p;
	}
}

public class TwoColumns : Panel
{
	private const double Gap = 40, MinWidthForTwo = 620;
	private bool _stacked;

	public TwoColumns(Control left, Control right) => Children.AddRange([left, right]);

	protected override Size MeasureOverride(Size available) {
		_stacked = available.Width < MinWidthForTwo || !HasContent(Children[1]);
		var w = _stacked ? available.Width : (available.Width - Gap) / 2;
		foreach (var c in Children) c.Measure(new Size(w, double.PositiveInfinity));
		var (a, b) = (Children[0].DesiredSize.Height, Children[1].DesiredSize.Height);
		return new Size(available.Width, _stacked ? a + (a > 0 && b > 0 ? 22 : 0) + b : Math.Max(a, b));
	}

	protected override Size ArrangeOverride(Size size) {
		var (a, b) = (Children[0].DesiredSize.Height, Children[1].DesiredSize.Height);
		if (_stacked) {
			var w = Math.Min(size.Width, 620);
			Children[0].Arrange(new Rect(0, 0, w, a));
			Children[1].Arrange(new Rect(0, a + (a > 0 ? 22 : 0), w, b));
		}
		else {
			var w = (size.Width - Gap) / 2;
			Children[0].Arrange(new Rect(0, 0, w, a));
			Children[1].Arrange(new Rect(w + Gap, 0, w, b));
		}
		return size;
	}

	private static bool HasContent(Control c) => c is not Panel p || p.Children.Count > 0;
}
