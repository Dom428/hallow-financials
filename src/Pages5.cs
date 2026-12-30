// Hallow Financials 1.5 pages: the split editor on the Transactions page (one transaction across several categories, with what's left to
// put in a part shown as you type, and Undo), and the calendar of bills and pay on the Bills page.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;

namespace HallowFinancials
{
    public partial class MainWindow
    {
        // ================= splits
        const string SplitPick = "\u0001split";            // the category list's "Split across categories..."
        readonly HashSet<string> openSplits = new HashSet<string>();   // splits shown with their parts
        Txn splitTxn; List<string[]> splitRows;             // the editor: the transaction and its rows { category id, typed amount, note }
        Splits.Undo splitUndo;                              // the last split change (the bar's Undo)
        void OpenSplitEditor(Txn t)
        {
            splitTxn = t; newTxn = false; receiptTxn = null; ShowReceipt(null);
            if (t.IsSplit) splitRows = t.Splits.Select(p => new[] { p.Category ?? "", Splits.Typed(t.Amount, p.Amount).ToString("0.00", CultureInfo.InvariantCulture), p.Note ?? "" }).ToList();
            else splitRows = new List<string[]> { new[] { t.Category ?? "", "", "" }, new[] { "", "", "" } };
            BuildPage();
        }
        FrameworkElement SplitEditor()
        {
            var d = c.D; var t = splitTxn; var a = d.AccountById(t.AccountId); var cur = a == null ? Home : a.Currency;
            var box = new StackPanel();
            box.Children.Add(Ui.T("Split " + (t.Description.Length > 0 ? t.Description : "this transaction"), 14, true, null, 2));
            box.Children.Add(Ui.Muted(Dates.Nice(t.Date) + " \u00B7 " + (a == null ? "?" : a.Name) + " \u00B7 " + Money.Fmt(t.Amount, cur) + " \u00B7 put each part in its own category; together they must come to " + Money.Fmt(Math.Abs(t.Amount), cur) + ".", 11.5, 10));
            var remText = new TextBlock { FontFamily = Ui.Mono, FontSize = 12.5, Margin = new Thickness(0, 4, 0, 8) };
            Button save = null;
            Action update = () =>
            {
                var rem = Splits.Remainder(t.Amount, splitRows.Select(r => r[1]));
                if (rem == 0) { remText.Text = "Adds up to " + Money.Fmt(Math.Abs(t.Amount), cur); remText.Foreground = Ui.R("Green"); }
                else if (rem > 0) { remText.Text = Money.Fmt(rem, cur) + " left to put in a part"; remText.Foreground = Ui.R("Amber"); }
                else { remText.Text = Money.Fmt(-rem, cur) + " more than the transaction"; remText.Foreground = Ui.R("Red"); }
                System.Windows.Automation.AutomationProperties.SetName(remText, remText.Text);
                if (save != null) save.IsEnabled = rem == 0;
            };
            var cats = W.CategoryOptions(d);
            for (int i = 0; i < splitRows.Count; i++)
            {
                var row = splitRows[i]; var line = new WrapPanel { Margin = new Thickness(0, 0, 0, 2) };
                bool first = i == 0; Func<string, FrameworkElement, FrameworkElement> Lb = (label, ctl) => { if (first) return Pad(W.Labeled(label, ctl, 4)); var w1 = new StackPanel { HorizontalAlignment = HorizontalAlignment.Left }; w1.Children.Add(ctl); return Pad(w1); };
                var pick = W.Pick(cats, row[0], v => row[0] = v, 190); System.Windows.Automation.AutomationProperties.SetName(pick, "Category of part " + (i + 1));
                line.Children.Add(Lb("Category", pick));
                var amt = Ui.Field(row[1], 110); amt.TextChanged += (s, e) => { row[1] = amt.Text; update(); };
                line.Children.Add(Lb("Amount", amt));
                System.Windows.Automation.AutomationProperties.SetName(amt, "Amount of part " + (i + 1));
                var note = Ui.Field(row[2], 220); note.TextChanged += (s, e) => row[2] = note.Text;
                line.Children.Add(Lb("Note (optional)", note));
                System.Windows.Automation.AutomationProperties.SetName(note, "Note for part " + (i + 1));
                var acts = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(0, 0, 0, 8) };
                var rest = Ui.Ghost("The rest", () =>
                {
                    decimal mine; var have = Money.TryParse(row[1], false, out mine);
                    var rem = Splits.Remainder(t.Amount, splitRows.Select(r => r[1])) + (have ? Math.Round(mine, 2) : 0);
                    row[1] = rem.ToString("0.00", CultureInfo.InvariantCulture); BuildPage();
                }, "Put what's left in this part"); rest.Padding = new Thickness(8, 4, 8, 4);
                acts.Children.Add(rest);
                if (splitRows.Count > 2) { var rr = row; var rm = Ui.Ghost("Remove", () => { splitRows.Remove(rr); BuildPage(); }, "Remove this part"); rm.Padding = new Thickness(8, 4, 8, 4); acts.Children.Add(rm); }
                line.Children.Add(acts);
                box.Children.Add(line);
            }
            if (splitRows.Count < Splits.MaxParts) { var add = Ui.Ghost("Add a part", () => { splitRows.Add(new[] { "", "", "" }); BuildPage(); }); add.HorizontalAlignment = HorizontalAlignment.Left; add.Padding = new Thickness(8, 4, 8, 4); box.Children.Add(add); }
            box.Children.Add(remText);
            var msg = new TextBlock { Foreground = Ui.R("Red"), TextWrapping = TextWrapping.Wrap }; box.Children.Add(msg);
            var btns = new WrapPanel { Margin = new Thickness(0, 4, 0, 0) };
            save = Ui.Btn("Save split", () =>
            {
                string err; var parts = Splits.FromTyped(t.Amount, splitRows, out err);
                if (parts == null) { msg.Text = err; return; }
                try { splitUndo = Splits.Set(d, t, parts); } catch (InvalidOperationException e) { msg.Text = e.Message; return; }
                openSplits.Add(t.Id); splitTxn = null; splitRows = null; learn = null;
                Save("Split into " + parts.Count + " categories.");
            }, true);
            btns.Children.Add(save);
            btns.Children.Add(Ui.Btn("Cancel", () => { splitTxn = null; splitRows = null; BuildPage(); }));
            if (t.IsSplit) btns.Children.Add(Ui.Ghost("Remove split", () => { splitUndo = Splits.Clear(t); openSplits.Remove(t.Id); splitTxn = null; splitRows = null; Save("Back to one category: " + d.CatName(t.Category) + "."); }, "Put the whole transaction back in one category (the biggest part's)"));
            box.Children.Add(btns);
            update();
            var card = Ui.Card(box, 14); card.Margin = new Thickness(0, 0, 0, 10); card.Background = Ui.R("PanelHi"); return card;
        }
        FrameworkElement SplitUndoBar()
        {
            var d = c.D; var u = splitUndo; var dp = new DockPanel();
            var row = new StackPanel { Orientation = Orientation.Horizontal }; DockPanel.SetDock(row, Dock.Right);
            row.Children.Add(Ui.Btn("Undo", () => { var ok = Splits.Restore(d, splitUndo); splitUndo = null; if (ok) Save("Undone."); else { Say("That transaction isn't here any more."); BuildPage(); } }, true));
            row.Children.Add(Ui.Btn("Done", () => { splitUndo = null; BuildPage(); }));
            dp.Children.Add(row);
            var t = u.Txn;
            var text = u.What == "split" ? "Split " + t.Description + ": " + Splits.Describe(d, t) + "." : t.Description + " is back in one category (" + d.CatName(t.Category) + ").";
            dp.Children.Add(new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center });
            return new Border { Background = Ui.R("LilacBg"), CornerRadius = new CornerRadius(12), Padding = new Thickness(12, 8, 8, 8), Margin = new Thickness(0, 0, 0, 10), Child = dp };
        }

        // ================= the calendar of bills and pay (Bills page), five weeks from this week's Monday
        FrameworkElement BillCalendar(int weeks)
        {
            var d = c.D; var today = c.Today.Date;
            var start = today.AddDays(-(((int)today.DayOfWeek + 6) % 7));
            var end = start.AddDays(7 * weeks - 1);
            var items = Bills.All(d).Where(b => !b.Paused).SelectMany(b => Bills.Occurrences(b, start, end).Select(o => new { b, o })).ToList();
            var g = new Grid();
            for (int i = 0; i < 7; i++) g.ColumnDefinitions.Add(new ColumnDefinition());
            g.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            var names = new[] { "Mon", "Tue", "Wed", "Thu", "Fri", "Sat", "Sun" };
            for (int i = 0; i < 7; i++) { var h = Ui.Muted(names[i].ToUpperInvariant(), 10.5); h.FontWeight = FontWeights.SemiBold; h.Margin = new Thickness(8, 0, 0, 6); Grid.SetColumn(h, i); g.Children.Add(h); }
            for (int w = 0; w < weeks; w++)
            {
                g.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                for (int i = 0; i < 7; i++)
                {
                    var day = start.AddDays(w * 7 + i); var here = items.Where(x => x.o == day).OrderBy(x => x.b.Income ? 0 : 1).ToList();
                    var cell = new StackPanel { MinHeight = 62 };
                    var num = new TextBlock { Text = day.Day == 1 || (w == 0 && i == 0) ? day.ToString("d MMM", CultureInfo.InvariantCulture) : day.Day.ToString(), FontSize = 11.5, FontFamily = Ui.Mono,
                        Foreground = Ui.R(day < today ? "Muted" : day == today ? "Text" : (i >= 5 ? "Muted" : "TextSoft")), FontWeight = day == today ? FontWeights.Bold : FontWeights.Normal, Margin = new Thickness(0, 0, 0, 3) };
                    cell.Children.Add(num);
                    foreach (var x in here.Take(3))
                    {
                        var cur = string.IsNullOrEmpty(x.b.Currency) ? Home : x.b.Currency;
                        var label = x.b.Name + (x.b.Amount.HasValue ? " " + (x.b.Income ? "+" : "") + Money.Short(x.b.Amount.Value, cur) : "");
                        var tb = new TextBlock { Text = label, FontSize = 10.5, TextTrimming = TextTrimming.CharacterEllipsis, Foreground = Ui.R(x.b.Income ? "Green" : day <= today.AddDays(3) && day >= today ? "Amber" : "TextSoft") };
                        tb.ToolTip = x.b.Name + (x.b.Amount.HasValue ? " " + Money.Fmt(x.b.Amount.Value, cur) : "") + (x.b.Income ? " (pay)" : "") + " \u00B7 " + Dates.Nice(Dates.Str(day));
                        cell.Children.Add(tb);
                    }
                    if (here.Count > 3) cell.Children.Add(Ui.Muted("+" + (here.Count - 3) + " more", 10));
                    var bd = new Border { Child = cell, Padding = new Thickness(8, 6, 6, 6), Margin = new Thickness(2), CornerRadius = new CornerRadius(9),
                        Background = day == today ? Ui.R("RowHover") : System.Windows.Media.Brushes.Transparent, BorderBrush = Ui.R("LineDim"), BorderThickness = new Thickness(0, 1, 0, 0) };
                    System.Windows.Automation.AutomationProperties.SetName(bd, Dates.Nice(Dates.Str(day)) + (here.Count == 0 ? ": nothing" : ": " + string.Join(", ", here.Select(x => x.b.Name + (x.b.Income ? " (pay)" : "")))));
                    Grid.SetRow(bd, w + 1); Grid.SetColumn(bd, i); g.Children.Add(bd);
                }
            }
            var sp = new StackPanel(); sp.Children.Add(Ui.Caps("Calendar - the next " + weeks + " weeks")); sp.Children.Add(new Border { Height = 8 }); sp.Children.Add(g);
            var card = Ui.Card(sp, 14); card.Margin = new Thickness(0, 0, 0, 14); return card;
        }
    }
}
