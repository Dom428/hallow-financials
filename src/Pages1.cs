// Hallow Financials pages: Overview, Accounts (with the account editor) and Transactions (search, filters, changing a category and
// "always categorise like this?").
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;

namespace HallowFinancials
{
    public partial class MainWindow
    {
        string Home { get { return c.D.HomeCurrency; } }
        string ThisMonth { get { return Dates.MonthKey(c.Today); } }
        void ResetPageState() { editAccount = null; newAccount = false; learn = null; search = ""; acctFilter = ""; monthFilter = ""; catFilter = null; csv = null; ofx = null; editBill = null; editBudget = null; editRule = null; month = null; backupMsg = null; splitTxn = null; splitRows = null; splitUndo = null; openSplits.Clear(); ClearReceipts(); }

        // ================= Overview
        FrameworkElement OverviewPage()
        {
            var d = c.D; var sp = new StackPanel();
            sp.Children.Add(W.PageHead("Overview", Dates.MonthLabel(ThisMonth) + " \u00B7 everything here stays encrypted on this PC"));
            if (d.Accounts.Count == 0)
            {
                sp.Children.Add(W.Note("Start by adding your accounts (checking, savings, credit card...) on the Accounts page, then import a CSV, OFX or QFX statement from your bank's website on the Import page.", "Lilac", "LilacBg", "circle-info"));
                sp.Children.Add(Ui.Row(Ui.Btn("Add an account", () => { newAccount = true; Show("accounts"); }, true), Ui.Btn("Import a statement", () => Show("import"))));
                return Wrap(sp);
            }
            var nw = NetWorth.Series(d, c.Today, 13);
            var now = nw[nw.Count - 1]; var prev = nw.Count > 1 ? nw[nw.Count - 2] : now;
            var spent = Spending.Total(d, ThisMonth); var lastKey = Dates.MonthKey(c.Today.AddMonths(-1)); var spentLast = Spending.Total(d, lastKey);
            var income = Spending.IncomeTotal(d, ThisMonth);
            var stats = new WrapPanel();
            stats.Children.Add(W.Stat("Net worth", Money.Fmt(now.Total, Home), (now.Total - prev.Total >= 0 ? "up " : "down ") + Money.Fmt(Math.Abs(now.Total - prev.Total), Home) + " since last month end"));
            stats.Children.Add(W.Stat("Spent this month", Money.Fmt(spent, Home), Money.Fmt(spentLast, Home) + " in all of " + Dates.MonthLabel(lastKey)));
            stats.Children.Add(W.Stat("Income this month", Money.Fmt(income, Home), "transfers between your accounts aren't counted"));
            var subs = Recurring.Find(d, c.Today).Where(s => !s.Cancelled && !s.Stopped && !s.BillLike).ToList();
            stats.Children.Add(W.Stat("Subscriptions", subs.Count.ToString(), Money.Fmt(subs.Sum(s => s.Yearly), Home) + " a year"));
            sp.Children.Add(stats); ConvertedLine(sp);   // 1.6
            var g = new Grid(); g.ColumnDefinitions.Add(new ColumnDefinition()); g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(16) }); g.ColumnDefinitions.Add(new ColumnDefinition());
            // spending per month
            var months = Dates.LastMonths(c.Today, 12);
            var bars = new BarChart { Height = 210, Currency = Home, Labels = months.Select(Dates.ShortMonth).ToList(), Values = months.Select(m => Spending.Total(d, m)).ToList(), Highlight = 11 };
            bars.Describe("Spending per month, last 12 months: " + string.Join(", ", months.Select((m, i) => Dates.MonthLabel(m) + " " + Money.Fmt(bars.Values[i], Home))));
            var left = new StackPanel(); left.Children.Add(Ui.Caps("Spending per month")); left.Children.Add(new Border { Height = 8 }); left.Children.Add(bars);
            g.Children.Add(Ui.Card(left, 14));
            // this month by category
            var byCat = Spending.ByCategory(d, ThisMonth).Where(kv => kv.Value > 0).OrderByDescending(kv => kv.Value).ToList();
            var right = new StackPanel(); right.Children.Add(Ui.Caps("This month by category")); right.Children.Add(new Border { Height = 8 });
            var rg = new Grid(); rg.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(170) }); rg.ColumnDefinitions.Add(new ColumnDefinition());
            var donut = new DonutChart { Width = 160, Height = 160, Currency = Home, Labels = byCat.Take(8).Select(kv => d.CatName(kv.Key)).ToList(), Values = byCat.Take(8).Select(kv => kv.Value).ToList(), Center = Money.Short(spent, Home) };
            donut.Describe("This month's spending by category: " + string.Join(", ", byCat.Select(kv => d.CatName(kv.Key) + " " + Money.Fmt(kv.Value, Home))));
            rg.Children.Add(donut);
            var leg = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            for (int i = 0; i < Math.Min(8, byCat.Count); i++) leg.Children.Add(W.Legend(ChartBase.Color(i), d.CatName(byCat[i].Key), Money.Fmt(byCat[i].Value, Home)));
            if (byCat.Count == 0) leg.Children.Add(Ui.Muted("Nothing spent yet this month.", 12));
            Grid.SetColumn(leg, 1); rg.Children.Add(leg); right.Children.Add(rg);
            var rc = Ui.Card(right, 14); Grid.SetColumn(rc, 2); g.Children.Add(rc);
            sp.Children.Add(g); sp.Children.Add(new Border { Height = 14 });
            // bills due soon + budgets
            var g2 = new Grid(); g2.ColumnDefinitions.Add(new ColumnDefinition()); g2.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(16) }); g2.ColumnDefinitions.Add(new ColumnDefinition());
            var bl = new StackPanel(); bl.Children.Add(Ui.Caps(d.Incomes.Count > 0 ? "Bills and pay in the next 14 days" : "Bills in the next 14 days")); bl.Children.Add(new Border { Height = 8 });
            var due = Bills.All(d).SelectMany(b => Bills.Occurrences(b, c.Today, c.Today.AddDays(14)).Select(o => new { b, o })).OrderBy(x => x.o).Take(6).ToList();   // 1.5: pay too
            if (due.Count == 0) bl.Children.Add(Ui.Muted("Nothing due.", 12));
            foreach (var x in due) bl.Children.Add(W.Legend(x.b.Income ? "Green" : x.o <= c.Today.AddDays(3) ? "Amber" : "Chart2", x.b.Name + (x.b.Income ? " (pay)" : ""), x.b.Amount.HasValue ? (x.b.Income ? "+" : "") + Money.Fmt(x.b.Amount.Value, string.IsNullOrEmpty(x.b.Currency) ? Home : x.b.Currency) : "", Due(x.o)));
            bl.Children.Add(Ui.Muted("Reminders only - nothing is ever paid automatically.", 11, 0));
            g2.Children.Add(Ui.Card(bl, 14));
            var bu = new StackPanel(); bu.Children.Add(Ui.Caps("Budgets this month")); bu.Children.Add(new Border { Height = 8 });
            if (d.Budgets.Count == 0) bu.Children.Add(Ui.Muted("No budgets yet - add one on the Budgets page.", 12));
            foreach (var b in d.Budgets.Take(6)) bu.Children.Add(BudgetLine(Budgets.For(d, b, ThisMonth), true));
            var buc = Ui.Card(bu, 14); Grid.SetColumn(buc, 2); g2.Children.Add(buc);
            sp.Children.Add(g2);
            return Wrap(sp);
        }
        string Due(DateTime d) { var n = (int)(d - c.Today).TotalDays; return n <= 0 ? "today" : n == 1 ? "tomorrow" : "in " + n + " days"; }

        // ================= Accounts
        Account editAccount; bool newAccount;
        FrameworkElement AccountsPage()
        {
            var d = c.D; var sp = new StackPanel();
            sp.Children.Add(W.PageHead("Accounts", "Balances come from the starting balance you typed, the transactions since, and any balance a statement or your bank connection gave.", Ui.Btn("Add account", () => { newAccount = true; editAccount = null; BuildPage(); }, true)));
            if (newAccount || editAccount != null) sp.Children.Add(AccountEditor());
            var rows = new List<UIElement[]>(); var list = d.Accounts.OrderBy(a => a.Closed).ThenBy(a => Array.IndexOf(AccountTypes.All, a.Type)).ThenBy(a => a.Name).ToList();
            foreach (var a in list)
            {
                var last = d.Txns.Where(t => t.AccountId == a.Id).Select(t => t.Date).DefaultIfEmpty("").Max();
                var name = new StackPanel(); var top = new StackPanel { Orientation = Orientation.Horizontal };
                var ic = Icons.Make(AccountTypes.Icon(a.Type), 13, Ui.R("Lilac")); ic.Margin = new Thickness(0, 0, 8, 0); top.Children.Add(ic);
                top.Children.Add(new TextBlock { Text = a.Name, FontWeight = FontWeights.SemiBold }); name.Children.Add(top);
                var sub = (a.Bank.Length > 0 ? a.Bank : "") + (a.Mask.Length > 0 ? (a.Bank.Length > 0 ? " \u00B7 " : "") + "\u2022\u2022" + a.Mask : "") + (a.SimpleFinId != null ? " \u00B7 bank connection" : "") + (a.Closed ? " \u00B7 closed" : "");
                if (sub.Length > 0) name.Children.Add(Ui.Muted(sub, 11));
                rows.Add(new UIElement[] { name, W.Cell(AccountTypes.Label(a.Type), "TextSoft"), W.Cell(a.Currency, "Muted", true), W.Cell(last.Length > 0 ? Dates.Nice(last) : "-", "Muted"), Balance(a, 13) });
            }
            if (list.Count == 0) sp.Children.Add(Ui.Muted("No accounts yet.", 12.5));
            else sp.Children.Add(Ui.Card(W.Table(new double[] { 0, 190, 80, 140, 160 }, new[] { "Account", "Type", "Currency", "Last transaction", "Balance" }, rows, i => { editAccount = list[i]; newAccount = false; BuildPage(); }), 0));
            ConvertedLine(sp, 10);   // 1.6
            var others = NetWorth.Others(d);
            if (others.Count > 0) sp.Children.Add(Ui.Muted(others.Count + " account" + (others.Count == 1 ? " is" : "s are") + " in another currency than " + Home + " - shown with their own balance, but not added into net worth or insights (no exchange rates are fetched - type your own in Settings > Exchange rates to add them).", 11.5, 0));
            return Wrap(sp);
        }
        FrameworkElement AccountEditor()
        {
            var d = c.D; var a = editAccount; bool isNew = a == null;
            var box = new StackPanel();
            box.Children.Add(Ui.T(isNew ? "New account" : "Edit " + a.Name, 15, true, null, 10));
            var g = new WrapPanel();
            var name = Ui.Field(isNew ? "" : a.Name, 260); g.Children.Add(Pad(W.Labeled("Name", name)));
            string type = isNew ? "checking" : a.Type;
            var typeOpts = AccountTypes.All.Select(t => new[] { t, AccountTypes.Label(t) }).ToList();
            var tp = W.Pick(typeOpts, type, v => type = v, 220); g.Children.Add(Pad(W.Labeled("Type", tp)));
            var cur = Ui.Field(isNew ? Home : a.Currency, 80); g.Children.Add(Pad(W.Labeled("Currency", cur)));
            var bank = Ui.Field(isNew ? "" : a.Bank, 200); g.Children.Add(Pad(W.Labeled("Bank (optional)", bank)));
            box.Children.Add(g);
            var g2 = new WrapPanel();
            var start = Ui.Field(isNew ? "0.00" : a.StartBalance.ToString("0.00", CultureInfo.InvariantCulture), 140); g2.Children.Add(Pad(W.Labeled("Starting balance (owed = negative)", start)));
            var sdate = Ui.Field(isNew ? Dates.Str(c.Today.AddDays(-1)) : a.StartDate, 130); g2.Children.Add(Pad(W.Labeled("On (yyyy-mm-dd)", sdate)));
            var nowBal = Ui.Field("", 140); g2.Children.Add(Pad(W.Labeled(isNew ? "" : "Or: today's balance is", nowBal)));
            if (isNew) nowBal.Visibility = Visibility.Collapsed;
            box.Children.Add(g2);
            box.Children.Add(Ui.Muted("Investment accounts are balance only: type today's balance whenever you like and net worth follows it. Hallow Financials doesn't track holdings, prices or performance, and never suggests what to buy or sell.", 11.5, 10));
            CheckBox closed = null; if (!isNew) { closed = Ui.Switch("Closed (kept for history, hidden from pickers)", a.Closed, null); box.Children.Add(closed); }
            var msg = new TextBlock { Foreground = Ui.R("Red"), Margin = new Thickness(0, 6, 0, 6), TextWrapping = TextWrapping.Wrap }; box.Children.Add(msg);
            var row = new WrapPanel();
            row.Children.Add(Ui.Btn("Save", () =>
            {
                decimal sb; DateTime sd;
                if (name.Text.Trim().Length == 0) { msg.Text = "Give the account a name."; return; }
                if (!System.Text.RegularExpressions.Regex.IsMatch(cur.Text.Trim(), "^[A-Za-z]{3}$")) { msg.Text = "Currency is a 3-letter code like USD, EUR or GBP."; return; }
                if (!Money.TryParse(start.Text, false, out sb)) { msg.Text = "The starting balance isn't a number."; return; }
                if (!DateTime.TryParseExact(sdate.Text.Trim(), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out sd)) { msg.Text = "Write the date as yyyy-mm-dd."; return; }
                if (isNew) { a = new Account(); d.Accounts.Add(a); }
                a.Name = name.Text.Trim(); a.Type = type; a.Currency = cur.Text.Trim().ToUpperInvariant(); a.Bank = bank.Text.Trim(); a.StartBalance = sb; a.StartDate = Dates.Str(sd);
                if (closed != null) a.Closed = closed.IsChecked == true;
                decimal nb; if (!isNew && nowBal.Text.Trim().Length > 0) { if (!Money.TryParse(nowBal.Text, false, out nb)) { msg.Text = "Today's balance isn't a number."; return; } Importer.SetCheckpoint(a, Dates.Str(c.Today), nb, "manual"); }
                if (d.Accounts.Count == 1) d.HomeCurrency = a.Currency;
                editAccount = null; newAccount = false; Save("Saved " + a.Name + ".");
            }, true));
            row.Children.Add(Ui.Btn("Cancel", () => { editAccount = null; newAccount = false; BuildPage(); }));
            if (!isNew) row.Children.Add(Ui.Danger("Delete", () =>
            {
                int n = d.Txns.Count(t => t.AccountId == a.Id);
                if (!Dialogs.Confirm(this, "Delete " + a.Name + "?", "Its " + n + " transactions " + (d.Txns.Any(t => t.AccountId == a.Id && t.Receipts != null) ? "and their receipts " : "") + "are deleted with it (the daily encrypted backups still have them for 14 days).", "Delete", true)) return;
                foreach (var t in d.Txns.Where(t => t.AccountId == a.Id && t.TransferId != null).ToList()) Transfers.Unpair(d, t);
                d.Txns.RemoveAll(t => t.AccountId == a.Id); d.Accounts.Remove(a); editAccount = null; Save("Deleted.");
            }));
            box.Children.Add(row);
            var card = Ui.Card(box, 16); card.Margin = new Thickness(0, 0, 0, 14); card.Background = Ui.R("PanelHi");
            return card;
        }
        static FrameworkElement Pad(FrameworkElement e) { e.Margin = new Thickness(0, 0, 14, 8); return e; }

        // ================= Transactions
        string search = "", acctFilter = "", monthFilter = "", catFilter; string[] learn;   // learn: merchant key, category id, merchant name
        bool newTxn;
        FrameworkElement TransactionsPage()
        {
            var d = c.D; var dock = new DockPanel { Margin = new Thickness(24, 18, 24, 12) };
            var head = W.PageHead("Transactions", null, Ui.Ghost("Add cash / manual", () => { newTxn = true; BuildPage(); }), Ui.Btn("Import", () => Show("import"), true));
            DockPanel.SetDock(head, Dock.Top); dock.Children.Add(head);
            // filters
            var f = new WrapPanel { Margin = new Thickness(0, 0, 0, 10) };
            var sb = Ui.Field(search, 240); sb.ToolTip = "Search descriptions, memos and notes"; AutomationName(sb, "Search");
            sb.TextChanged += (s, e) => { search = sb.Text; FillTxns(); };
            var sg = new Grid { Width = 240, Margin = new Thickness(0, 0, 8, 0) }; sg.Children.Add(sb);
            var hint = Ui.Muted("Search", 12); hint.Margin = new Thickness(11, 0, 0, 0); hint.VerticalAlignment = VerticalAlignment.Center; hint.IsHitTestVisible = false; hint.FontFamily = Ui.Mono;
            hint.Visibility = search.Length == 0 ? Visibility.Visible : Visibility.Collapsed; sb.TextChanged += (s, e) => hint.Visibility = sb.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
            sg.Children.Add(hint); f.Children.Add(sg);
            var ao = new List<string[]> { new[] { "", "All accounts" } }; ao.AddRange(d.Accounts.Select(a => new[] { a.Id, a.Name }));
            f.Children.Add(W.Pick(ao, acctFilter, v => { acctFilter = v; BuildPage(); }, 190));
            var mo = new List<string[]> { new[] { "", "All months" } }; mo.AddRange(d.Txns.Select(t => t.Month).Distinct().OrderByDescending(x => x).Take(36).Select(m => new[] { m, Dates.MonthLabel(m) }));
            f.Children.Add(W.Pick(mo, monthFilter, v => { monthFilter = v; BuildPage(); }, 150));
            var co = new List<string[]> { new[] { "*", "All categories" } }; co.AddRange(W.CategoryOptions(d));
            f.Children.Add(W.Pick(co, catFilter ?? "*", v => { catFilter = v == "*" ? null : v; BuildPage(); }, 180));
            var ro = new SwitchToggle { Content = "Has a receipt", Style = Ui.S("Chip"), IsChecked = receiptOnly, VerticalAlignment = VerticalAlignment.Center }; ro.Click += (s, e) => { receiptOnly = ro.IsChecked == true; FillTxns(); }; f.Children.Add(ro);   // 1.6
            DockPanel.SetDock(f, Dock.Top); dock.Children.Add(f);
            if (learn != null) { var lb = LearnBar(); DockPanel.SetDock(lb, Dock.Top); dock.Children.Add(lb); }
            if (newTxn) { var ed = TxnEditor(); DockPanel.SetDock(ed, Dock.Top); dock.Children.Add(ed); }
            if (splitUndo != null) { var ub = SplitUndoBar(); DockPanel.SetDock(ub, Dock.Top); dock.Children.Add(ub); }   // 1.5
            if (splitTxn != null) { var se = SplitEditor(); DockPanel.SetDock(se, Dock.Top); dock.Children.Add(se); }
            if (receiptUndo != null) { var rb = ReceiptUndoBar(); DockPanel.SetDock(rb, Dock.Top); dock.Children.Add(rb); }   // 1.6
            if (receiptTxn != null && !d.Txns.Contains(receiptTxn)) { receiptTxn = null; ShowReceipt(null); }
            if (receiptTxn != null) { var rc = ReceiptCard(); DockPanel.SetDock(rc, Dock.Top); dock.Children.Add(rc); }
            txnSum = new TextBlock { TextWrapping = TextWrapping.Wrap, FontFamily = Ui.Mono, FontSize = 11.5, Foreground = Ui.R("Muted"), Margin = new Thickness(0, 6, 0, 0) };
            DockPanel.SetDock(txnSum, Dock.Bottom); dock.Children.Add(txnSum);
            txnHost = Ui.Card(null, 0); dock.Children.Add(txnHost);
            FillTxns();
            return dock;
        }
        Border txnHost; TextBlock txnSum;
        void FillTxns()
        {
            if (txnHost == null) return;
            var d = c.D;
            var q = search.Trim().ToLowerInvariant();
            // 1.5: the category filter finds a split by any of its parts (and the sums count only those parts); search reads the parts' notes too
            var all = d.Txns.Where(t => (acctFilter == "" || t.AccountId == acctFilter) && (monthFilter == "" || t.Month == monthFilter) && (catFilter == null || Splits.InCategory(t, catFilter)) && (!receiptOnly || Receipts.Count(t) > 0)
                && (q.Length == 0 || (t.Description + " " + t.Memo + " " + t.Note + (t.IsSplit ? " " + string.Join(" ", t.Splits.Select(p => p.Note)) : "")).ToLowerInvariant().Contains(q))).OrderByDescending(t => t.Date).ThenBy(t => t.Description).ToList();
            var shown = all.Take(400).ToList();
            var counted = catFilter == null ? Splits.Expand(all).ToList() : Splits.Expand(all).Where(p => (p.Category ?? "") == catFilter).ToList();
            counted = counted.Select(Rates.InHome(d)).ToList(); var convd = counted.Where(t => t.Original.HasValue).Select(t => t.OriginalCurrency).Distinct().ToList();   // 1.6
            txnSum.Text = all.Count + " transaction" + (all.Count == 1 ? "" : "s") + (all.Count > shown.Count ? " (newest " + shown.Count + " shown - filter to see more)" : "") + " \u00B7 in " + Money.Fmt(counted.Where(t => t.Amount > 0 && !t.IsTransfer).Sum(t => t.Amount), Home) + " \u00B7 out " + Money.Fmt(-counted.Where(t => t.Amount < 0 && !t.IsTransfer).Sum(t => t.Amount), Home) + " (transfers not counted" + (catFilter != null && all.Any(t => t.IsSplit) ? "; of a split, only its " + d.CatName(catFilter) + " part" : "") + ")" + (convd.Count > 0 ? " \u00B7 converted: " + string.Join(", ", convd.Select(x => Rates.Label(Rates.For(d, x)))) : "");
            rowTxns = new List<Txn>();
            var rows = new List<UIElement[]>();
            var catOpts = W.CategoryOptions(d); catOpts.Add(new[] { SplitPick, "Split across categories..." });
            foreach (var t in shown)
            {
                var tt = t; var a = d.AccountById(t.AccountId); var cur = a == null ? Home : a.Currency;
                var desc = new StackPanel(); desc.Children.Add(new TextBlock { Text = t.Description, TextTrimming = TextTrimming.CharacterEllipsis });
                var subtxt = (t.Memo.Length > 0 ? t.Memo : "") + (t.IsTransfer ? (t.Memo.Length > 0 ? " \u00B7 " : "") + "transfer between your accounts" : "");
                if (PhoneExpenses.IsPhone(t)) subtxt = "added on your phone" + (t.Note.Length > 0 ? " \u00B7 " + t.Note : "") + (subtxt.Length > 0 ? " \u00B7 " + subtxt : "");   // 1.3 (undo: Settings > Phone copy)
                if (t.IsSplit && catFilter != null) subtxt = (subtxt.Length > 0 ? subtxt + " \u00B7 " : "") + d.CatName(catFilter) + " part " + Money.Fmt(Splits.AmountIn(t, catFilter), cur);
                if (subtxt.Length > 0) desc.Children.Add(Ui.Muted(subtxt, 10.5));
                if (t.IsSplit)
                {
                    // 1.5: a split is one row with a "Split" marker; a click shows its parts under it
                    bool open = openSplits.Contains(t.Id);
                    var mk = new Button { Style = Ui.S("Ghost"), Padding = new Thickness(8, 3, 8, 3), HorizontalAlignment = HorizontalAlignment.Left, ToolTip = Splits.Describe(d, t) };
                    var mp = new StackPanel { Orientation = Orientation.Horizontal };
                    mp.Children.Add(Ui.Pill("Split", "Lilac", "LilacBg")); mp.Children.Add(new TextBlock { Text = t.Splits.Count + " categories", Margin = new Thickness(8, 0, 6, 0), VerticalAlignment = VerticalAlignment.Center, FontSize = 12 });
                    var chev = Icons.Make("chevron-down", 10, Ui.R("Muted")); chev.VerticalAlignment = VerticalAlignment.Center; if (open) chev.LayoutTransform = new RotateTransform(180); mp.Children.Add(chev);
                    mk.Content = mp; AutomationName(mk, "Split into " + t.Splits.Count + " categories: " + Splits.Describe(d, t) + (open ? " (shown)" : " (show)"));
                    mk.Click += (s, e) => { if (!openSplits.Remove(tt.Id)) openSplits.Add(tt.Id); FillTxns(); };
                    rowTxns.Add(t); rows.Add(new UIElement[] { W.Cell(Dates.Nice(t.Date), "Muted", true), desc, Paperclip(t), W.Cell(a == null ? "?" : a.Name, "TextSoft"), mk, W.MoneyText(t.Amount, cur) });
                    if (open)
                    {
                        foreach (var p in t.Splits)
                        {
                            var pn = new TextBlock { Text = "\u2514  " + p.Note, Foreground = Ui.R("TextSoft"), FontSize = 12, TextTrimming = TextTrimming.CharacterEllipsis, Margin = new Thickness(14, 0, 0, 0) };
                            var pc = W.Cell(d.CatName(p.Category), (catFilter != null && p.Category == catFilter) ? "Text" : "TextSoft"); pc.Margin = new Thickness(10, 0, 0, 0);
                            var pa = W.MoneyText(p.Amount, cur, 12); pa.Foreground = Ui.R("TextSoft");
                            rowTxns.Add(t); rows.Add(new UIElement[] { null, pn, null, null, pc, pa });
                        }
                        var eb = Ui.Ghost("Edit split", () => { OpenSplitEditor(tt); }); eb.Padding = new Thickness(8, 2, 8, 2); eb.HorizontalAlignment = HorizontalAlignment.Left;
                        rowTxns.Add(t); rows.Add(new UIElement[] { null, null, null, null, eb, null });
                    }
                    continue;
                }
                var cat = W.Pick(catOpts, t.Category, v => ChangeCategory(tt, v), 170); cat.Padding = new Thickness(8, 3, 8, 3);
                if (t.CatSource == "learned" || t.CatSource == "rule") cat.ToolTip = "Set by a " + (t.CatSource == "learned" ? "learned " : "") + "rule - pick another to change it";
                rowTxns.Add(t); rows.Add(new UIElement[] { W.Cell(Dates.Nice(t.Date), "Muted", true), desc, Paperclip(t), W.Cell(a == null ? "?" : a.Name, "TextSoft"), cat, W.MoneyText(t.Amount, cur) });
            }
            var table = W.Table(new double[] { 110, 0, 66, 160, 190, 130 }, new[] { "Date", "Description", "", "Account", "Category", "Amount" }, rows);
            DropOnRows(table);   // 1.6
            if (rows.Count == 0) table.Children.Add(new TextBlock { Text = d.Txns.Count == 0 ? "No transactions yet - import a statement." : "Nothing matches.", Foreground = Ui.R("Muted"), Margin = new Thickness(12, 40, 12, 12) });
            txnHost.Child = W.Scroll(table);
        }
        static void AutomationName(FrameworkElement e, string n) { System.Windows.Automation.AutomationProperties.SetName(e, n); }
        void ChangeCategory(Txn t, string cat)
        {
            var d = c.D; if (cat == SplitPick) { OpenSplitEditor(t); return; }   // 1.5
            if (t.Category == cat) return;
            Categorizer.SetCategory(d, t, cat);
            var key = Categorizer.LearnCandidate(d, t);
            var others = key == null ? 0 : d.Txns.Count(x => x != t && x.CatSource != "manual" && x.TransferId == null && !x.IsSplit && Categorizer.MerchantKey(x.Description) == key);
            var hasRule = key != null && d.Rules.Any(r => r.Learned && r.Text == key && r.Category == cat);
            learn = key != null && !hasRule && cat != "" ? new[] { key, cat, Categorizer.MerchantName(key), others.ToString() } : null;
            Save("Changed to " + d.CatName(cat) + ".");
        }
        FrameworkElement LearnBar()
        {
            var d = c.D; var dp = new DockPanel();
            var row = new StackPanel { Orientation = Orientation.Horizontal }; DockPanel.SetDock(row, Dock.Right);
            row.Children.Add(Ui.Btn("Always", () => { var l = learn; var n = Categorizer.Learn(d, l[0], l[1]); learn = null; Save("Learned: " + l[2] + " is always " + d.CatName(l[1]) + (n > 0 ? " (" + n + " more changed)" : "") + "."); }, true));
            row.Children.Add(Ui.Btn("Just this one", () => { Categorizer.JustThisOne(d, learn[0]); learn = null; Save("Okay - only that one."); }));
            dp.Children.Add(row);
            var n2 = int.Parse(learn[3]);
            dp.Children.Add(new TextBlock { Text = "Always categorise \"" + learn[2] + "\" as " + d.CatName(learn[1]) + "?" + (n2 > 0 ? " (" + n2 + " other transaction" + (n2 == 1 ? "" : "s") + " from it would follow; ones you set by hand stay.)" : ""), TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center });
            return new Border { Background = Ui.R("LilacBg"), CornerRadius = new CornerRadius(12), Padding = new Thickness(12, 8, 8, 8), Margin = new Thickness(0, 0, 0, 10), Child = dp };
        }
        FrameworkElement TxnEditor()
        {
            var d = c.D; var box = new StackPanel(); box.Children.Add(Ui.T("Add a transaction", 14, true, null, 8));
            var g = new WrapPanel();
            var date = Ui.Field(Dates.Str(c.Today), 120); g.Children.Add(Pad(W.Labeled("Date", date)));
            var desc = Ui.Field("", 240); g.Children.Add(Pad(W.Labeled("Description", desc)));
            var amt = Ui.Field("", 110); g.Children.Add(Pad(W.Labeled("Amount (spent = negative)", amt)));
            var acc = d.Accounts.FirstOrDefault(a => a.Type == "cash" && !a.Closed) ?? d.Accounts.FirstOrDefault(a => !a.Closed);
            string accId = acc == null ? null : acc.Id; g.Children.Add(Pad(W.Labeled("Account", W.Pick(W.AccountOptions(d), accId, v => accId = v, 170))));
            string cat = ""; g.Children.Add(Pad(W.Labeled("Category", W.Pick(W.CategoryOptions(d), cat, v => cat = v, 170))));
            box.Children.Add(g);
            var msg = new TextBlock { Foreground = Ui.R("Red") }; box.Children.Add(msg);
            box.Children.Add(Ui.Row(Ui.Btn("Add", () =>
            {
                DateTime dt; decimal v;
                if (!DateTime.TryParseExact(date.Text.Trim(), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out dt)) { msg.Text = "Write the date as yyyy-mm-dd."; return; }
                if (!Money.TryParse(amt.Text, false, out v) || v == 0) { msg.Text = "Type an amount (negative for money spent)."; return; }
                if (accId == null) { msg.Text = "Add an account first."; return; }
                var t = new Txn { AccountId = accId, Date = Dates.Str(dt), Amount = v, Description = desc.Text.Trim(), Category = cat, CatSource = cat == "" ? "" : "manual", ImportId = "manual" };
                d.Txns.Add(t); if (cat == "") Categorizer.Apply(d, new[] { t });
                newTxn = false; Save("Added.");
            }, true), Ui.Btn("Cancel", () => { newTxn = false; BuildPage(); })));
            var card = Ui.Card(box, 14); card.Margin = new Thickness(0, 0, 0, 10); return card;
        }
    }
}
