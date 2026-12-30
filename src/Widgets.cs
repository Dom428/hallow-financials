// Hallow Financials - small building blocks on top of Ui.cs: a drop-down picker (a button + the themed menu, so it follows light /
// dark), password boxes, labelled fields, money and stat tiles, legends and simple tables. No colours here - only theme keys.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;

namespace HallowFinancials
{
    public static class W
    {
        // a picker: shows the chosen label; a click opens the list
        public static Button Pick(IList<string[]> options, string selected, Action<string> changed, double width = 200)
        {
            var b = new Button { Style = Ui.S("Picker"), HorizontalContentAlignment = HorizontalAlignment.Stretch, Width = width, Margin = new Thickness(0, 0, 8, 0) };
            Action<string> show = id =>
            {
                var o = options.FirstOrDefault(x => x[0] == id);
                var dp = new DockPanel { Width = Math.Max(40, width - 24) };
                var arrow = Icons.Make("chevron-down", 10, Ui.R("Muted")); DockPanel.SetDock(arrow, Dock.Right); dp.Children.Add(arrow);
                dp.Children.Add(new TextBlock { Text = o == null ? "Choose..." : o[1], TextTrimming = TextTrimming.CharacterEllipsis });
                b.Content = dp; b.Tag = id; AutomationProperties.SetName(b, o == null ? "Choose" : o[1]);
            };
            show(selected);
            b.Click += (s, e) =>
            {
                var m = new ContextMenu { PlacementTarget = b, Placement = PlacementMode.Bottom };
                foreach (var o in options)
                {
                    var oo = o; var mi = new MenuItem { Header = o[1], FontWeight = o[0] == (string)b.Tag ? FontWeights.SemiBold : FontWeights.Normal };
                    mi.Click += (s2, e2) => { show(oo[0]); if (changed != null) changed(oo[0]); };
                    m.Items.Add(mi);
                }
                m.IsOpen = true;
            };
            return b;
        }
        public static string Picked(Button b) { return b.Tag as string; }
        public static PasswordBox Pass(double width = double.NaN) { var p = new PasswordBox { Style = Ui.S("Pass") }; if (!double.IsNaN(width)) p.Width = width; return p; }
        // a label above a control
        public static StackPanel Labeled(string label, UIElement control, double bottom = 10)
        {
            var sp = new StackPanel { Margin = new Thickness(0, 0, 0, bottom), HorizontalAlignment = HorizontalAlignment.Left };
            var l = Ui.Muted(label, 11.5, 4); sp.Children.Add(l); sp.Children.Add(control);
            var fe = control as FrameworkElement; if (fe != null) { AutomationProperties.SetName(fe, label); if (fe.ReadLocalValue(FrameworkElement.HorizontalAlignmentProperty) == DependencyProperty.UnsetValue) fe.HorizontalAlignment = HorizontalAlignment.Left; }
            return sp;
        }
        // a big number with a caption ("NET WORTH  $48,210.00")
        public static Border Stat(string caption, string value, string sub = null, string valueBrush = "Text")
        {
            var sp = new StackPanel();
            // v1.1: a calm number tile - a quiet caption, the number, a muted line under it
            sp.Children.Add(new TextBlock { Text = caption, FontSize = 12, Foreground = Ui.R("Muted") });
            sp.Children.Add(new TextBlock { Text = value, FontSize = 24, FontFamily = Ui.Head, FontWeight = FontWeights.SemiBold, Foreground = Ui.R(valueBrush), Margin = new Thickness(0, 2, 0, 2) });
            if (sub != null) sp.Children.Add(Ui.Muted(sub, 11.5));
            var c = Ui.Card(sp, 16); c.Padding = new Thickness(16, 12, 20, 14); c.MinWidth = 190; c.Margin = new Thickness(0, 0, 12, 12);
            AutomationProperties.SetName(c, caption + ": " + value + (sub != null ? ", " + sub : ""));
            return c;
        }
        public static TextBlock MoneyText(decimal v, string cur, double size = 12.5, bool colour = true, bool sign = false)
        {
            return new TextBlock { Text = Money.Fmt(v, cur, sign), FontFamily = Ui.Mono, FontSize = size, Foreground = Ui.R(!colour ? "Text" : v < 0 ? "Text" : v > 0 ? "Green" : "Muted"), HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center };
        }
        // a colour swatch + label + value line (chart legends - the numbers in text, too)
        public static FrameworkElement Legend(string brush, string label, string value, string extra = null)
        {
            var dp = new DockPanel { Margin = new Thickness(0, 0, 0, 6) };
            var sw = new Border { Width = 9, Height = 9, CornerRadius = new CornerRadius(4.5), Background = Ui.R(brush), Margin = new Thickness(0, 0, 8, 0), VerticalAlignment = VerticalAlignment.Center };
            dp.Children.Add(sw);
            var v = new TextBlock { Text = value, FontFamily = Ui.Mono, FontSize = 12, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(10, 0, 0, 0) }; DockPanel.SetDock(v, Dock.Right); dp.Children.Insert(0, v);
            if (extra != null) { var x = Ui.Muted(extra, 11); x.VerticalAlignment = VerticalAlignment.Center; x.Margin = new Thickness(8, 0, 0, 0); DockPanel.SetDock(x, Dock.Right); dp.Children.Insert(0, x); }
            dp.Children.Add(new TextBlock { Text = label, FontSize = 12, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis });
            DockPanel.SetDock(sw, Dock.Left);
            AutomationProperties.SetName(dp, label + " " + value + (extra != null ? " " + extra : ""));
            return dp;
        }
        // a simple table: header captions, then rows of cells; widths in pixels (0 = fill)
        public static Grid Table(double[] widths, string[] heads, IEnumerable<UIElement[]> rows, Action<int> click = null)
        {
            var g = new Grid();
            foreach (var w in widths) g.ColumnDefinitions.Add(new ColumnDefinition { Width = w <= 0 ? new GridLength(1, GridUnitType.Star) : new GridLength(w) });
            int r = 0;
            if (heads != null)
            {
                g.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                var hb = new Border { BorderBrush = Ui.R("LineDim"), BorderThickness = new Thickness(0, 0, 0, 1), Margin = new Thickness(6, 0, 6, 4) }; Grid.SetColumnSpan(hb, widths.Length); g.Children.Add(hb);
                for (int c = 0; c < heads.Length; c++)
                {
                    var t = Ui.Muted(heads[c].Trim().ToUpperInvariant(), 10.5); t.Margin = new Thickness(c == 0 ? 18 : 12, 10, c == heads.Length - 1 ? 18 : 12, 10); t.FontWeight = FontWeights.SemiBold;
                    if (c > 0 && c == heads.Length - 1 || heads[c].StartsWith(" ")) t.HorizontalAlignment = HorizontalAlignment.Right;
                    Grid.SetColumn(t, c); g.Children.Add(t);
                }
                r = 1;
            }
            int i = 0;
            foreach (var row in rows)
            {
                g.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                // v1.1: no zebra stripes or lines - the row under the mouse lights up instead
                var bg = new Border { Background = Brushes.Transparent, CornerRadius = new CornerRadius(9), Margin = new Thickness(6, 1, 6, 1), MinHeight = 38 };
                Grid.SetRow(bg, r); Grid.SetColumnSpan(bg, widths.Length); g.Children.Add(bg);
                System.Windows.Input.MouseEventHandler on = (s, e) => bg.Background = Ui.R("RowHover"), off = (s, e) => bg.Background = Brushes.Transparent;
                bg.MouseEnter += on; bg.MouseLeave += off;
                if (click != null)
                {
                    int idx = i; bg.Cursor = System.Windows.Input.Cursors.Hand;
                    bg.MouseLeftButtonUp += (s, e) => click(idx);
                }
                for (int c = 0; c < row.Length && c < widths.Length; c++)
                {
                    var el = row[c]; if (el == null) continue;
                    var fe = el as FrameworkElement;
                    if (fe != null)
                    {
                        fe.Margin = new Thickness(c == 0 ? 18 : 12, 7, c == widths.Length - 1 ? 18 : 12, 7); fe.VerticalAlignment = VerticalAlignment.Center; if (click != null) fe.IsHitTestVisible = fe is ButtonBase;
                        fe.MouseEnter += on; fe.MouseLeave += off;
                        if (fe.Style == Ui.S("Picker")) { fe.Style = Ui.S("PickerQuiet"); fe.Margin = new Thickness(4, 3, 12, 3); }
                        else if (fe is Button && (fe.Style == Ui.S("Btn") || fe.Style == Ui.S("Danger"))) { fe.Style = Ui.S("Ghost"); fe.Margin = new Thickness(2, 2, c == widths.Length - 1 ? 10 : 2, 2); fe.HorizontalAlignment = HorizontalAlignment.Right; }   // row actions stay quiet
                        else if (fe is Panel && ((Panel)fe).Children.OfType<Button>().Any(b => b.Style == Ui.S("Btn")))
                        {
                            foreach (var b in ((Panel)fe).Children.OfType<Button>().Where(b => b.Style == Ui.S("Btn") || b.Style == Ui.S("Danger"))) { b.Style = Ui.S("Ghost"); b.Margin = new Thickness(0, 0, 2, 0); }
                            fe.Margin = new Thickness(2, 2, c == widths.Length - 1 ? 10 : 2, 2);
                        }
                    }
                    Grid.SetRow(el, r); Grid.SetColumn(el, c); g.Children.Add(el);
                }
                r++; i++;
            }
            return g;
        }
        public static TextBlock Cell(string text, string brush = null, bool mono = false, bool right = false)
        {
            var t = new TextBlock { Text = text ?? "", TextTrimming = TextTrimming.CharacterEllipsis, FontSize = 12.5 };
            if (brush != null) t.Foreground = Ui.R(brush); if (mono) t.FontFamily = Ui.Mono; if (right) t.HorizontalAlignment = HorizontalAlignment.Right;
            return t;
        }
        public static ScrollViewer Scroll(UIElement child) { return new ScrollViewer { Content = child, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled }; }
        public static FrameworkElement PageHead(string title, string sub, params UIElement[] right)
        {
            var dp = new DockPanel { Margin = new Thickness(0, 0, 0, 16) };
            var rp = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center }; foreach (var r in right) rp.Children.Add(r);
            DockPanel.SetDock(rp, Dock.Right); dp.Children.Add(rp);
            var tp = new StackPanel(); tp.Children.Add(Ui.T(title, 22, true)); if (sub != null) { var st = Ui.Muted(sub, 12); st.Margin = new Thickness(0, 2, 0, 0); tp.Children.Add(st); } dp.Children.Add(tp);
            return dp;
        }
        // a note in a box (the "estimate" and "not advice" notes)
        public static Border Note(string text, string fg = "Lilac", string bg = "LilacBg", string icon = "circle-info")
        {
            var sp = new DockPanel(); var ic = Icons.Make(icon, 14, Ui.R(fg)); ic.Margin = new Thickness(0, 1, 10, 0); ic.VerticalAlignment = VerticalAlignment.Top; sp.Children.Add(ic);
            sp.Children.Add(new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap, FontSize = 12, Foreground = Ui.R("Text") });
            return new Border { Background = Ui.R(bg), CornerRadius = new CornerRadius(12), Padding = new Thickness(14, 10, 14, 10), Margin = new Thickness(0, 0, 0, 12), Child = sp };
        }
        public static List<string[]> CategoryOptions(FinData d, bool withNone = true)
        {
            var l = new List<string[]>(); if (withNone) l.Add(new[] { "", "Uncategorised" });
            l.AddRange(d.Categories.Select(c => new[] { c.Id, c.Name })); return l;
        }
        public static List<string[]> AccountOptions(FinData d) { return d.Accounts.Where(a => !a.Closed).Select(a => new[] { a.Id, a.Name }).ToList(); }
    }
}
