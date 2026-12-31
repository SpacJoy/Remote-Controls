using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace RemoteControls.Gui.UI;

/// <summary>WPF 没有内置 NumericUpDown，这里做一个带上下箭头的整数输入框（对应 Python 的 ttk.Spinbox）。</summary>
public sealed class NumericBox : UserControl
{
    private readonly TextBox _tb;
    private int _value;
    public int Minimum { get; set; }
    public int Maximum { get; set; } = 100;

    public NumericBox()
    {
        _tb = new TextBox
        {
            Width = 58,
            TextAlignment = TextAlignment.Center,
            Padding = new Thickness(4, 0, 4, 0),
            Margin = new Thickness(0)
        };
        _tb.Text = "0";
        _tb.LostFocus += (_, _) => CommitText();
        _tb.KeyDown += (_, e) =>
        {
            if (e.Key == Key.Enter) { CommitText(); e.Handled = true; }
            else if (e.Key == Key.Up) { Step(1); e.Handled = true; }
            else if (e.Key == Key.Down) { Step(-1); e.Handled = true; }
        };
        _tb.PreviewTextInput += (_, e) =>
        {
            foreach (var ch in e.Text) if (!char.IsDigit(ch)) e.Handled = true;
        };
        var btnStyle = (Style)Application.Current.FindResource("BaseButton");
        var up = MakeArrow("▲", btnStyle);
        var down = MakeArrow("▼", btnStyle);
        up.Click += (_, _) => Step(1);
        down.Click += (_, _) => Step(-1);
        var sp = new StackPanel { Orientation = Orientation.Vertical, Margin = new Thickness(3, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
        sp.Children.Add(up);
        sp.Children.Add(down);
        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        Grid.SetColumn(_tb, 0);
        Grid.SetColumn(sp, 1);
        grid.Children.Add(_tb);
        grid.Children.Add(sp);
        Content = grid;
        VerticalAlignment = VerticalAlignment.Center;
    }

    private static Button MakeArrow(string glyph, Style baseStyle)
    {
        var b = new Button
        {
            Content = glyph,
            Width = 22,
            Height = 15,
            MinHeight = 0,
            Padding = new Thickness(0),
            FontSize = 7,
            Margin = new Thickness(0, 0, 0, 1),
            BorderThickness = new Thickness(0),
            Background = Brushes.Transparent,
            Foreground = ThemeManager.GetBrush("MutedBrush"),
            Style = baseStyle,
            Focusable = false
        };
        return b;
    }

    public int Value
    {
        get
        {
            CommitTextInternal();
            return _value;
        }
        set
        {
            _value = value;
            _tb.Text = value.ToString(CultureInfo.InvariantCulture);
        }
    }

    private void CommitTextInternal()
    {
        if (int.TryParse(_tb.Text.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var v))
        {
            _value = v;
        }
        else
        {
            _tb.Text = _value.ToString(CultureInfo.InvariantCulture);
        }
    }

    private void CommitText()
    {
        CommitTextInternal();
        if (_value < Minimum) _value = Minimum;
        if (_value > Maximum) _value = Maximum;
        _tb.Text = _value.ToString(CultureInfo.InvariantCulture);
    }

    private void Step(int delta)
    {
        CommitTextInternal();
        _value += delta;
        if (_value < Minimum) _value = Minimum;
        if (_value > Maximum) _value = Maximum;
        _tb.Text = _value.ToString(CultureInfo.InvariantCulture);
    }

    public void SetEnabled(bool enabled)
    {
        _tb.IsEnabled = enabled;
        IsEnabled = enabled;
    }
}
