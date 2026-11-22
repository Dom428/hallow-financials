// Hallow Financials pages: Insights (by category, by month, month vs last month, top merchants), Budgets, Subscriptions and Bills.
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
        string month;   // the month Insights / Budgets show (null = this month)
        string Month { get { return month ?? ThisMonth; } }
        FrameworkElement MonthPicker()
        {
            var row = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            var prev = Ui.Btn("\u2039", () => { month = Dates.MonthKey(Dates.MonthStart(Month).AddMonths(-1)); BuildPage(); }); prev.ToolTip = "Previous month"; System.Windows.Automation.AutomationProperties.SetName(prev, "Previous month");
            var next = Ui.Btn("\u203A", () => { month = Dates.MonthKey(Dates.MonthStart(Month).AddMonths(1)); BuildPage(); }); next.ToolTip = "Next month"; System.Windows.Automation.AutomationProperties.SetName(next, "Next month");
            next.IsEnabled = string.CompareOrdinal(Month, ThisMonth) < 0;
            row.Children.Add(prev); row.Children.Add(new TextBlock { Text = Dates.MonthLabel(Month), FontFamily = Ui.Mono, FontSize = 13, Width = 100, TextAlignment = TextAlignment.Center, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 0) }); row.Children.Add(next);
            return row;
        }

        // ================= Insights
        FrameworkElement InsightsPage()
        {
            var d = c.D; var sp = new StackPanel();
            sp.Children.Add(W.PageHead("Insights", "Spending only: transfers between your accounts and income aren't in it. Numbers and trends - never advice.", MonthPicker()));
            var spent = Spending.Total(d, Month); var lastKey = Dates.MonthKey(Dates.MonthStart(Month).AddMonths(-1)); var spentLast = Spending.Total(d, lastKey);
            var income = Spending.IncomeTotal(d, Month);
            var stats = new WrapPanel();
            stats.Children.Add(W.Stat("Spent", Money.Fmt(spent, Home), Dates.MonthLabel(Month)));
            var diff = spent - spentLast;
            stats.Children.Add(W.Stat("Vs " + Dates.MonthLabel(lastKey), (diff >= 0 ? "+" : "-") + Money.Fmt(Math.Abs(diff), Home), spentLast > 0 ? (diff >= 0 ? "more" : "less") + " than " + Money.Fmt(spentLast, Home) + " (" + Math.Round(Math.Abs(diff) * 100 / spentLast) + "%)" : "nothing last month", diff > 0 ? "Amber" : "Green"));
            stats.Children.Add(W.Stat("Income", Money.Fmt(income, Home), "left after spending: " + Money.Fmt(income - spent, Home)));
            sp.Children.Add(stats);
            var g = new Grid(); g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) }); g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(16) }); g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.25, GridUnitType.Star) });
            var byCat = Spending.ByCategory(d, Month).Where(kv => kv.Value > 0).OrderByDescending(kv => kv.Value).ToList();
            var lcol = new StackPanel(); lcol.Children.Add(Ui.Caps("By category")); lcol.Children.Add(new Border { Height = 8 });
            var donut = new DonutChart { Width = 200, Height = 200, Currency = Home, HorizontalAlignment = HorizontalAlignment.Center, Values = byCat.Take(9).Select(kv => kv.Value).ToList(), Labels = byCat.Take(9).Select(kv => d.CatName(kv.Key)).ToList(), Center = Money.Short(spent, Home) };
            donut.Describe("Spending by category in " + Dates.MonthLabel(Month) + ": " + string.Join(", ", byCat.Select(kv => d.CatName(kv.Key) + " " + Money.Fmt(kv.Value, Home))));
            lcol.Children.Add(donut); lcol.Children.Add(new Border { Height = 10 });
            for (int i = 0; i < byCat.Count; i++) lcol.Children.Add(W.Legend(ChartBase.Color(Math.Min(i, 8)), d.CatName(byCat[i].Key), Money.Fmt(byCat[i].Value, Home), spent > 0 ? Math.Round(byCat[i].Value * 100 / spent) + "%" : ""));
            if (byCat.Count == 0) lcol.Children.Add(Ui.Muted("No spending this month.", 12));
            g.Children.Add(Ui.Card(lcol, 14));
            var rcol = new StackPanel(); rcol.Children.Add(Ui.Caps("Per month")); rcol.Children.Add(new Border { Height = 8 });
            var months = Dates.LastMonths(Dates.MonthStart(Month), 12);
            var bars = new BarChart { Height = 200, Currency = Home, Labels = months.Select(Dates.ShortMonth).ToList(), Values = months.Select(m => Spending.Total(d, m)).ToList(), Highlight = 11 };
            bars.Describe("Spending per month: " + string.Join(", ", months.Select((m, i) => Dates.MonthLabel(m) + " " + Money.Fmt(bars.Values[i], Home))));
            rcol.Children.Add(bars); rcol.Children.Add(new Border { Height = 14 });
            rcol.Children.Add(Ui.Caps(Dates.MonthLabel(Month) + " vs " + Dates.MonthLabel(lastKey))); rcol.Children.Add(new Border { Height = 6 });
            var ch = Spending.MonthVsLast(d, Month).Take(10).ToList();
            var rows = ch.Select(x => new UIElement[] { W.Cell(d.CatName(x.Category)), W.Cell(Money.Fmt(x.Last, Home), "Muted", true, true), W.Cell(Money.Fmt(x.This, Home), null, true, true),
                W.Cell((x.Diff > 0 ? "\u25B2 +" : x.Diff < 0 ? "\u25BC -" : "") + Money.Fmt(Math.Abs(x.Diff), Home), x.Diff > 0 ? "Amber" : x.Diff < 0 ? "Green" : "Muted", true, true) }).ToList();
            rcol.Children.Add(W.Table(new double[] { 0, 110, 110, 120 }, new[] { "Category", " " + Dates.ShortMonth(lastKey), " " + Dates.ShortMonth(Month), "Change" }, rows));
            var rc = Ui.Card(rcol, 14); Grid.SetColumn(rc, 2); g.Children.Add(rc);
            sp.Children.Add(g); sp.Children.Add(new Border { Height = 14 });
            // top merchants, last 90 days to the end of the month shown
            var end = Dates.MonthStart(Month).AddMonths(1).AddDays(-1); if (end > c.Today) end = c.Today;
            var top = Spending.Top(d, end.AddDays(-89), end, 10);
            var tm = new StackPanel(); tm.Children.Add(Ui.Caps("Top merchants - 90 days to " + Dates.Nice(Dates.Str(end)))); tm.Children.Add(new Border { Height = 6 });
            var max = top.Count == 0 ? 1 : top.Max(x => x.Spent);
            var trows = top.Select(x => new UIElement[] { W.Cell(x.Name, null), W.Cell(d.CatName(x.Category), "Muted"), W.Cell(x.Count + "\u00D7", "Muted", true, true), new Meter { Height = 8, Fraction = (double)(x.Spent / max), Brush = "Chart2" }, W.Cell(Money.Fmt(x.Spent, Home), null, true, true) }).ToList();
            tm.Children.Add(W.Table(new double[] { 0, 170, 60, 200, 120 }, new[] { "Merchant", "Category", " Times", "", "Spent" }, trows));
            sp.Children.Add(Ui.Card(tm, 14));
            return Wrap(sp);
        }

        // ================= Budgets
        Budget editBudget; bool newBudget;
        FrameworkElement BudgetLine(Budgets.Status s, bool compact)
        {
            var d = c.D; var sp = new StackPanel { Margin = new Thickness(0, 0, 0, compact ? 8 : 4) };
            var top = new DockPanel();
            var left = s.Left >= 0 ? Money.Fmt(s.Left, Home) + " left" : Money.Fmt(-s.Left, Home) + " over";
            var r = new TextBlock { Text = Money.Fmt(s.Spent, Home) + " of " + Money.Fmt(s.Available, Home) + " \u00B7 " + left, FontFamily = Ui.Mono, FontSize = 11.5, Foreground = Ui.R(s.Left < 0 ? "Red" : "TextSoft") };
            DockPanel.SetDock(r, Dock.Right); top.Children.Add(r);
            top.Children.Add(new TextBlock { Text = d.CatName(s.Budget.Category), FontWeight = FontWeights.SemiBold });
            sp.Children.Add(top);
            var m = new Meter { Height = compact ? 7 : 10, Fraction = s.Fraction, Margin = new Thickness(0, 4, 0, 0) };
            System.Windows.Automation.AutomationProperties.SetName(m, d.CatName(s.Budget.Category) + ": spent " + Money.Fmt(s.Spent, Home) + " of " + Money.Fmt(s.Available, Home));
            sp.Children.Add(m);
            if (!compact && s.Budget.Rollover) sp.Children.Add(Ui.Muted("Rollover on" + (s.Carried > 0 ? " \u00B7 " + Money.Fmt(s.Carried, Home) + " carried in from earlier months" : ""), 11));
            return sp;
        }
        FrameworkElement BudgetsPage()
        {
            var d = c.D; var sp = new StackPanel();
            sp.Children.Add(W.PageHead("Budgets", "A monthly amount per category. With rollover, what's left at the end of a month is added to the next (overspending isn't carried).", MonthPicker(), new Border { Width = 10 }, Ui.Btn("Add budget", () => { newBudget = true; editBudget = null; BuildPage(); }, true)));
            if (newBudget || editBudget != null) sp.Children.Add(BudgetEditor());
            var list = d.Budgets.Select(b => Budgets.For(d, b, Month)).ToList();
            if (list.Count > 0)
            {
                var tot = new WrapPanel();
                tot.Children.Add(W.Stat("Budgeted", Money.Fmt(list.Sum(x => x.Available), Home), Dates.MonthLabel(Month)));
                tot.Children.Add(W.Stat("Spent", Money.Fmt(list.Sum(x => x.Spent), Home), "in budgeted categories"));
                var over = list.Count(x => x.Left < 0); tot.Children.Add(W.Stat("Over budget", over.ToString(), over == 0 ? "none - nice" : "categor" + (over == 1 ? "y" : "ies"), over > 0 ? "Red" : "Green"));
                sp.Children.Add(tot);
            }
            var box = new StackPanel();
            foreach (var s in list)
            {
                var ss = s; var line = new DockPanel { Margin = new Thickness(0, 0, 0, 12) };
                var e = Ui.Btn("Edit", () => { editBudget = ss.Budget; newBudget = false; BuildPage(); }); e.Padding = new Thickness(8, 2, 8, 2); e.Margin = new Thickness(14, 0, 0, 0); e.VerticalAlignment = VerticalAlignment.Top; DockPanel.SetDock(e, Dock.Right); line.Children.Add(e);
                line.Children.Add(BudgetLine(s, false)); box.Children.Add(line);
            }
            if (list.Count == 0) box.Children.Add(Ui.Muted("No budgets yet. Add one for a category you'd like to keep an eye on.", 12.5));
            sp.Children.Add(Ui.Card(box, 16));
            return Wrap(sp);
        }
        FrameworkElement BudgetEditor()
        {
            var d = c.D; var b = editBudget; bool isNew = b == null; var box = new StackPanel();
            box.Children.Add(Ui.T(isNew ? "New budget" : "Budget for " + d.CatName(b.Category), 14, true, null, 8));
            string cat = isNew ? (d.Categories.FirstOrDefault(x => x.Kind == "spend" && !d.Budgets.Any(y => y.Category == x.Id)) ?? d.Categories[0]).Id : b.Category;
            var g = new WrapPanel();
            g.Children.Add(Pad(W.Labeled("Category", W.Pick(d.Categories.Where(x => x.Kind == "spend").Select(x => new[] { x.Id, x.Name }).ToList(), cat, v => cat = v, 200))));
            var amt = Ui.Field(isNew ? "" : b.Monthly.ToString("0.00", CultureInfo.InvariantCulture), 120); g.Children.Add(Pad(W.Labeled("Each month", amt)));
            box.Children.Add(g);
            var roll = Ui.Switch("Roll over leftovers into the next month", !isNew && b.Rollover, null); box.Children.Add(roll);
            var msg = new TextBlock { Foreground = Ui.R("Red"), Margin = new Thickness(0, 6, 0, 6) }; box.Children.Add(msg);
            var row = new WrapPanel();
            row.Children.Add(Ui.Btn("Save", () =>
            {
                decimal v; if (!Money.TryParse(amt.Text, false, out v) || v <= 0) { msg.Text = "Type the monthly amount."; return; }
                if (isNew && d.Budgets.Any(x => x.Category == cat)) { msg.Text = "That category has a budget already."; return; }
                if (isNew) { b = new Budget { Since = ThisMonth }; d.Budgets.Add(b); }
                b.Category = cat; b.Monthly = Math.Abs(v); b.Rollover = roll.IsChecked == true;
                editBudget = null; newBudget = false; Save("Budget saved.");
            }, true));
            row.Children.Add(Ui.Btn("Cancel", () => { editBudget = null; newBudget = false; BuildPage(); }));
            if (!isNew) row.Children.Add(Ui.Danger("Delete", () => { d.Budgets.Remove(b); editBudget = null; Save("Budget removed."); }));
            box.Children.Add(row);
            var card = Ui.Card(box, 16); card.Margin = new Thickness(0, 0, 0, 14); card.BorderBrush = Ui.R("AccentBrush"); return card;
        }

        // ================= Subscriptions
        FrameworkElement SubscriptionsPage()
        {
            var d = c.D; var sp = new StackPanel();
            var all = Recurring.Find(d, c.Today);
            var active = all.Where(s => !s.Cancelled && !s.Stopped && !s.BillLike).ToList(); var billLike = all.Where(s => !s.Cancelled && !s.Stopped && s.BillLike).ToList();
            sp.Children.Add(W.PageHead("Subscriptions", "Found in your transactions: the same merchant, a similar amount, at a regular interval. Hallow Financials can't cancel anything - it shows you what's there."));
            var stats = new WrapPanel();
            stats.Children.Add(W.Stat("Active", active.Count.ToString(), "recurring charges"));
            stats.Children.Add(W.Stat("A year", Money.Fmt(active.Sum(s => s.Yearly), Home), Money.Fmt(active.Sum(s => s.Yearly) / 12, Home) + " a month on average"));
            var games = active.Where(s => s.Gaming).ToList(); stats.Children.Add(W.Stat("Gaming", Money.Fmt(games.Sum(s => s.Yearly), Home), games.Count + " gaming subscription" + (games.Count == 1 ? "" : "s") + " a year"));
            sp.Children.Add(stats);
            Func<List<Recurring.Found>, string, FrameworkElement> table = (list, title) =>
            {
                var box = new StackPanel(); box.Children.Add(Ui.Caps(title)); box.Children.Add(new Border { Height = 6 });
                var rows = new List<UIElement[]>();
                foreach (var s in list)
                {
                    var ss = s; var acts = new StackPanel { Orientation = Orientation.Horizontal };
                    Func<string, Action, Button> B = (t, a) => { var b = Ui.Btn(t, a); b.Padding = new Thickness(8, 2, 8, 2); b.Margin = new Thickness(0, 0, 6, 0); return b; };
                    if (!s.Cancelled) acts.Children.Add(B("Mark cancelled", () => { if (!d.CancelledSubs.Contains(ss.Key)) d.CancelledSubs.Add(ss.Key); Save(ss.Name + " is marked as cancelled - it won't be counted or forecast any more."); }));
                    else acts.Children.Add(B("Not cancelled", () => { d.CancelledSubs.Remove(ss.Key); Save(ss.Name + " is active again."); }));
                    if (!d.Bills.Any(b => b.Merchant == ss.Key)) acts.Children.Add(B("Make a bill", () =>
                    {
                        d.Bills.Add(new Bill { Name = ss.Name, Amount = ss.Amount, NextDue = Dates.Str(ss.Next), Repeat = ss.IntervalDays == 7 ? "weekly" : ss.IntervalDays == 91 ? "quarterly" : ss.IntervalDays >= 365 ? "yearly" : "monthly", Merchant = ss.Key, Category = string.IsNullOrEmpty(ss.Category) ? "subscriptions" : ss.Category, Currency = Home });
                        Save(ss.Name + " is now a bill - you'll get a reminder before it's due.");
                    }));
                    acts.Children.Add(B("Hide", () => { if (!d.IgnoredSubs.Contains(ss.Key)) d.IgnoredSubs.Add(ss.Key); Save("Okay - " + ss.Name + " won't be listed."); }));
                    var name = new StackPanel(); name.Children.Add(new TextBlock { Text = s.Name, FontWeight = FontWeights.SemiBold }); name.Children.Add(Ui.Muted(d.CatName(s.Category) + (s.Gaming ? " \u00B7 gaming" : "") + " \u00B7 " + s.Count + " payments", 11));
                    rows.Add(new UIElement[] { name, W.Cell(s.Every, "TextSoft"), W.Cell(Money.Fmt(s.Amount, Home), null, true, true), W.Cell(Money.Fmt(s.Yearly, Home), null, true, true),
                        W.Cell(s.Cancelled ? "cancelled" : s.Stopped ? "stopped " + Dates.Nice(Dates.Str(s.Last)) : Dates.Nice(Dates.Str(s.Next)), s.Cancelled || s.Stopped ? "Muted" : "TextSoft", true), acts });
                }
                if (rows.Count == 0) box.Children.Add(Ui.Muted("None found.", 12));
                else box.Children.Add(W.Table(new double[] { 0, 110, 100, 110, 130, 300 }, new[] { "Merchant", "Every", " Amount", " A year", "Next expected", "" }, rows));
                var card = Ui.Card(box, 14); card.Margin = new Thickness(0, 0, 0, 14); return card;
            };
            sp.Children.Add(table(active, "Subscriptions"));
            if (billLike.Count > 0) sp.Children.Add(table(billLike, "Regular bills and payments (rent, utilities, insurance...)"));
            var rest = all.Where(s => s.Cancelled || s.Stopped).ToList();
            if (rest.Count > 0) sp.Children.Add(table(rest, "Cancelled or stopped"));
            if (d.IgnoredSubs.Count > 0) sp.Children.Add(Ui.Row(Ui.Muted(d.IgnoredSubs.Count + " hidden as \"not a subscription\". ", 11.5), Ui.Btn("Show them again", () => { d.IgnoredSubs.Clear(); Save("All shown again."); })));
            return Wrap(sp);
        }

        // ================= Bills
        Bill editBill; bool newBill;
        FrameworkElement BillsPage()
        {
            var d = c.D; var sp = new StackPanel();
            sp.Children.Add(W.PageHead("Bills and reminders", "Due dates with a reminder a few days before (through Hallow Hub when it runs). Reminders only - nothing is ever paid by Hallow Financials.", Ui.Btn("Add bill", () => { newBill = true; editBill = null; BuildPage(); }, true)));
            if (newBill || editBill != null) sp.Children.Add(BillEditor());
            var soon = d.Bills.SelectMany(b => Bills.Occurrences(b, c.Today, c.Today.AddDays(30)).Select(o => new { b, o })).OrderBy(x => x.o).ToList();
            var stats = new WrapPanel();
            stats.Children.Add(W.Stat("Next 7 days", soon.Count(x => x.o <= c.Today.AddDays(7)).ToString(), Money.Fmt(soon.Where(x => x.o <= c.Today.AddDays(7) && x.b.Amount.HasValue).Sum(x => x.b.Amount.Value), Home) + " expected"));
            stats.Children.Add(W.Stat("Next 30 days", soon.Count.ToString(), Money.Fmt(soon.Where(x => x.b.Amount.HasValue).Sum(x => x.b.Amount.Value), Home) + " expected"));
            stats.Children.Add(W.Stat("Reminders", c.S.Reminders ? "On" : "Off", c.S.Reminders ? "a note a few days before each bill" : "turn them on in Settings"));
            sp.Children.Add(stats);
            var rows = new List<UIElement[]>(); var list = d.Bills.OrderBy(b => b.Paused).ThenBy(b => b.NextDue).ToList();
            foreach (var b in list)
            {
                var due = Dates.Parse(b.NextDue); var days = (int)(due - c.Today).TotalDays;
                var name = new StackPanel(); name.Children.Add(new TextBlock { Text = b.Name, FontWeight = FontWeights.SemiBold }); name.Children.Add(Ui.Muted(d.CatName(b.Category) + (b.LastPaid.Length > 0 ? " \u00B7 last paid " + Dates.Nice(b.LastPaid) : "") + (b.Paused ? " \u00B7 paused" : ""), 11));
                rows.Add(new UIElement[] { name, W.Cell(b.Amount.HasValue ? Money.Fmt(b.Amount.Value, string.IsNullOrEmpty(b.Currency) ? Home : b.Currency) : "-", null, true, true), W.Cell(Dates.Nice(b.NextDue), days <= 3 && days >= 0 ? "Amber" : "TextSoft", true),
                    W.Cell(b.Paused ? "-" : days < 0 ? "overdue" : Due(due), days <= 3 ? "Amber" : "Muted"), W.Cell(b.Repeat == "once" ? "once" : b.Repeat, "TextSoft"), W.Cell(b.RemindDays + " days before", "Muted") });
            }
            if (rows.Count == 0) sp.Children.Add(Ui.Muted("No bills yet. Add them here, or use \"Make a bill\" on the Subscriptions page.", 12.5));
            else sp.Children.Add(Ui.Card(W.Table(new double[] { 0, 120, 130, 110, 110, 130 }, new[] { "Bill", " Amount", "Next due", "", "Repeats", "Reminder" }, rows, i => { editBill = list[i]; newBill = false; BuildPage(); }), 0));
            return Wrap(sp);
        }
        FrameworkElement BillEditor()
        {
            var d = c.D; var b = editBill; bool isNew = b == null; var box = new StackPanel();
            box.Children.Add(Ui.T(isNew ? "New bill" : "Edit " + b.Name, 14, true, null, 8));
            var g = new WrapPanel();
            var name = Ui.Field(isNew ? "" : b.Name, 220); g.Children.Add(Pad(W.Labeled("Name", name)));
            var amt = Ui.Field(isNew || !b.Amount.HasValue ? "" : b.Amount.Value.ToString("0.00", CultureInfo.InvariantCulture), 110); g.Children.Add(Pad(W.Labeled("Amount (optional)", amt)));
            var due = Ui.Field(isNew ? Dates.Str(c.Today.AddDays(7)) : b.NextDue, 120); g.Children.Add(Pad(W.Labeled("Next due (yyyy-mm-dd)", due)));
            string rep = isNew ? "monthly" : b.Repeat;
            g.Children.Add(Pad(W.Labeled("Repeats", W.Pick(new List<string[]> { new[] { "once", "Once" }, new[] { "weekly", "Weekly" }, new[] { "monthly", "Monthly" }, new[] { "quarterly", "Every 3 months" }, new[] { "yearly", "Yearly" } }, rep, v => rep = v, 150))));
            string remind = isNew ? "3" : b.RemindDays.ToString();
            g.Children.Add(Pad(W.Labeled("Remind me", W.Pick(new List<string[]> { new[] { "0", "On the day" }, new[] { "1", "1 day before" }, new[] { "2", "2 days before" }, new[] { "3", "3 days before" }, new[] { "5", "5 days before" }, new[] { "7", "A week before" } }, remind, v => remind = v, 150))));
            string cat = isNew ? "bills" : b.Category; g.Children.Add(Pad(W.Labeled("Category", W.Pick(W.CategoryOptions(d, false), cat, v => cat = v, 170))));
            box.Children.Add(g);
            var paused = Ui.Switch("Paused (no reminders)", !isNew && b.Paused, null); box.Children.Add(paused);
            var msg = new TextBlock { Foreground = Ui.R("Red"), Margin = new Thickness(0, 6, 0, 6) }; box.Children.Add(msg);
            var row = new WrapPanel();
            row.Children.Add(Ui.Btn("Save", () =>
            {
                DateTime dt; decimal v = 0;
                if (name.Text.Trim().Length == 0) { msg.Text = "Give the bill a name."; return; }
                if (!DateTime.TryParseExact(due.Text.Trim(), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out dt)) { msg.Text = "Write the due date as yyyy-mm-dd."; return; }
                if (amt.Text.Trim().Length > 0 && !Money.TryParse(amt.Text, false, out v)) { msg.Text = "The amount isn't a number."; return; }
                if (isNew) { b = new Bill { Currency = Home }; d.Bills.Add(b); }
                b.Name = name.Text.Trim(); b.Amount = amt.Text.Trim().Length > 0 ? Math.Abs(v) : (decimal?)null; b.NextDue = Dates.Str(dt); b.Repeat = rep; b.RemindDays = int.Parse(remind); b.Category = cat; b.Paused = paused.IsChecked == true;
                if (string.IsNullOrEmpty(b.Merchant)) b.Merchant = "";
                editBill = null; newBill = false; Save("Saved " + b.Name + ".");
            }, true));
            row.Children.Add(Ui.Btn("Cancel", () => { editBill = null; newBill = false; BuildPage(); }));
            if (!isNew) row.Children.Add(Ui.Danger("Delete", () => { if (!Dialogs.Confirm(this, "Delete " + b.Name + "?", "Its reminders stop. Your transactions aren't touched.", "Delete", true)) return; d.Bills.Remove(b); editBill = null; Save("Deleted."); }));
            box.Children.Add(row);
            var card = Ui.Card(box, 16); card.Margin = new Thickness(0, 0, 0, 14); card.BorderBrush = Ui.R("AccentBrush"); return card;
        }
    }
}
