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
            sp.Children.Add(stats); ConvertedLine(sp);   // 1.6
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
                sp.Children.Add(tot); ConvertedLine(sp);   // 1.6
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
            var card = Ui.Card(box, 16); card.Margin = new Thickness(0, 0, 0, 14); card.Background = Ui.R("PanelHi"); return card;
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
            sp.Children.Add(stats); if (all.Any(s => s.Original.HasValue)) ConvertedLine(sp);   // 1.6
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
                        d.Bills.Add(new Bill { Name = ss.Name, Amount = ss.Original ?? ss.Amount, NextDue = Dates.Str(ss.Semi ? TwiceMonthly.OnOrAfter(ss.Days, ss.Next.AddDays(-4)) : ss.Next), Repeat = ss.IntervalDays == 7 ? "weekly" : ss.IntervalDays == 91 ? "quarterly" : ss.IntervalDays >= 365 ? "yearly" : "monthly", Merchant = ss.Key, Category = string.IsNullOrEmpty(ss.Category) ? "subscriptions" : ss.Category, Currency = ss.OriginalCurrency ?? Home, Days = ss.Days, Weekend = ss.Semi && ss.Weekend != "" ? ss.Weekend : null, Holidays = ss.Holidays });
                        Save(ss.Name + " is now a bill - you'll get a reminder before it's due.");
                    }));
                    acts.Children.Add(B("Hide", () => { if (!d.IgnoredSubs.Contains(ss.Key)) d.IgnoredSubs.Add(ss.Key); Save("Okay - " + ss.Name + " won't be listed."); }));
                    var name = new StackPanel(); name.Children.Add(new TextBlock { Text = s.Name, FontWeight = FontWeights.SemiBold }); name.Children.Add(Ui.Muted(d.CatName(s.Category) + (s.Gaming ? " \u00B7 gaming" : "") + " \u00B7 " + s.Count + " payments" + (s.Original.HasValue ? " \u00B7 converted from " + Money.Fmt(s.Original.Value, s.OriginalCurrency) : ""), 11));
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

        // ================= Bills (1.5: and pay - money in on a schedule, twice a month if you like, moved off weekends by its rule)
        Bill editBill; bool newBill, newPay;
        FrameworkElement BillsPage()
        {
            var d = c.D; var sp = new StackPanel();
            sp.Children.Add(W.PageHead("Bills, pay and reminders", "Due dates with a reminder a few days before (through Hallow Hub when it runs), and when pay comes in. Reminders only - nothing is ever paid by Hallow Financials.",
                Ui.Btn("Add pay", () => { newPay = true; newBill = false; editBill = null; BuildPage(); }), new Border { Width = 8 }, Ui.Btn("Add bill", () => { newBill = true; newPay = false; editBill = null; BuildPage(); }, true)));
            if (newBill || newPay || editBill != null) sp.Children.Add(BillEditor());
            var soon = d.Bills.SelectMany(b => Bills.Occurrences(b, c.Today, c.Today.AddDays(30)).Select(o => new { b, o })).OrderBy(x => x.o).ToList();
            var paySoon = d.Incomes.SelectMany(b => Bills.Occurrences(b, c.Today, c.Today.AddDays(30)).Select(o => new { b, o })).ToList();
            var stats = new WrapPanel();
            stats.Children.Add(W.Stat("Next 7 days", soon.Count(x => x.o <= c.Today.AddDays(7)).ToString(), Money.Fmt(soon.Where(x => x.o <= c.Today.AddDays(7)).Sum(x => Rates.BillAmount(d, x.b)), Home) + " expected"));
            stats.Children.Add(W.Stat("Next 30 days", soon.Count.ToString(), Money.Fmt(soon.Sum(x => Rates.BillAmount(d, x.b)), Home) + " expected"));
            if (d.Incomes.Count > 0) stats.Children.Add(W.Stat("Pay in 30 days", paySoon.Count.ToString(), Money.Fmt(paySoon.Sum(x => Rates.BillAmount(d, x.b)), Home) + " expected", "Green"));
            stats.Children.Add(W.Stat("Reminders", c.S.Reminders ? "On" : "Off", c.S.Reminders ? "a note a few days before each bill" : "turn them on in Settings"));
            sp.Children.Add(stats); if (Bills.All(d).Any(b => Rates.IsConverted(d, b))) ConvertedLine(sp);   // 1.6
            // pay found in your transactions that isn't on the schedule yet
            var keys = new HashSet<string>(d.Incomes.Select(b => b.Merchant).Where(k => !string.IsNullOrEmpty(k)).Concat(d.Incomes.Select(b => Categorizer.MerchantKey(b.Name))));
            foreach (var f in Recurring.Find(d, c.Today, true).Where(s => !s.Stopped && !s.Cancelled && !keys.Contains(s.Key) && s.Category == "income" && !s.Key.Contains("interest") && !s.Key.Contains("dividend")).Take(2))   // pay, not interest
            {
                var ff = f;
                var add = Ui.Btn("Add to the schedule", () =>
                {
                    editBill = new Bill { Name = ff.Name, Amount = ff.Original ?? ff.Amount, Currency = ff.OriginalCurrency ?? Home, Merchant = ff.Key, Category = "income", Income = true, Repeat = ff.IntervalDays == 7 ? "weekly" : "monthly", Days = ff.Days, Weekend = ff.Weekend, Holidays = ff.Holidays,
                        NextDue = Dates.Str(ff.Semi ? TwiceMonthly.OnOrAfter(ff.Days, ff.Next.AddDays(-4)) : ff.Next), RemindDays = 0 };
                    newBill = newPay = false; BuildPage();
                });
                var dp = new DockPanel(); DockPanel.SetDock(add, Dock.Right); dp.Children.Add(add);
                dp.Children.Add(new TextBlock { Text = "Regular pay found: " + f.Name + ", " + Money.Fmt(f.Amount, Home) + " " + (f.Semi ? TwiceMonthly.Label(f.Days) : f.Every) + (f.Semi && f.Weekend.Length > 0 ? " (" + WorkDays.RuleLabel(f.Weekend, f.Holidays) + ")" : "") + ", next " + Dates.Nice(Dates.Str(f.Next)) + ".", TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 12, 0) });
                sp.Children.Add(new Border { Background = Ui.R("LilacBg"), CornerRadius = new CornerRadius(12), Padding = new Thickness(12, 8, 8, 8), Margin = new Thickness(0, 0, 0, 10), Child = dp });
            }
            sp.Children.Add(BillCalendar(5));
            Func<List<Bill>, string, FrameworkElement> table = (list, title) =>
            {
                var rows = new List<UIElement[]>();
                foreach (var b in list)
                {
                    var next = Bills.Next(b, c.Today); var due = next == DateTime.MinValue ? Dates.Parse(b.NextDue) : next; var days = (int)(due - c.Today).TotalDays;
                    var rule = Bills.RuleLabel(b);
                    var name = new StackPanel(); name.Children.Add(new TextBlock { Text = b.Name, FontWeight = FontWeights.SemiBold });
                    name.Children.Add(Ui.Muted((b.Income ? "pay" : d.CatName(b.Category)) + (b.LastPaid.Length > 0 ? " \u00B7 last " + (b.Income ? "came in " : "paid ") + Dates.Nice(b.LastPaid) : "") + (b.Paused ? " \u00B7 paused" : ""), 11));
                    var rep = new StackPanel(); rep.Children.Add(W.Cell(Bills.RepeatLabel(b), "TextSoft")); if (rule.Length > 0) { var rl = Ui.Muted(rule, 10.5); rl.TextWrapping = TextWrapping.Wrap; rep.Children.Add(rl); }
                    rows.Add(new UIElement[] { name, W.Cell(b.Amount.HasValue ? (b.Income ? "+" : "") + Money.Fmt(b.Amount.Value, string.IsNullOrEmpty(b.Currency) ? Home : b.Currency) : "-", b.Income ? "Green" : null, true, true),
                        W.Cell(Dates.Nice(Dates.Str(due)), days <= 3 && days >= 0 && !b.Income ? "Amber" : "TextSoft", true),
                        W.Cell(b.Paused ? "-" : days < 0 ? "overdue" : Due(due), days <= 3 && !b.Income ? "Amber" : "Muted"), rep, W.Cell(b.Income ? "-" : b.RemindDays + " days before", "Muted") });
                }
                var box = new StackPanel(); box.Children.Add(new Border { Height = 4 });
                box.Children.Add(W.Table(new double[] { 0, 120, 130, 110, 230, 120 }, new[] { title, " Amount", b0(title), "", "Repeats", "Reminder" }, rows, i => { editBill = list[i]; newBill = newPay = false; BuildPage(); }));
                var card = Ui.Card(box, 0); card.Margin = new Thickness(0, 0, 0, 14); return card;
            };
            var bl = d.Bills.OrderBy(b => b.Paused).ThenBy(b => Bills.Next(b, c.Today)).ToList();
            if (bl.Count == 0) sp.Children.Add(Ui.Muted("No bills yet. Add them here, or use \"Make a bill\" on the Subscriptions page.", 12.5, 14));
            else sp.Children.Add(table(bl, "Bill"));
            var pl = d.Incomes.OrderBy(b => b.Paused).ThenBy(b => Bills.Next(b, c.Today)).ToList();
            if (pl.Count > 0) sp.Children.Add(table(pl, "Pay"));
            return Wrap(sp);
        }
        static string b0(string title) { return title == "Pay" ? "Next pay day" : "Next due"; }
        FrameworkElement BillEditor()
        {
            var d = c.D; var b = editBill;
            bool isNew = b == null || (!d.Bills.Contains(b) && !d.Incomes.Contains(b)); bool pay = b != null ? b.Income : newPay;
            var draft = b;   // "Add to the schedule" hands over a filled-in new one
            var box = new StackPanel();
            box.Children.Add(Ui.T(isNew ? (pay ? "New pay" : "New bill") : "Edit " + b.Name, 14, true, null, 8));
            var g = new WrapPanel();
            var name = Ui.Field(draft == null ? "" : draft.Name, 220); g.Children.Add(Pad(W.Labeled("Name", name)));
            var amt = Ui.Field(draft == null || !draft.Amount.HasValue ? "" : draft.Amount.Value.ToString("0.00", CultureInfo.InvariantCulture), 110); g.Children.Add(Pad(W.Labeled("Amount" + (draft != null && !string.IsNullOrEmpty(draft.Currency) && !Rates.IsHome(d, draft.Currency) ? " in " + draft.Currency.ToUpperInvariant() : "") + " (optional)", amt)));
            var due = Ui.Field(draft == null ? Dates.Str(c.Today.AddDays(7)) : draft.NextDue, 120); g.Children.Add(Pad(W.Labeled(pay ? "Next pay date (yyyy-mm-dd)" : "Next due (yyyy-mm-dd)", due)));
            string rep = draft == null ? "monthly" : draft.Semi ? "twice" : draft.Repeat;
            var twice = new WrapPanel { Visibility = rep == "twice" ? Visibility.Visible : Visibility.Collapsed };
            g.Children.Add(Pad(W.Labeled("Repeats", W.Pick(new List<string[]> { new[] { "once", "Once" }, new[] { "weekly", "Weekly" }, new[] { "twice", "Twice a month" }, new[] { "monthly", "Monthly" }, new[] { "quarterly", "Every 3 months" }, new[] { "yearly", "Yearly" } }, rep,
                v => { rep = v; twice.Visibility = v == "twice" ? Visibility.Visible : Visibility.Collapsed; }, 150))));
            string remind = draft == null ? "3" : draft.RemindDays.ToString();
            if (!pay) g.Children.Add(Pad(W.Labeled("Remind me", W.Pick(new List<string[]> { new[] { "0", "On the day" }, new[] { "1", "1 day before" }, new[] { "2", "2 days before" }, new[] { "3", "3 days before" }, new[] { "5", "5 days before" }, new[] { "7", "A week before" } }, remind, v => remind = v, 150))));
            string cat = draft == null ? (pay ? "income" : "bills") : draft.Category;
            if (!pay) g.Children.Add(Pad(W.Labeled("Category", W.Pick(W.CategoryOptions(d, false), cat, v => cat = v, 170))));
            string merchant = draft == null ? "" : draft.Merchant ?? "";
            if (pay)
            {
                // which payments are this pay (so the forecast doesn't count the found pay as well)
                var srcs = new List<string[]> { new[] { "", "(none)" } };
                srcs.AddRange(Recurring.Find(d, c.Today, true).Select(s => new[] { s.Key, s.Name }));
                if (merchant.Length > 0 && !srcs.Any(s => s[0] == merchant)) srcs.Add(new[] { merchant, Categorizer.MerchantName(merchant) });
                g.Children.Add(Pad(W.Labeled("Payments from", W.Pick(srcs, merchant, v => merchant = v, 190))));
            }
            box.Children.Add(g);
            // twice a month: the two days
            var dayOpts = Enumerable.Range(1, 30).Select(i => new[] { i.ToString(), TwiceMonthly.Ordinal(i) }).ToList(); dayOpts.Add(new[] { "31", "Last day" });
            int d1 = draft != null && draft.Semi ? draft.Days[0] : 1, d2 = draft != null && draft.Semi ? draft.Days[1] : 15;
            twice.Children.Add(Pad(W.Labeled("First day", W.Pick(dayOpts, d1.ToString(), v => d1 = int.Parse(v), 120))));
            twice.Children.Add(Pad(W.Labeled("Second day", W.Pick(dayOpts, d2.ToString(), v => d2 = int.Parse(v), 120))));
            box.Children.Add(twice);
            // the weekend rule
            var wr = new WrapPanel();
            string weekend = draft == null ? (pay ? "before" : "") : draft.Weekend ?? "";
            wr.Children.Add(Pad(W.Labeled("If it lands on a weekend", W.Pick(new List<string[]> { new[] { "", "Keep the date" }, new[] { "before", "The working day before (Friday)" }, new[] { "after", "The working day after (Monday)" } }, weekend, v => weekend = v, 250))));
            box.Children.Add(wr);
            if (draft != null) { var nx = Bills.Next(draft, c.Today); if (nx != DateTime.MinValue && Dates.Str(nx) != draft.NextDue) box.Children.Add(Ui.Muted("Next, as moved: " + nx.ToString("ddd d MMM yyyy", CultureInfo.InvariantCulture) + " (the date above is kept as it is, so the schedule stays on its days)", 11, 8)); }
            var hol = Ui.Switch("Count US bank holidays as closed days too", draft != null ? draft.Holidays : NetWorth.Same(Home, "USD"), null); box.Children.Add(hol);
            var paused = Ui.Switch(pay ? "Paused (left out of the forecast)" : "Paused (no reminders)", draft != null && draft.Paused, null); paused.Margin = new Thickness(0, 6, 0, 0); box.Children.Add(paused);
            var msg = new TextBlock { Foreground = Ui.R("Red"), Margin = new Thickness(0, 6, 0, 6) }; box.Children.Add(msg);
            var row = new WrapPanel();
            row.Children.Add(Ui.Btn("Save", () =>
            {
                DateTime dt; decimal v = 0;
                if (name.Text.Trim().Length == 0) { msg.Text = pay ? "Give it a name (\"Pay\", \"Acme Works\")." : "Give the bill a name."; return; }
                if (!DateTime.TryParseExact(due.Text.Trim(), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out dt)) { msg.Text = "Write the date as yyyy-mm-dd."; return; }
                if (amt.Text.Trim().Length > 0 && !Money.TryParse(amt.Text, false, out v)) { msg.Text = "The amount isn't a number."; return; }
                if (rep == "twice" && !TwiceMonthly.Valid(new[] { d1, d2 })) { msg.Text = "Pick two different days."; return; }
                if (isNew) { b = draft ?? new Bill { Currency = Home }; b.Income = pay; (pay ? d.Incomes : d.Bills).Add(b); }
                b.Name = name.Text.Trim(); b.Amount = amt.Text.Trim().Length > 0 ? Math.Abs(v) : (decimal?)null; b.Paused = paused.IsChecked == true;
                if (rep == "twice") { b.Days = new[] { Math.Min(d1, d2), Math.Max(d1, d2) }; b.Repeat = "monthly"; dt = TwiceMonthly.OnOrAfter(b.Days, dt); }
                else { b.Days = null; b.Repeat = rep; }
                b.NextDue = Dates.Str(dt);
                b.Weekend = weekend == "" ? null : weekend; b.Holidays = weekend != "" && hol.IsChecked == true;
                if (pay) { b.RemindDays = 0; b.Category = "income"; b.Merchant = merchant; } else { b.RemindDays = int.Parse(remind); b.Category = cat; }
                if (string.IsNullOrEmpty(b.Merchant)) b.Merchant = "";
                if (b.LastPaid == null) b.LastPaid = "";
                editBill = null; newBill = newPay = false; Save("Saved " + b.Name + ".");
            }, true));
            row.Children.Add(Ui.Btn("Cancel", () => { editBill = null; newBill = newPay = false; BuildPage(); }));
            if (!isNew) row.Children.Add(Ui.Danger("Delete", () =>
            {
                if (!Dialogs.Confirm(this, "Delete " + b.Name + "?", pay ? "It's taken out of the forecast. Your transactions aren't touched." : "Its reminders stop. Your transactions aren't touched.", "Delete", true)) return;
                d.Bills.Remove(b); d.Incomes.Remove(b); editBill = null; Save("Deleted.");
            }));
            box.Children.Add(row);
            var card = Ui.Card(box, 16); card.Margin = new Thickness(0, 0, 0, 14); card.Background = Ui.R("PanelHi"); return card;
        }
    }
}
