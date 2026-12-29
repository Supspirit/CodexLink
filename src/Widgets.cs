using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Media.Imaging;
using System.Windows.Automation;
using System.Windows.Controls.Primitives;

namespace CodexLink;

internal partial class Dashboard : Window
{
    internal static SolidColorBrush BrushOf(string hex)
    {
        var b = new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));
        b.Freeze();
        return b;
    }
    static readonly Brush Snow = BrushOf("#F9FFFC"), Accent = BrushOf("#0B745F"), Mint = BrushOf("#B7F3D4");
    bool dark;
    Brush Ink => BrushOf(dark ? "#EDF8F4" : "#183530");
    Brush Muted => BrushOf(dark ? "#B0CBC4" : "#546F68");
    Brush Paper => BrushOf(dark ? "#1B2E2C" : "#FFFFFF");
    Brush Back => BrushOf(dark ? "#10201E" : "#F3F6F5");
    Brush Edge => BrushOf(dark ? "#32504A" : "#DBE6E1");
    Brush Tint => BrushOf(dark ? "#204C40" : "#E2F3EC");
    Brush Strong => BrushOf(dark ? "#84E8BE" : "#0A715E");
    Brush Alert => BrushOf(dark ? "#FFDC9A" : "#8B5014");
    Brush Pale => BrushOf(dark ? "#473628" : "#FFF1D9");
    static T Space<T>(T item, double l = 0, double t = 0, double r = 0, double b = 0) where T : FrameworkElement
    {
        item.Margin = new Thickness(l, t, r, b);
        return item;
    }
    TextBlock Text(string content, double size = 14, Brush? fg = null, bool bold = false)
    {
        return new TextBlock { Text = content, FontSize = size, TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center, Foreground = fg ?? Ink, FontWeight = bold ? FontWeights.SemiBold : FontWeights.Normal };
    }
    TextBlock Glyph(string code, Brush? fg = null, double size = 17)
    {
        var t = Text(code, size, fg);
        t.FontFamily = new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets");
        t.TextWrapping = TextWrapping.NoWrap;
        return t;
    }
    static StackPanel Col(params UIElement[] items) => PanelOf(Orientation.Vertical, items);
    static StackPanel RowOf(params UIElement[] items) => PanelOf(Orientation.Horizontal, items);
    static StackPanel PanelOf(Orientation orientation, UIElement[] items)
    {
        var stack = new StackPanel { Orientation = orientation };
        foreach (var i in items)
            stack.Children.Add(i);
        return stack;
    }
    static Grid GridOf(string widths, params UIElement[] items)
    {
        var g = new Grid();
        int i = 0;
        foreach (string width in widths.Split(' '))
        {
            GridLength v = width == "A" ? GridLength.Auto : width.EndsWith("*") ? new GridLength(width == "*" ? 1 : int.Parse(width.Substring(0,width.Length-1)), GridUnitType.Star) : new GridLength(int.Parse(width));
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = v });
        }
        foreach (var item in items)
        {
            Grid.SetColumn(item, i++);
            g.Children.Add(item);
        }
        return g;
    }
    static Border Box(UIElement child, Brush fill, double padding = 0, double radius = 12, Brush? edge = null)
    {
        return new Border { Background = fill, BorderBrush = edge, BorderThickness = new Thickness(edge == null ? 0 : 1), Padding = new Thickness(padding), Child = child, CornerRadius = new CornerRadius(radius) };
    }
    Border Card(UIElement child, double pad = 20) => Box(child, Paper, pad, 15, Edge);
    Border Badge(string text, bool warn = false)
    {
        var h = Box(Text(text, 12, warn ? Alert : Strong, true), warn ? Pale : Tint, 0, 7);
        h.Padding = new Thickness(11, 5, 11, 5);
        h.VerticalAlignment = VerticalAlignment.Center;
        return h;
    }
    static ControlTemplate ButtonStyle()
    {
        var root = new FrameworkElementFactory(typeof(Border));
        root.SetValue(Border.CornerRadiusProperty, new CornerRadius(8));
        root.SetValue(Border.BackgroundProperty, new TemplateBindingExtension(BackgroundProperty));
        root.SetValue(Border.BorderBrushProperty, new TemplateBindingExtension(BorderBrushProperty));
        root.SetValue(Border.BorderThicknessProperty, new TemplateBindingExtension(BorderThicknessProperty));
        root.SetValue(Border.PaddingProperty, new TemplateBindingExtension(PaddingProperty));
        var host = new FrameworkElementFactory(typeof(ContentPresenter));
        host.SetValue(VerticalAlignmentProperty, VerticalAlignment.Center);
        host.SetValue(HorizontalAlignmentProperty, new TemplateBindingExtension(HorizontalContentAlignmentProperty));
        root.AppendChild(host);
        var t = new ControlTemplate(typeof(Button)) { VisualTree = root };
        foreach (var x in new[] { (IsMouseOverProperty, true, .79), (ButtonBase.IsPressedProperty, true, .62), (IsEnabledProperty, false, .48) })
        {
            var trigger = new Trigger { Property = x.Item1, Value = x.Item2 };
            trigger.Setters.Add(new Setter(OpacityProperty, x.Item3));
            t.Triggers.Add(trigger);
        }
        var focus = new Trigger { Property = IsKeyboardFocusedProperty, Value = true };
        focus.Setters.Add(new Setter(BorderBrushProperty, BrushOf("#3EAFF9")));
        t.Triggers.Add(focus);
        return t;
    }
    readonly ControlTemplate buttonStyle = ButtonStyle();
    Button Btn(string title, Action go, bool primary = false, string symbol = "", bool compact = false)
    {
        var b = new Button
        {
            Content = title,
            Template = buttonStyle,
            Foreground = primary ? Snow : Ink,
            Background = primary ? Accent : Paper,
            BorderBrush = primary ? Accent : Edge,
            BorderThickness = new Thickness(1),
            Padding = compact ? new Thickness(12, 6, 12, 6) : new Thickness(15, 10, 15, 10),
            MinHeight = compact ? 32 : 39,
            VerticalAlignment = VerticalAlignment.Center,
            HorizontalContentAlignment = HorizontalAlignment.Center,
            Cursor = Cursors.Hand,
            FontSize = 13,
            FontWeight = primary ? FontWeights.SemiBold : FontWeights.Normal
        };
        if (symbol.Length > 0)
            b.Content = RowOf(Space(Glyph(symbol, b.Foreground, 15), 0, 0, 8), Text(title, 13, b.Foreground, primary));
        AutomationProperties.SetName(b, title);
        b.Click += (s, e) => go();
        return b;
    }
    Border Notice(string h, string note, bool warn = false)
    {
        return Space(Box(GridOf("A *", Space(Glyph(warn ? "\uE7BA" : "\uEA18", warn ? Alert : Strong, 18), 0, 0, 10),
          Col(Text(h, 15, warn ? Alert : Strong, true), Space(Text(note, 13, Ink), 0, 6))), warn ? Pale : Tint, 13, 12), 0, 0, 0, 11);
    }
    FrameworkElement Chart(Summary log)
    {
        var g = new Grid { Height = 100 };
        for (int i = 0; i < 12; i++)
            g.ColumnDefinitions.Add(new ColumnDefinition());
        var peak = Math.Max(1, log.Bins.Max());
        for (int i = 0; i < 12; i++)
        {
            var n = log.Bins[i];
            var stack = Col(Text(n > 0 ? n.ToString() : "", 11, Muted), Space(new Border { Background = n > 0 ? Accent : Edge, Height = 2 + 72.0 * n / peak, CornerRadius = new CornerRadius(3) }, 2, 5, 2));
            stack.VerticalAlignment = VerticalAlignment.Bottom;
            stack.ToolTip = n + " 次重试";
            Grid.SetColumn(stack, i);
            g.Children.Add(stack);
        }
        return g;
    }
}
