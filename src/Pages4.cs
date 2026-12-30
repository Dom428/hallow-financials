// Hallow Financials pages: Net worth, the Cash-flow forecast (an estimate), the Gamer view, Categories & rules, and Settings.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;

namespace HallowFinancials
{
    public partial class MainWindow
    {
        // ================= Net worth
        FrameworkElement NetWorthPage()
        {
            var d = c.D; var sp = new StackPanel();
            sp.Children.Add(W.PageHead("Net worth", "What you have minus what you owe, from your account balances at each month end (" + Home + " accounts" + (Rates.Converted(d).Count > 0 ? ", and others converted at your own rate" : "") + ")."));
            var s = NetWorth.Series(d, c.Today, 24);
            var now = s[s.Count - 1]; var yearAgo = s.Count >= 13 ? s[s.Count - 13] : s[0];
            var stats = new WrapPanel();
            stats.Children.Add(W.Stat("Net worth", Money.Fmt(now.Total, Home), (now.Total - yearAgo.Total >= 0 ? "up " : "down ") + Money.Fmt(Math.Abs(now.Total - yearAgo.Total), Home) + " in 12 months"));
            stats.Children.Add(W.Stat("Assets", Money.Fmt(now.Assets, Home), "accounts with money in them"));
            stats.Children.Add(W.Stat("Debts", Money.Fmt(-now.Debts, Home), "cards and loans", now.Debts < 0 ? "Text" : "Green"));
            sp.Children.Add(stats); ConvertedLine(sp);   // 1.6
            var chart = new LineChart { Height = 280, Currency = Home, XLabels = s.Select(p => p.Day.ToString("MMM yy", CultureInfo.InvariantCulture)).ToList() };
            chart.Lines.Add(new LineChart.Series { Name = "Net worth", Values = s.Select(p => p.Total).ToList(), Brush = "Chart1", Fill = "ChartFill" });
            chart.Lines.Add(new LineChart.Series { Name = "Assets", Values = s.Select(p => p.Assets).ToList(), Brush = "Chart3" });
            chart.Lines.Add(new LineChart.Series { Name = "Debts", Values = s.Select(p => p.Debts).ToList(), Brush = "Chart6" });
            chart.Describe("Net worth over 24 months: from " + Money.Fmt(s[0].Total, Home) + " to " + Money.Fmt(now.Total, Home) + ". Assets now " + Money.Fmt(now.Assets, Home) + ", debts " + Money.Fmt(now.Debts, Home) + ".");
            var cc = new StackPanel(); cc.Children.Add(chart); cc.Children.Add(new Border { Height = 8 });
            var leg = new WrapPanel(); foreach (var x in new[] { new[] { "Chart1", "Net worth" }, new[] { "Chart3", "Assets" }, new[] { "Chart6", "Debts" } }) { var l = W.Legend(x[0], x[1], ""); l.Margin = new Thickness(0, 0, 18, 0); leg.Children.Add(l); }
            cc.Children.Add(leg);
            sp.Children.Add(Ui.Card(cc, 14)); sp.Children.Add(new Border { Height = 14 });
            var rows = d.Accounts.Where(a => !a.Closed).OrderByDescending(a => Balances.InHome(d, a, c.Today.AddYears(50)) ?? Balances.Now(d, a)).Select(a => new UIElement[] { W.Cell(a.Name), W.Cell(AccountTypes.Label(a.Type), "Muted"),
                W.Cell(Money.Fmt(Balances.At(d, a, c.Today.AddMonths(-12)), a.Currency), "Muted", true, true), Balance(a, 12.5) }).ToList();
            var tb = new StackPanel(); tb.Children.Add(Ui.Caps("By account")); tb.Children.Add(new Border { Height = 6 });
            tb.Children.Add(W.Table(new double[] { 0, 200, 150, 150 }, new[] { "Account", "Type", " A year ago", "Now" }, rows));
            sp.Children.Add(Ui.Card(tb, 14));
            var others = NetWorth.Others(d);
            if (others.Count > 0) sp.Children.Add(Ui.Muted("Not included (other currencies without a rate of yours - Settings > Exchange rates): " + string.Join(", ", others.Select(a => a.Name + " " + Money.Fmt(Balances.Now(d, a), a.Currency))), 11.5, 0));
            return Wrap(sp);
        }

        // ================= Forecast
        int fcDays = 30;
        FrameworkElement ForecastPage()
        {
            var d = c.D; var sp = new StackPanel();
            var chips = new StackPanel { Orientation = Orientation.Horizontal };
            foreach (var n in new[] { 30, 60, 90 }) { var nn = n; var t = new SwitchToggle { Content = n + " days", Style = Ui.S("Chip"), Margin = new Thickness(0, 0, 6, 0), IsChecked = fcDays == n }; t.Click += (s, e) => { fcDays = nn; BuildPage(); }; chips.Children.Add(t); }
            sp.Children.Add(W.PageHead("Cash-flow forecast", "Checking, savings and cash (" + Home + (Forecast.CashAccounts(d).Any(a => !Rates.IsHome(d, a.Currency)) ? " and converted" : "") + ") for the next " + fcDays + " days.", chips));
            sp.Children.Add(W.Note("This is an ESTIMATE, not a promise: it assumes your regular pay, bills and subscriptions keep coming as they have" + (d.ForecastEveryday ? ", plus your average everyday spending" : "") + ". Real life will differ. It isn't financial advice.", "Estimate", "EstimateFill", "triangle-exclamation"));
            var f = Forecast.Run(d, c.Today, fcDays);
            var cashAccts = Forecast.CashAccounts(d);
            var hist = new List<decimal>(); for (int i = 30; i >= 1; i--) hist.Add(Forecast.Cash(d, c.Today.AddDays(-i)));
            var vals = hist.Concat(new[] { f.Start }).Concat(f.Daily).ToList();
            var labels = Enumerable.Range(-30, 31 + fcDays).Select(i => c.Today.AddDays(i).ToString("d MMM", CultureInfo.InvariantCulture)).ToList();
            var stats = new WrapPanel();
            stats.Children.Add(W.Stat("Today", Money.Fmt(f.Start, Home), cashAccts.Count + " cash account" + (cashAccts.Count == 1 ? "" : "s")));
            stats.Children.Add(W.Stat("In " + fcDays + " days (estimate)", Money.Fmt(f.Daily.Count > 0 ? f.Daily[f.Daily.Count - 1] : f.Start, Home), "", "Estimate"));
            stats.Children.Add(W.Stat("Lowest point (estimate)", Money.Fmt(f.Low, Home), f.LowDay == c.Today ? "today" : Dates.Nice(Dates.Str(f.LowDay)), f.Low < 0 ? "Red" : "Text"));
            if (d.ForecastEveryday) stats.Children.Add(W.Stat("Everyday spending", Money.Fmt(f.Everyday, Home) + "/day", "average of the last 90 days"));
            sp.Children.Add(stats); ConvertedLine(sp);   // 1.6
            var chart = new LineChart { Height = 260, Currency = Home, XLabels = labels, EstimateFrom = 30, ZeroLine = false };
            chart.Lines.Add(new LineChart.Series { Name = "Balance", Values = vals, Brush = "Chart1", Fill = "ChartFill" });
            chart.Describe("Cash balance for the last 30 days and an estimate for the next " + fcDays + ": today " + Money.Fmt(f.Start, Home) + ", estimated " + Money.Fmt(vals[vals.Count - 1], Home) + " at the end, lowest " + Money.Fmt(f.Low, Home) + ".");
            sp.Children.Add(Ui.Card(chart, 14)); sp.Children.Add(new Border { Height = 10 });
            var sw = Ui.Switch("Include average everyday spending (groceries, dining... not already a bill or subscription)", d.ForecastEveryday, v => { d.ForecastEveryday = v; Save(v ? "Everyday spending is in the estimate." : "Everyday spending is left out."); });
            sp.Children.Add(sw); sp.Children.Add(new Border { Height = 10 });
            var rows = f.Events.Take(40).Select(e => new UIElement[] { W.Cell(Dates.Nice(Dates.Str(e.Day)), "Muted", true), W.Cell(e.Name + (e.Converted ? " (converted)" : "")), W.Cell(e.Kind == "bill" ? "bill" : e.Kind == "pay" ? "pay (your schedule)" : e.Kind == "income" ? "regular income" : "recurring charge", "Muted"), W.MoneyText(e.Amount, Home) }).ToList();
            var eb = new StackPanel(); eb.Children.Add(Ui.Caps("Expected in the next " + fcDays + " days")); eb.Children.Add(new Border { Height = 6 });
            if (rows.Count == 0) eb.Children.Add(Ui.Muted("Nothing regular found yet - import a few months of statements.", 12));
            else eb.Children.Add(W.Table(new double[] { 120, 0, 160, 130 }, new[] { "Date", "What", "Kind", "Amount" }, rows));
            sp.Children.Add(Ui.Card(eb, 14));
            return Wrap(sp);
        }

        // ================= Gamer view
        string gamerYear;
        FrameworkElement GamerPage()
        {
            var d = c.D; var sp = new StackPanel();
            var rows = Gamer.Rows(d);
            var years = rows.Select(r => r.Txn.Date.Substring(0, 4)).Distinct().OrderByDescending(y => y).ToList();
            var yo = new List<string[]> { new[] { "", "All time" } }; yo.AddRange(years.Select(y => new[] { y, y }));
            sp.Children.Add(W.PageHead("Gamer view", "Games, in-game currency, skins and gaming subscriptions (Game Pass, PS Plus, Nitro, Steam, Epic...), found by merchant names.", W.Pick(yo, gamerYear ?? "", v => { gamerYear = v == "" ? null : v; BuildPage(); }, 140)));
            var byMonth = Gamer.ByMonth(rows); var byYear = Gamer.ByYear(rows);
            Func<string, decimal> M = k => byMonth.ContainsKey(k) ? byMonth[k] : 0;
            var months = Dates.LastMonths(c.Today, 12);
            var stats = new WrapPanel();
            stats.Children.Add(W.Stat("This month", Money.Fmt(M(ThisMonth), Home), Dates.MonthLabel(ThisMonth)));
            stats.Children.Add(W.Stat("Last 12 months", Money.Fmt(months.Sum(M), Home), Money.Fmt(months.Sum(M) / 12, Home) + " a month on average"));
            var yr = c.Today.Year.ToString(); stats.Children.Add(W.Stat(yr + " so far", Money.Fmt(byYear.ContainsKey(yr) ? byYear[yr] : 0, Home), byYear.ContainsKey((c.Today.Year - 1).ToString()) ? Money.Fmt(byYear[(c.Today.Year - 1).ToString()], Home) + " in " + (c.Today.Year - 1) : ""));
            sp.Children.Add(stats); if (rows.Any(r => r.Txn.Original.HasValue)) ConvertedLine(sp);   // 1.6
            var g = new Grid(); g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.4, GridUnitType.Star) }); g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(16) }); g.ColumnDefinitions.Add(new ColumnDefinition());
            var bars = new BarChart { Height = 220, Currency = Home, Labels = months.Select(Dates.ShortMonth).ToList(), Values = months.Select(M).ToList(), Highlight = 11, BarBrush = "Chart2" };
            bars.Describe("Gaming spending per month: " + string.Join(", ", months.Select(m => Dates.MonthLabel(m) + " " + Money.Fmt(M(m), Home))));
            var l = new StackPanel(); l.Children.Add(Ui.Caps("Per month")); l.Children.Add(new Border { Height = 8 }); l.Children.Add(bars);
            if (byYear.Count > 0) { l.Children.Add(new Border { Height = 10 }); l.Children.Add(Ui.Caps("Per year")); l.Children.Add(new Border { Height = 6 }); foreach (var y in byYear.OrderByDescending(kv => kv.Key)) l.Children.Add(W.Legend("Chart2", y.Key, Money.Fmt(y.Value, Home))); }
            g.Children.Add(Ui.Card(l, 14));
            var kp = new StackPanel();
            var kinds = Gamer.ByKind(rows, gamerYear).OrderByDescending(kv => kv.Value).ToList(); var plats = Gamer.ByPlatform(rows, gamerYear).OrderByDescending(kv => kv.Value).ToList();
            kp.Children.Add(Ui.Caps("By kind" + (gamerYear != null ? " - " + gamerYear : ""))); kp.Children.Add(new Border { Height = 6 });
            for (int i = 0; i < kinds.Count; i++) kp.Children.Add(W.Legend(ChartBase.Color(i + 1), kinds[i].Key, Money.Fmt(kinds[i].Value, Home)));
            if (kinds.Count == 0) kp.Children.Add(Ui.Muted("No gaming spending found.", 12));
            kp.Children.Add(new Border { Height = 12 }); kp.Children.Add(Ui.Caps("By platform")); kp.Children.Add(new Border { Height = 6 });
            for (int i = 0; i < Math.Min(10, plats.Count); i++) kp.Children.Add(W.Legend(ChartBase.Color(i + 3), plats[i].Key, Money.Fmt(plats[i].Value, Home)));
            var rc = Ui.Card(kp, 14); Grid.SetColumn(rc, 2); g.Children.Add(rc);
            sp.Children.Add(g); sp.Children.Add(new Border { Height = 14 });
            var recent = rows.Where(x => gamerYear == null || x.Txn.Date.StartsWith(gamerYear)).OrderByDescending(x => x.Txn.Date).Take(25).Select(x => new UIElement[] { W.Cell(Dates.Nice(x.Txn.Date), "Muted", true), W.Cell(x.Txn.Description + (x.Txn.Original.HasValue ? " (converted from " + Money.Fmt(x.Txn.Original.Value, x.Txn.OriginalCurrency) + ")" : "")), W.Cell(x.Hit.Platform, "TextSoft"), W.Cell(x.Hit.Kind, "Muted"), W.MoneyText(x.Txn.Amount, Home) }).ToList();
            var rb = new StackPanel(); rb.Children.Add(Ui.Caps("Recent")); rb.Children.Add(new Border { Height = 6 });
            rb.Children.Add(W.Table(new double[] { 110, 0, 130, 150, 110 }, new[] { "Date", "Description", "Platform", "Kind", "Amount" }, recent));
            sp.Children.Add(Ui.Card(rb, 14));
            return Wrap(sp);
        }

        // ================= Categories & rules
        Rule editRule; bool newRule;
        FrameworkElement RulesPage()
        {
            var d = c.D; var sp = new StackPanel();
            sp.Children.Add(W.PageHead("Categories & rules", "Rules sort new transactions: yours and learned ones first (newest first), then the starting ones. Ones you set by hand never change.",
                Ui.Btn("Run rules again", () => { var n = Categorizer.Apply(d, d.Txns); var t = Transfers.Detect(d); Save("Re-sorted: " + n + " changed" + (t > 0 ? ", " + t + " transfers found" : "") + "."); }),
                Ui.Btn("Add rule", () => { newRule = true; editRule = null; BuildPage(); }, true)));
            if (newRule || editRule != null) sp.Children.Add(RuleEditor());
            var rows = new List<UIElement[]>(); var list = Categorizer.Ordered(d).ToList();
            foreach (var r in list)
            {
                var rr = r;
                var what = r.Kind == "contains" ? "description contains \"" + r.Text + "\"" : r.Kind == "regex" ? "matches " + (r.Text.Length > 70 ? r.Text.Substring(0, 70) + "..." : r.Text) : "any description";
                var range = r.Min.HasValue || r.Max.HasValue ? (r.Min.HasValue ? Money.Fmt(r.Min.Value, Home) : "...") + " to " + (r.Max.HasValue ? Money.Fmt(r.Max.Value, Home) : "...") : "";
                var acct = r.AccountId == null ? "" : (d.AccountById(r.AccountId) == null ? "?" : d.AccountById(r.AccountId).Name);
                var tag = r.Learned ? "learned" : r.BuiltIn ? "starting rule" : "yours";
                var del = Ui.Btn("Delete", () => { d.Rules.Remove(rr); Save("Rule deleted (transactions keep their category until you run the rules again)."); }); del.Padding = new Thickness(8, 2, 8, 2);
                rows.Add(new UIElement[] { W.Cell(what, null, r.Kind == "regex"), W.Cell(range + (acct.Length > 0 ? (range.Length > 0 ? " \u00B7 " : "") + acct : ""), "Muted"), W.Cell("\u2192 " + d.CatName(r.Category), "TextSoft"), W.Cell(tag, r.Learned ? "Lilac" : "Muted"), del });
            }
            var rb = new StackPanel(); rb.Children.Add(Ui.Caps("Rules (" + list.Count + ")")); rb.Children.Add(new Border { Height = 6 });
            rb.Children.Add(W.Table(new double[] { 0, 210, 170, 110, 90 }, new[] { "When", "Amount / account", "Category", "", "" }, rows, i => { if (!list[i].BuiltIn) { editRule = list[i]; newRule = false; BuildPage(); } }));
            sp.Children.Add(Ui.Card(rb, 14)); sp.Children.Add(new Border { Height = 14 });
            var cb = new StackPanel(); cb.Children.Add(Ui.Caps("Categories")); cb.Children.Add(new Border { Height = 8 });
            var wp = new WrapPanel();
            foreach (var cat in d.Categories)
            {
                var n = d.Txns.Count(t => t.Category == cat.Id);
                var chip = new Border { Background = Ui.R("PanelHi"), CornerRadius = new CornerRadius(12), Padding = new Thickness(10, 5, 10, 5), Margin = new Thickness(0, 0, 8, 8) };
                var row = new StackPanel { Orientation = Orientation.Horizontal }; var ic = Icons.Make(Icons.Get(cat.Icon) != null ? cat.Icon : "tag", 12, Ui.R(cat.Kind == "income" ? "Green" : cat.Kind == "transfer" ? "Muted" : "Lilac")); ic.Margin = new Thickness(0, 0, 7, 0); row.Children.Add(ic);
                row.Children.Add(new TextBlock { Text = cat.Name }); row.Children.Add(new TextBlock { Text = "  " + n, Foreground = Ui.R("Muted"), FontFamily = Ui.Mono, FontSize = 11, VerticalAlignment = VerticalAlignment.Center });
                chip.Child = row; wp.Children.Add(chip);
            }
            cb.Children.Add(wp);
            cb.Children.Add(Ui.Muted("Transfers between your own accounts are found automatically (money out of one, the same amount into another within a few days) and kept out of spending and income. Income and Transfers are never counted as spending.", 11.5, 0));
            sp.Children.Add(Ui.Card(cb, 14));
            return Wrap(sp);
        }
        FrameworkElement RuleEditor()
        {
            var d = c.D; var r = editRule; bool isNew = r == null; var box = new StackPanel();
            box.Children.Add(Ui.T(isNew ? "New rule" : "Edit rule", 14, true, null, 8));
            string kind = isNew ? "contains" : r.Kind;
            var g = new WrapPanel();
            g.Children.Add(Pad(W.Labeled("When", W.Pick(new List<string[]> { new[] { "contains", "Description contains" }, new[] { "regex", "Description matches (regex)" }, new[] { "amount", "Amount is in a range" } }, kind, v => kind = v, 220))));
            var text = Ui.Field(isNew ? "" : r.Text, 240); g.Children.Add(Pad(W.Labeled("Text", text)));
            var min = Ui.Field(isNew || !r.Min.HasValue ? "" : r.Min.Value.ToString("0.00", CultureInfo.InvariantCulture), 100); g.Children.Add(Pad(W.Labeled("Amount from", min)));
            var max = Ui.Field(isNew || !r.Max.HasValue ? "" : r.Max.Value.ToString("0.00", CultureInfo.InvariantCulture), 100); g.Children.Add(Pad(W.Labeled("to", max)));
            box.Children.Add(g);
            var g2 = new WrapPanel();
            var ao = new List<string[]> { new[] { "", "Any account" } }; ao.AddRange(W.AccountOptions(d)); string acct = isNew || r.AccountId == null ? "" : r.AccountId;
            g2.Children.Add(Pad(W.Labeled("Account", W.Pick(ao, acct, v => acct = v, 190))));
            string cat = isNew ? "other" : r.Category; g2.Children.Add(Pad(W.Labeled("Category", W.Pick(W.CategoryOptions(d, false), cat, v => cat = v, 190))));
            box.Children.Add(g2);
            box.Children.Add(Ui.Muted("Amounts are signed: money out is negative (e.g. from -50 to -0.01 = purchases under 50).", 11.5, 6));
            var msg = new TextBlock { Foreground = Ui.R("Red"), Margin = new Thickness(0, 0, 0, 6) }; box.Children.Add(msg);
            var row = new WrapPanel();
            row.Children.Add(Ui.Btn("Save", () =>
            {
                decimal a = 0, b = 0; bool hasMin = min.Text.Trim().Length > 0, hasMax = max.Text.Trim().Length > 0;
                if (hasMin && !Money.TryParse(min.Text, false, out a) || hasMax && !Money.TryParse(max.Text, false, out b)) { msg.Text = "The amounts aren't numbers."; return; }
                if (kind != "amount" && text.Text.Trim().Length == 0) { msg.Text = "Type the text to look for."; return; }
                if (kind == "regex" && !Categorizer.ValidRegex(text.Text)) { msg.Text = "That regular expression isn't valid."; return; }
                if (kind == "amount" && !hasMin && !hasMax) { msg.Text = "Give at least one end of the range."; return; }
                if (isNew) { r = new Rule { Created = DateTime.Now.ToString("s") }; d.Rules.Add(r); }
                r.Kind = kind; r.Text = kind == "contains" ? text.Text.Trim().ToLowerInvariant() : text.Text.Trim(); r.Min = hasMin ? a : (decimal?)null; r.Max = hasMax ? b : (decimal?)null; r.AccountId = acct == "" ? null : acct; r.Category = cat;
                var n = Categorizer.Apply(d, d.Txns);
                editRule = null; newRule = false; Save("Rule saved - " + n + " transaction" + (n == 1 ? "" : "s") + " re-sorted.");
            }, true));
            row.Children.Add(Ui.Btn("Cancel", () => { editRule = null; newRule = false; BuildPage(); }));
            box.Children.Add(row);
            var card = Ui.Card(box, 16); card.Margin = new Thickness(0, 0, 0, 14); card.Background = Ui.R("PanelHi"); return card;
        }

        // ================= Settings
        string backupMsg; bool showKey;
        FrameworkElement SettingsPage()
        {
            var d = c.D; var sp = new StackPanel();
            sp.Children.Add(W.PageHead("Settings", null));
            Func<string, StackPanel> Card = title => { var b = new StackPanel(); b.Children.Add(Ui.Caps(title, 11)); b.Children.Add(new Border { Height = 8 }); var cd = Ui.Card(b, 16); cd.Margin = new Thickness(0, 0, 0, 14); sp.Children.Add(cd); return b; };
            // look
            var look = Card("Look");
            var lr = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 6) };
            foreach (var o in new[] { new[] { "hallow", "Follow Hallow" }, new[] { "light", "Light" }, new[] { "dark", "Dark" } })
            { var id = o[0]; var t = new SwitchToggle { Content = o[1], Style = Ui.S("Chip"), Margin = new Thickness(0, 0, 6, 0), IsChecked = (c.S.Look ?? "hallow") == id }; t.Click += (s, e) => { c.SetLook(id); BuildPage(); }; lr.Children.Add(t); }
            look.Children.Add(lr);
            var mode = Look.ReadMode();
            look.Children.Add(Ui.Muted("Follow Hallow uses Hallow Toolkit's Light / Dark / Same as Windows (now: " + (mode == "system" ? "same as Windows" : mode) + "). Light or Dark here is for Hallow Financials only.", 11.5, 6));
            look.Children.Add(Ui.Switch("Use the Hallow accent colour", c.S.UseHallowAccent, v => { c.S.UseHallowAccent = v; c.S.Save(); c.ApplyAccent(); }));
            // security
            var sec = Card("Security");
            sec.Children.Add(Ui.Muted("Your vault: " + (c.V == null ? "" : c.V.KdfDescription) + " + Secret Key, AES-256-GCM. Saved atomically with a .bak copy and one encrypted backup a day (the newest 14) in the data folder.", 11.5, 10));
            var al = new List<string[]> { new[] { "1", "1 minute" }, new[] { "2", "2 minutes" }, new[] { "5", "5 minutes" }, new[] { "10", "10 minutes" }, new[] { "15", "15 minutes" }, new[] { "30", "30 minutes" }, new[] { "60", "1 hour" } };
            sec.Children.Add(W.Labeled("Lock after this long without use (and always when Windows locks or sleeps)", W.Pick(al, c.S.AutoLockMinutes.ToString(), v => { c.S.AutoLockMinutes = int.Parse(v); c.S.Save(); c.WriteStatus(); Rebuild(); }, 160)));
            if (Snap.On || Hello.Available() || c.S.UseHello)
                sec.Children.Add(Ui.Switch("Unlock with Windows Hello (face, fingerprint or PIN). Convenience, not extra security: Windows keeps the vault key for your account; the master password always works.", c.S.UseHello && (Hello.Enabled || Snap.On), v => { var e = c.SetHello(v); Say(e ?? (v ? "Windows Hello unlock is on." : "Windows Hello unlock is off.")); BuildPage(); }));
            var pw1 = W.Pass(220); var pw2 = W.Pass(220); var pwRow = new WrapPanel { Margin = new Thickness(0, 10, 0, 0) };
            pwRow.Children.Add(Pad(W.Labeled("New master password", pw1))); pwRow.Children.Add(Pad(W.Labeled("Again", pw2)));
            var chg = Ui.Btn("Change master password", () => { var p = Controller.PasswordProblem(pw1.Password, pw2.Password); if (p != null) { Say(p); return; } var np = pw1.Password; pw1.Clear(); pw2.Clear(); c.ChangePassword(np, e => Say(e ?? "Master password changed. Your Secret Key stays the same.")); });
            chg.VerticalAlignment = VerticalAlignment.Bottom; chg.Margin = new Thickness(0, 0, 0, 8); pwRow.Children.Add(chg);
            sec.Children.Add(pwRow);
            var kr = new WrapPanel();
            kr.Children.Add(Ui.Btn(showKey ? "Hide Secret Key" : "Show Secret Key (Emergency Kit)", () => { showKey = !showKey; BuildPage(); }));
            sec.Children.Add(kr);
            if (showKey) { var k = Snap.On ? "HF-EXAMPL-E2KEY3-NOTRE4-AL5678-ABCD9Z" : c.ShowSecretKey(); var tb = new TextBox { Text = k ?? "(this PC doesn't keep it)", IsReadOnly = true, Style = Ui.S("Field"), Width = 420, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 8, 0, 0) }; sec.Children.Add(tb); }
            // 1.4: off-PC backup (Offsite.cs)
            OffsiteCard(Card("Off-PC backup"));
            // 1.2: the phone copy for Hallow Financials for Android
            PhoneCopyCard(Card("Phone copy"));
            // reminders + money
            var gen = Card("Bills and money");
            gen.Children.Add(Ui.Switch("Bill reminders (a note through Hallow Hub, or this app's tray icon, a few days before - it says how many bills are due, never amounts or names)", c.S.Reminders, v => { c.S.Reminders = v; c.S.Save(); }));
            var hc = Ui.Field(d.HomeCurrency, 80); var hcRow = new StackPanel { Orientation = Orientation.Horizontal };   // v1.1: Set sits right beside its field
            var hcb = Ui.Btn("Set", () => { var v = hc.Text.Trim().ToUpperInvariant(); if (!System.Text.RegularExpressions.Regex.IsMatch(v, "^[A-Z]{3}$")) { Say("A 3-letter code like USD, EUR or GBP."); return; } d.HomeCurrency = v; Save("Home currency is " + v + "."); }); hcb.Margin = new Thickness(8, 0, 0, 0); hcRow.Children.Add(hc); hcRow.Children.Add(hcb); var hcr = W.Labeled("Home currency (insights, budgets and net worth use accounts in this currency, and others you typed a rate for)", hcRow); hcr.Margin = new Thickness(0, 10, 0, 8); System.Windows.Automation.AutomationProperties.SetName(hc, "Home currency");
            gen.Children.Add(hcr);
            RatesSettings(Card("Exchange rates"));   // 1.6
            ReceiptsSettings(Card("Receipts"));      // 1.6
            // export
            var ex = Card("Export and backup");
            ex.Children.Add(Ui.Muted("A CSV export is plain text - anyone who gets the file can read it. The encrypted backup is the whole vault, receipts included, under a password you pick (Argon2id + AES-256-GCM): Restore opens it on any PC with just that password.", 11.5, 10));
            var er = new WrapPanel();
            er.Children.Add(Ui.Btn("Export transactions (CSV)...", () =>
            {
                var dlg = new Microsoft.Win32.SaveFileDialog { Filter = "CSV|*.csv", FileName = "hallow-financials-" + Dates.Str(c.Today) + ".csv" };
                if (dlg.ShowDialog(this) != true) return;
                try { Export.WriteCsv(d, dlg.FileName); Say("Exported " + d.Txns.Count + " transactions."); } catch (Exception e) { Say("Couldn't export: " + e.Message); }
            }));
            ex.Children.Add(er);
            var bp1 = W.Pass(200); var bp2 = W.Pass(200); var br = new WrapPanel { Margin = new Thickness(0, 10, 0, 0) };
            br.Children.Add(Pad(W.Labeled("Backup password", bp1))); br.Children.Add(Pad(W.Labeled("Again", bp2)));
            var bb = Ui.Btn("Save encrypted backup...", () =>
            {
                var p = Controller.PasswordProblem(bp1.Password, bp2.Password); if (p != null) { Say(p); return; }
                var dlg = new Microsoft.Win32.SaveFileDialog { Filter = "Hallow Financials backup|*.hfbackup", FileName = "hallow-financials-" + Dates.Str(c.Today) + ".hfbackup" };
                if (dlg.ShowDialog(this) != true) return;
                var pw = Encoding.UTF8.GetBytes(bp1.Password); bp1.Clear(); bp2.Clear(); var file = dlg.FileName; var copy = d.Clone(); var store = new Receipts.Store(c.V); int left = 0;   // 1.6: with the receipts
                c.Run(() => { try { Receipts.WriteBackup(file, pw, copy, store, out left); return true; } finally { Gcm.Wipe(pw); store.Dispose(); } }, (r, e) => Say(e ?? "Encrypted backup saved." + (left > 0 ? " " + left + " receipt" + (left == 1 ? "'s file is" : "s' files are") + " missing or damaged here, so " + (left == 1 ? "it isn't" : "they aren't") + " in it." : "")), "Encrypting the backup...");
            }); bb.VerticalAlignment = VerticalAlignment.Bottom; bb.Margin = new Thickness(0, 0, 8, 8); br.Children.Add(bb);
            ex.Children.Add(br);
            var rr = new WrapPanel { Margin = new Thickness(0, 4, 0, 0) }; var rp = W.Pass(200); rr.Children.Add(Pad(W.Labeled("Restore: the backup's password", rp)));
            var rb = Ui.Btn("Restore from backup...", () =>
            {
                if (rp.Password.Length == 0) { Say("Type the backup's password first."); return; }
                var dlg = new Microsoft.Win32.OpenFileDialog { Filter = "Hallow Financials backup|*.hfbackup;*.hfvault|All files|*.*" };
                if (dlg.ShowDialog(this) != true) return;
                if (!Dialogs.Confirm(this, "Replace everything with the backup?", "Your accounts, transactions, rules, bills and budgets are replaced by the backup's. What you have now is kept first as a copy in the backups folder (\"before-restore\"), so you can go back with Restore from a backup.", "Restore", true)) return;
                var pw = Encoding.UTF8.GetBytes(rp.Password); rp.Clear(); var file = dlg.FileName;
                var store = new Receipts.Store(c.V); var vid = c.V.VaultId; int miss = 0;   // 1.6: its receipts first
                c.Run(() => { try { return Receipts.ReadBackup(file, pw, store, out miss); } finally { Gcm.Wipe(pw); store.Dispose(); } }, (data, e) =>
                {
                    if (e != null) { Say(e); return; } if (c.V == null || !c.V.VaultId.SequenceEqual(vid)) return;
                    e = c.Replace(data, miss); if (e == null) ResetPageState(); Say(e ?? "Restored from the backup." + (c.RestoreNote == null ? "" : " " + c.RestoreNote)); BuildPage();
                }, "Opening the backup...");
            }); rb.VerticalAlignment = VerticalAlignment.Bottom; rb.Margin = new Thickness(0, 0, 0, 8); rr.Children.Add(rb);
            ex.Children.Add(rr);
            // hallow
            var h = Card("Hallow family");
            h.Children.Add(Ui.Switch("Use the Hallow icon (Hallow Hub's tray menu shows Hallow Financials; its own icon hides while Hub lists it)", c.S.UseHallowIcon, v => { c.S.UseHallowIcon = v; c.S.Save(); c.CheckHost(); }));
            h.Children.Add(Ui.Switch("Start with Windows (in the tray, locked)", c.StartsWithWindows(), v => c.SetStartWithWindows(v)));
            h.Children.Add(Ui.Muted("Hallow Hub and other Hallow apps can only see whether Hallow Financials is locked, the date of the last import and how many bills are due soon - never amounts, merchants or names.", 11.5, 8));
            var hr = new WrapPanel(); hr.Children.Add(Ui.Btn("Check for updates", () => c.CheckForUpdate(true))); hr.Children.Add(Ui.Btn("Open data folder", () => { if (!Snap.On) try { System.Diagnostics.Process.Start("explorer.exe", "\"" + FinSettings.Dir + "\""); } catch { } }));
            h.Children.Add(hr);
            // about: the one place that names what powers Hallow Financials (everyday screens use Hallow's own words)
            var ab = Card("About");
            ab.Children.Add(Ui.T("Hallow Financials " + Program.Version, 13, true, null, 4));
            ab.Children.Add(Ui.Muted("What powers it:", 12, 4));
            foreach (var l in new[] {
                "- SimpleFIN Bridge (simplefin.org, a paid service you sign up for yourself): the optional read-only bank connection, only if you set it up",
                "- Windows' own cryptography (CNG: AES-256-GCM) with Argon2id written into the app (RFC 9106): the encrypted vault",
                "- Windows Hello and Windows data protection: the optional quick unlock",
                "- GitHub Releases: where the update check and updates come from",
                "- Font Awesome Free icons (CC BY 4.0)" })
                ab.Children.Add(Ui.Muted(l, 11.5, 2));
            ab.Children.Add(Ui.Muted("The icon licence is in the install folder.", 11.5, 0));
            sp.Children.Add(Ui.Muted("Hallow Financials shows your own numbers and trends. It never moves money, never pays bills, never asks for bank passwords and never recommends buying or selling anything - it isn't financial advice.", 11.5, 0));
            return Wrap(sp);
        }

        // ================= 1.4: Settings > Off-PC backup (Offsite.cs) - also what "open backup" (Hub's family checkup) shows
        bool toBackup;
        public void ShowBackup() { toBackup = true; Show("settings"); }
        void OffsiteCard(StackPanel oc)
        {
            if (toBackup) { toBackup = false; oc.Loaded += (s, e) => oc.BringIntoView(); }
            var S = c.S; var now = DateTime.Now;
            var state = Offsite.State(S, c.OffsiteReachable, now);
            oc.Children.Add(Ui.Muted("Copies of your encrypted vault and its receipts, exactly as they're stored - they open only with your master password and Secret Key - on a USB drive, a NAS or network folder, or any folder you pick. They're made by themselves whenever that place can be reached (a USB drive moments after you plug it in), each one is read back and checked, and the newest " + S.OffsiteKeep + " are kept.", 11.5, 8));
            if (!Offsite.IsOn(S) && (Snap.On ? SnapPhoneFolder != null : c.PhoneCopyOn)) oc.Children.Add(W.Note("Your only copy outside this PC is the phone copy in your sync folder, and it only has what the phone shows. An off-PC backup keeps the whole vault.", "Amber", "AmberBg", "triangle-exclamation"));
            if (S.OffsiteKind == null)
            {
                var pr = new WrapPanel { Margin = new Thickness(0, 2, 0, 4) };
                pr.Children.Add(Ui.Btn("A USB drive...", () => PickOffsite(true), true));
                pr.Children.Add(Ui.Btn("A NAS, network or other folder...", () => PickOffsite(false)));
                oc.Children.Add(pr);
                oc.Children.Add(Ui.Muted("A USB drive is recognised by its own ID, whatever drive letter Windows gives it. Off until you pick a place.", 11.5, 0));
                return;
            }
            oc.Children.Add(Ui.Switch("Back up off this PC automatically", S.OffsiteOn, v => { if (Snap.On) return; c.SetOffsiteOn(v); if (v) c.BackUpNow(m => { Say(m ?? "Backed up off this PC."); BuildPage(); }); else Say("Automatic off-PC backups are off. The copies already made stay where they are."); BuildPage(); }));
            // where, and how it's going
            var where = new StackPanel { Margin = new Thickness(0, 8, 0, 0) };
            var place = S.OffsiteKind == "usb" ? "USB drive " + S.OffsiteVolume + " (any drive letter): \\" + Path.Combine(S.OffsitePath ?? "", Offsite.FolderName)
                : Offsite.Describe(S.OffsiteKind) + ": " + Path.Combine(S.OffsitePath ?? "", Offsite.FolderName);
            var wr = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 3) };
            var wi = Icons.Make(S.OffsiteKind == "usb" ? "floppy-disk" : S.OffsiteKind == "nas" ? "link" : "folder-open", 12, Ui.R("Muted")); wi.Margin = new Thickness(0, 0, 8, 0); wi.VerticalAlignment = VerticalAlignment.Center; wr.Children.Add(wi);
            wr.Children.Add(new TextBlock { Text = place, FontSize = 12, Foreground = Ui.R("TextSoft"), TextWrapping = TextWrapping.Wrap });
            where.Children.Add(wr);
            var last = Offsite.When(S.OffsiteLast); string line, brush = "Muted";
            if (c.OffsiteBusy) line = "Backing up...";
            else switch (state)
                {
                    case "failed": line = "The last backup didn't work: " + (S.OffsiteProblem ?? "unknown problem") + " It's tried again within the hour."; brush = "Red"; break;
                    case "due": line = (last == null ? "No off-PC backup yet" : "Last backed up " + (int)(now - last.Value).TotalDays + " days ago") + " - it's due. " + (S.OffsiteKind == "usb" ? "Plug in the backup drive" : "Check that the folder can be reached") + " and it backs up by itself."; brush = "Amber"; break;
                    case "waiting": line = (c.OffsiteReachable == false ? (S.OffsiteKind == "usb" ? "Waiting for the drive - plug it in and it backs up by itself." : "Waiting - the folder can't be reached right now; it backs up by itself when it can.") : "Waiting for the first backup.") + (last == null ? "" : " Last backed up " + Ago(last.Value) + "."); break;
                    case "off": line = "Off" + (last == null ? "." : " - last backed up " + Ago(last.Value) + "."); break;
                    default: line = "Last backed up " + Ago(last.Value) + " and checked."; brush = "Green"; break;
                }
            where.Children.Add(Ui.T(line, 11.5, false, Ui.R(brush), 2));
            oc.Children.Add(where);
            var kr = W.Labeled("Keep the newest", W.Pick(Offsite.KeepChoices.Select(n => new[] { n.ToString(), n + " backups" }).ToList(), S.OffsiteKeep.ToString(), v => { if (Snap.On) return; S.OffsiteKeep = int.Parse(v); S.Save(); BuildPage(); }, 140));
            kr.Margin = new Thickness(0, 8, 0, 6); oc.Children.Add(kr);
            var r = new WrapPanel { Margin = new Thickness(0, 0, 0, 6) };
            r.Children.Add(Ui.Btn("Back up now", () => { if (Snap.On) return; c.BackUpNow(m => { Say(m ?? "Backed up off this PC."); BuildPage(); }); BuildPage(); }, true));
            var change = Ui.Ghost("Change where...", null);
            change.Click += (s, e) =>
            {
                var m = new ContextMenu { PlacementTarget = change, Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom };
                Func<string, Action, MenuItem> mi = (label, a) => { var x = new MenuItem { Header = label }; x.Click += (s2, e2) => a(); return x; };
                m.Items.Add(mi("A USB drive...", () => PickOffsite(true)));
                m.Items.Add(mi("A NAS, network or other folder...", () => PickOffsite(false)));
                m.Items.Add(new Separator());
                m.Items.Add(mi("Stop and forget this place", () => { if (Snap.On) return; c.SetOffsite(null, null, null); Say("Off-PC backup is off. The copies already made stay where they are."); BuildPage(); }));
                m.IsOpen = true;
            };
            r.Children.Add(change);
            r.Children.Add(Ui.Ghost("Restore from a backup...", RestoreFromBackup));
            oc.Children.Add(r);
        }
        void PickOffsite(bool usb)
        {
            if (Snap.On) return;
            using (var dlg = new System.Windows.Forms.FolderBrowserDialog { ShowNewFolderButton = true, Description = usb ? "Pick your backup USB drive (or a folder on it). Hallow Financials puts its backups in a \"" + Offsite.FolderName + "\" folder there." : "Pick the NAS, network or other folder for the backups. Hallow Financials puts them in a \"" + Offsite.FolderName + "\" folder there." })
            {
                if (dlg.ShowDialog() != System.Windows.Forms.DialogResult.OK || string.IsNullOrEmpty(dlg.SelectedPath)) return;
                var p = dlg.SelectedPath;
                if (usb)
                {
                    string rel, err; var id = Offsite.UsbFor(p, out rel, out err);
                    if (id == null) { Dialogs.Info(this, "That isn't a USB drive", err); return; }
                    c.SetOffsite("usb", rel, id);
                }
                else
                {
                    var kind = Offsite.KindOf(p);
                    if (kind == "folder" && string.Equals(Path.GetPathRoot(Path.GetFullPath(p)), Path.GetPathRoot(Path.GetFullPath(FinSettings.Dir)), StringComparison.OrdinalIgnoreCase)
                        && !Dialogs.Confirm(this, "That folder is on this PC's own drive", "A copy there won't help if this PC is lost or its drive fails. Use it anyway?", "Use it", false)) return;
                    c.SetOffsite(kind, p, null);
                }
            }
            c.BackUpNow(m => { Say(m ?? "Backed up off this PC."); BuildPage(); });
            BuildPage();
        }
        // a copy of this vault made earlier (off-PC, daily, or kept before a restore): replaces what's here after a question; what's here now is kept first
        void RestoreFromBackup()
        {
            if (Snap.On) return;
            var dlg = new Microsoft.Win32.OpenFileDialog { Title = "Restore from a backup", Filter = "Hallow Financials vault backups|*.hfvault|All files|*.*" };
            var dir = c.OffsiteDir() ?? Path.Combine(FinSettings.Dir, "backups");
            try { if (Directory.Exists(dir)) dlg.InitialDirectory = dir; } catch { }
            if (dlg.ShowDialog(this) != true) return;
            var file = dlg.FileName; var made = Offsite.MadeAt(file);
            if (!Dialogs.Confirm(this, "Replace everything with this backup" + (made == DateTime.MinValue ? "?" : " from " + made.ToString("d MMM yyyy, HH:mm", CultureInfo.InvariantCulture) + "?"),
                "Your accounts, transactions, rules, bills and budgets go back to how they were then. What you have now is kept first as a copy in the backups folder (\"before-restore\"), so you can go back with Restore from a backup.", "Restore", true)) return;
            c.RestoreCopy(file, e => { if (e == null) ResetPageState(); Say(e ?? "Restored from the backup. What you had before is kept in the backups folder." + (c.RestoreNote == null ? "" : " " + c.RestoreNote)); BuildPage(); });
        }

        // ================= 1.2: Settings > Phone copy (PhoneCopy.cs)
        public static string SnapPhoneFolder;   // --snap: a made-up folder, never a real one
        void PhoneCopyCard(StackPanel pc)
        {
            pc.Children.Add(Ui.Muted("An encrypted, read-only copy for Hallow Financials for Android: your accounts and balances, transactions, budgets, bills and subscriptions - never your bank connection, rules or import history. It's rewritten a few seconds after each change into a folder you pick: your OneDrive folder, so the phone's OneDrive app can open it.", 11.5, 8));
            var folder = Snap.On ? SnapPhoneFolder : c.S.PhoneCopyFolder;
            pc.Children.Add(Ui.Switch("Keep a phone copy (off until you pick a folder)", folder != null, v =>
            {
                if (Snap.On) return;
                if (!v) { var was = c.S.PhoneCopyFolder; c.SetPhoneCopyFolder(null); Say("The phone copy isn't updated any more. The last one stays in " + (was ?? "its folder") + " (encrypted) - delete it there if you don't want it."); BuildPage(); return; }
                if (!PickPhoneFolder()) BuildPage();
            }));
            if (folder == null)
            {
                pc.Children.Add(Ui.Muted("The phone opens it with your master password and your Secret Key - the same two things this vault needs on a new PC. Nothing new to remember, nothing weaker.", 11.5, 0));
                return;
            }
            var where = new StackPanel { Margin = new Thickness(0, 8, 0, 0) };
            where.Children.Add(Ui.T(Path.Combine(folder, PhoneCopy.FileName), 12, false, Ui.R("TextSoft"), 2));
            DateTime w; var written = Snap.On ? DateTime.Now.AddMinutes(-2).ToString("s") : c.S.PhoneCopyWritten;
            var problem = Snap.On ? null : c.S.PhoneCopyProblem;
            if (problem != null) where.Children.Add(Ui.T(problem, 11.5, false, Ui.R("Amber"), 2));
            else if (c.PhoneCopyBusy) where.Children.Add(Ui.Muted("Writing...", 11.5, 2));
            else where.Children.Add(Ui.Muted(DateTime.TryParse(written, CultureInfo.InvariantCulture, DateTimeStyles.None, out w) ? "Last written " + Ago(w) + (c.Locked ? " - it's updated again when you unlock" : "") : "Not written yet - it's written when the vault is unlocked.", 11.5, 2));
            pc.Children.Add(where);
            var r = new WrapPanel { Margin = new Thickness(0, 8, 0, 6) };
            r.Children.Add(Ui.Btn("Write it now", () => { if (Snap.On) return; c.WritePhoneCopy(e => { Say(e ?? "Phone copy written."); BuildPage(); }); BuildPage(); }));
            r.Children.Add(Ui.Btn("Change sync folder...", () => { if (!Snap.On) ChangeSyncFolder(); }));   // 1.4: copies, checks, then switches (was "Choose a different folder")
            pc.Children.Add(r);
            // 1.4: after Change sync folder - what to do on the phone, until you say it's done (or 30 days pass)
            var old = Snap.On ? SnapOldPhoneFolder : c.OldPhoneFolder();
            if (old != null)
            {
                var moved = Snap.On ? DateTime.Now.AddHours(-1) : (Offsite.When(c.S.PhoneCopyMoved) ?? DateTime.Now);
                pc.Children.Add(W.Note("Moved here " + Ago(moved) + ". On your phone, in Hallow Financials for Android: Settings > Pick the phone copy, then Settings > Outbox file - choose both again in this folder. Until then the phone shows the old copy; expenses it sends to the old folder are still read here for 30 days. The old folder is left as it was - delete its files yourself once the phone uses the new ones."));
                var dn = Ui.Ghost("Done on the phone", () => { if (Snap.On) return; c.ForgetOldPhoneFolder(); Say("The old folder isn't read any more (it's left as it was)."); BuildPage(); }); dn.Margin = new Thickness(-10, -4, 0, 8); dn.HorizontalAlignment = HorizontalAlignment.Left;
                pc.Children.Add(dn);
            }
            pc.Children.Add(Ui.Muted("On the phone: Hallow Financials for Android > Pick the phone copy (in the OneDrive app, this folder), then your master password and your Secret Key once (Security > Show Secret Key above) - after that, your fingerprint.", 11.5, 0));
            PhoneExpensesPart(pc);
        }

        // ================= 1.3: Settings > Phone copy > Expenses from your phone (PhoneOutbox.cs, PhoneExpenses.cs)
        public static List<PhoneOutbox.Status> SnapOutbox;   // --snap: made-up outboxes, never a real folder
        void PhoneExpensesPart(StackPanel pc)
        {
            var d = c.D; if (d == null) return;
            pc.Children.Add(new Border { Height = 14 });
            pc.Children.Add(Ui.Caps("Expenses from your phone")); pc.Children.Add(new Border { Height = 6 });
            pc.Children.Add(Ui.Muted("Expenses you add in Hallow Financials for Android come through an outbox file next to the phone copy (sealed - only your vault's key opens them). They're checked and added here while the vault is unlocked - nothing is ever paid or moved - and each one can be undone.", 11.5, 8));
            var seen = (Snap.On ? SnapOutbox : c.OutboxSeen) ?? new List<PhoneOutbox.Status>();
            var ours = seen.Where(s => s.State != "other vault").ToList();
            if (ours.Count == 0) pc.Children.Add(Ui.Muted("An outbox for your phone is made next to the phone copy the next time it's written.", 11.5, 4));
            foreach (var s in ours)
            {
                var pd = d.Phones.FirstOrDefault(x => x.Dev == s.Dev);
                int waiting = s.Seqs.Count(q => pd == null || q > pd.Seq);
                string line = s.State == "waiting" ? "waiting for a phone to pick it (Hallow Financials for Android > Settings > Outbox file)"
                    : s.State == "ok" ? "used by " + (pd != null && pd.Name.Length > 0 ? pd.Name : "a phone") + (waiting > 0 ? " - " + waiting + " waiting" : " - nothing waiting")
                    : s.State == "incomplete" ? "still syncing - read again in a minute" : "damaged or from a newer Hallow Financials for Android - left alone";
                var row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 3) };
                var ic = Icons.Make(s.State == "ok" ? "link" : s.State == "waiting" ? "circle-info" : "triangle-exclamation", 11, Ui.R(s.State == "ok" || s.State == "waiting" ? "Muted" : "Amber")); ic.Margin = new Thickness(0, 0, 8, 0); ic.VerticalAlignment = VerticalAlignment.Center; row.Children.Add(ic);
                row.Children.Add(new TextBlock { Text = s.File + " - " + line, FontSize = 12, Foreground = Ui.R("TextSoft"), TextWrapping = TextWrapping.Wrap });
                pc.Children.Add(row);
            }
            if (!Snap.On && c.OutboxBad > 0) pc.Children.Add(Ui.T(c.OutboxBad + (c.OutboxBad == 1 ? " record" : " records") + " in an outbox couldn't be opened - left alone (not added, not answered).", 11.5, false, Ui.R("Amber"), 2));
            var br = new WrapPanel { Margin = new Thickness(0, 6, 0, 4) };
            br.Children.Add(Ui.Ghost("Check now", () => { if (Snap.On) return; c.CheckPhoneOutbox(e => { Say(e ?? "Nothing new from your phone."); BuildPage(); }); }));
            br.Children.Add(Ui.Ghost("Another phone...", () =>
            {
                if (Snap.On) return;
                var n = c.NewOutbox(); Say(n == null ? "Couldn't make an outbox in the phone copy folder." : "\"" + n + "\" is waiting in the phone copy folder - pick it on the other phone (Settings > Outbox file).");
                c.CheckPhoneOutbox(null); BuildPage();
            }));
            pc.Children.Add(br);
            // what came in: held ones first (they wait for you), then the newest
            var all = PhoneExpenses.All(d).OrderByDescending(t => t.Item2.State == "held").ThenByDescending(t => t.Item2.When, StringComparer.Ordinal).ThenByDescending(t => t.Item2.Seq).Take(8).ToList();
            if (all.Count == 0) { pc.Children.Add(Ui.Muted("Nothing from your phone yet.", 11.5, 0)); return; }
            var rows = new List<UIElement[]>();
            foreach (var t in all)
            {
                var r = t.Item2; var st = PhoneExpenses.StateOf(d, r); var a = d.AccountById(r.AccountId);
                var desc = new StackPanel(); desc.Children.Add(new TextBlock { Text = r.Payee, TextTrimming = TextTrimming.CharacterEllipsis });
                string sub, brush;
                switch (st)
                {
                    case "added": sub = "Added"; brush = "Green"; break;
                    case "held": sub = "Held: " + r.Why + " - add it anyway?"; brush = "Amber"; break;
                    case "refused": sub = "Not added: " + r.Why; brush = "Red"; break;
                    case "dismissed": sub = "Dismissed"; brush = "Muted"; break;
                    default: sub = "Undone"; brush = "Muted"; break;
                }
                desc.Children.Add(new TextBlock { Text = (a == null ? "" : a.Name + " · ") + sub, FontSize = 10.5, Foreground = Ui.R(brush), TextTrimming = TextTrimming.CharacterEllipsis });
                var acts = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
                Func<string, string, Button> B = (label, what) => { var b = Ui.Ghost(label, () => { if (Snap.On) return; if (what == "undo" && !Dialogs.Confirm(this, "Undo " + r.Payee + "?", "The transaction added from your phone is removed from your vault (the phone is told on the next phone copy).", "Undo", true)) return; var e = c.PhoneResultAction(r, what); Say(e ?? (what == "undo" ? "Removed." : what == "add" ? "Added." : "Dismissed.")); BuildPage(); }); b.Padding = new Thickness(8, 2, 8, 2); return b; };
                if (st == "added") acts.Children.Add(B("Undo", "undo"));
                if (st == "held") { acts.Children.Add(B("Add anyway", "add")); acts.Children.Add(B("Dismiss", "dismiss")); }
                rows.Add(new UIElement[] { W.Cell(Dates.Nice(r.Date), "Muted", true), desc, W.MoneyText(r.Amount, a == null ? d.HomeCurrency : a.Currency), acts });
            }
            var tbl = W.Table(new double[] { 100, 0, 100, 250 }, new[] { "Date", "From your phone", "Amount", "" }, rows); tbl.Margin = new Thickness(0, 2, 0, 0);
            pc.Children.Add(tbl);
        }
        static string Ago(DateTime t)
        {
            var m = (DateTime.Now - t).TotalMinutes;
            return m < 1 ? "just now" : m < 60 ? (int)m + " min ago" : m < 24 * 60 ? (int)(m / 60) + " h ago" : t.ToString("d MMM yyyy, HH:mm", CultureInfo.InvariantCulture);
        }
        public static string SnapOldPhoneFolder;   // --snap: a made-up old folder
        // 1.4: Change sync folder - copy the phone copy and its outboxes, check them, switch, then say what to do on the phone
        void ChangeSyncFolder()
        {
            using (var dlg = new System.Windows.Forms.FolderBrowserDialog { Description = "The new sync folder: the phone copy and its outbox are copied there and checked first. The old folder is left as it was.", ShowNewFolderButton = true })
            {
                var od = Environment.GetEnvironmentVariable("OneDrive"); if (!string.IsNullOrEmpty(od) && Directory.Exists(od)) dlg.SelectedPath = od;
                if (dlg.ShowDialog() != System.Windows.Forms.DialogResult.OK || string.IsNullOrEmpty(dlg.SelectedPath)) return;
                var to = dlg.SelectedPath;
                c.MovePhoneCopy(to, e =>
                {
                    if (e != null) { Say(e); Dialogs.Info(this, "The sync folder wasn't changed", e); BuildPage(); return; }
                    Say("The phone copy is in the new folder now.");
                    Dialogs.Info(this, "Now pick the new files on your phone", "The phone copy and its outbox were copied to the new folder and checked, and Hallow Financials uses that folder from now on. The old folder is left as it was.\n\nOn your phone, in Hallow Financials for Android:\n1. Settings > Pick the phone copy - choose \"" + PhoneCopy.FileName + "\" in the new folder.\n2. Settings > Outbox file - choose \"" + PhoneOutbox.NameFor(1) + "\" there (or the one your phone used).\n\nUntil then expenses the phone sends to the old folder are still read here for 30 days.");
                    BuildPage();
                });
            }
        }
        bool PickPhoneFolder()
        {
            using (var dlg = new System.Windows.Forms.FolderBrowserDialog { Description = "Where should the phone copy go? Pick a folder your phone can reach - your OneDrive folder, or one inside it.", ShowNewFolderButton = true })
            {
                if (!string.IsNullOrEmpty(c.S.PhoneCopyFolder) && Directory.Exists(c.S.PhoneCopyFolder)) dlg.SelectedPath = c.S.PhoneCopyFolder;
                else { var od = Environment.GetEnvironmentVariable("OneDrive"); if (!string.IsNullOrEmpty(od) && Directory.Exists(od)) dlg.SelectedPath = od; }
                if (dlg.ShowDialog() != System.Windows.Forms.DialogResult.OK || string.IsNullOrEmpty(dlg.SelectedPath)) return false;
                c.SetPhoneCopyFolder(dlg.SelectedPath);
            }
            c.WritePhoneCopy(e => { Say(e ?? "Phone copy written - pick it in Hallow Financials for Android."); BuildPage(); });
            BuildPage(); return true;
        }
    }
}
