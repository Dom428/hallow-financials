// Hallow Financials - the Import page: pick a CSV / OFX / QFX file your bank's website gave you, map the CSV's columns (remembered per
// bank), see what's new and what's already here (duplicates are skipped), import into an account. The import history can undo an
// import. SimpleFIN Bridge (optional) lives here too. Files are only read - nothing is uploaded anywhere.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;

namespace HallowFinancials
{
    public partial class MainWindow
    {
        class CsvState { public string Name; public List<List<string>> Rows; public CsvMapping Map; public string AccountId; public string Remember = ""; public bool Remembered; }
        class OfxState { public string Name, Kind; public List<Statement> Statements; public List<string> Targets = new List<string>(); }
        CsvState csv; OfxState ofx;

        FrameworkElement ImportPage()
        {
            var d = c.D; var sp = new StackPanel();
            sp.Children.Add(W.PageHead("Import", "From your bank's website: download your transactions as CSV, OFX or QFX (Quicken), then pick the file here.",
                Ui.Btn("Choose a file...", PickFile, true)));
            if (d.Accounts.Count == 0) sp.Children.Add(W.Note("Tip: add your accounts first (Accounts page) - or let an OFX file create them for you."));
            if (csv != null) sp.Children.Add(CsvWizard());
            else if (ofx != null) sp.Children.Add(OfxPreview());
            else sp.Children.Add(W.Note("Hallow Financials never asks for your bank password. Files are read on this PC and only what you import is kept - in your encrypted vault.", "Green", "GreenBg", "lock"));
            // SimpleFIN
            sp.Children.Add(SimpleFinCard());
            // history
            var rows = new List<UIElement[]>(); var recent = d.Imports.AsEnumerable().Reverse().Take(12).ToList();
            foreach (var r in recent)
            {
                var rr = r; var a = d.AccountById(r.AccountId); DateTime w; var when = DateTime.TryParse(r.When, CultureInfo.InvariantCulture, DateTimeStyles.None, out w) ? w.ToString("d MMM yyyy HH:mm", CultureInfo.InvariantCulture) : r.When;
                var undo = Ui.Btn("Undo", () =>
                {
                    if (!Dialogs.Confirm(this, "Undo this import?", "The " + rr.Added + " transactions it added are removed (changes you made to them too" + (d.Txns.Any(t => t.ImportId == rr.Id && t.Receipts != null) ? ", and the receipts you added to them" : "") + ").", "Undo import", true)) return;
                    var n = Importer.Undo(d, rr.Id); Save("Removed " + n + " transactions.");
                }); undo.Padding = new Thickness(8, 2, 8, 2);
                if (!d.Txns.Any(t => t.ImportId == r.Id)) undo.IsEnabled = false;
                rows.Add(new UIElement[] { W.Cell(when, "Muted", true), W.Cell(r.Kind == "simplefin" ? "BANK SYNC" : r.Kind.ToUpperInvariant(), "TextSoft", true), W.Cell(a == null ? "-" : a.Name), W.Cell(r.Added + " added, " + r.Duplicates + " duplicate" + (r.Duplicates == 1 ? "" : "s") + " skipped", "TextSoft"), undo });
            }
            sp.Children.Add(new Border { Height = 6 }); sp.Children.Add(Ui.Caps("Recent imports")); sp.Children.Add(new Border { Height = 8 });
            if (rows.Count == 0) sp.Children.Add(Ui.Muted("Nothing imported yet.", 12));
            else sp.Children.Add(Ui.Card(W.Table(new double[] { 150, 90, 200, 0, 90 }, new[] { "When", "Kind", "Account", "Result", "" }, rows), 0));
            if (d.Mappings.Count > 0) sp.Children.Add(Ui.Muted("Remembered CSV layouts: " + string.Join(", ", d.Mappings.Select(m => m.Name)) + " - a file with the same columns is mapped for you.", 11.5, 0));
            return Wrap(sp);
        }
        void PickFile()
        {
            var dlg = new Microsoft.Win32.OpenFileDialog { Filter = "Bank statements (*.csv;*.ofx;*.qfx;*.qbo;*.txt)|*.csv;*.ofx;*.qfx;*.qbo;*.txt|All files|*.*", Title = "Import a statement" };
            if (dlg.ShowDialog(this) != true) return;
            string text;
            try { var fi = new FileInfo(dlg.FileName); if (fi.Length > 50L * 1024 * 1024) { Say("That file is too big to be a statement."); return; } text = Csv.ReadText(dlg.FileName); }
            catch (Exception e) { Say("Couldn't read the file: " + e.Message); return; }
            LoadImport(Path.GetFileName(dlg.FileName), text);
        }
        public void LoadImport(string name, string text)
        {
            csv = null; ofx = null; var d = c.D;
            if (Ofx.Looks(text))
            {
                try
                {
                    var sts = Ofx.Statements(text); var st = new OfxState { Name = name, Kind = name.ToLowerInvariant().EndsWith(".qfx") ? "qfx" : "ofx", Statements = sts };
                    foreach (var s in sts)
                    {
                        var match = d.Accounts.FirstOrDefault(a => s.AccountId.Length > 0 && a.Mask == s.AccountId) ?? (sts.Count == 1 ? d.Accounts.FirstOrDefault(a => a.Type == (s.AccountType == "credit" ? "credit" : s.AccountType == "savings" ? "savings" : "checking") && !a.Closed && a.Mask == "") : null);
                        st.Targets.Add(match == null ? "new" : match.Id);
                    }
                    ofx = st;
                }
                catch (FormatException e) { Say(e.Message); }
            }
            else
            {
                var delim = Csv.GuessDelimiter(text); var rows = Csv.Parse(text, delim);
                if (rows.Count < 1) { Say("That file has no rows."); BuildPage(); return; }
                var mem = rows.Count > 0 ? Csv.Remembered(d, rows[0]) : null;
                var st = new CsvState { Name = name, Rows = rows };
                if (mem != null) { st.Map = Clone(mem); st.Remembered = true; st.Remember = mem.Name; st.AccountId = mem.AccountId; }
                else { st.Map = Csv.Guess(rows, delim); st.Remember = Path.GetFileNameWithoutExtension(name); }
                if (st.AccountId == null || d.AccountById(st.AccountId) == null) { var a = d.Accounts.FirstOrDefault(x => !x.Closed); st.AccountId = a == null ? null : a.Id; }
                csv = st;
            }
            BuildPage();
        }
        static CsvMapping Clone(CsvMapping m) { return new CsvMapping { Name = m.Name, Signature = m.Signature, Delimiter = m.Delimiter, HasHeader = m.HasHeader, Date = m.Date, Description = m.Description, Amount = m.Amount, Debit = m.Debit, Credit = m.Credit, Balance = m.Balance, Memo = m.Memo, DateFormat = m.DateFormat, DecimalComma = m.DecimalComma, Flip = m.Flip, AccountId = m.AccountId, Category = m.Category, Split = m.Split }; }

        FrameworkElement CsvWizard()
        {
            var d = c.D; var m = csv.Map; var box = new StackPanel();
            box.Children.Add(Ui.T("CSV: " + csv.Name, 15, true, null, 2));
            box.Children.Add(Ui.Muted(csv.Remembered ? "Mapped with your remembered layout \"" + csv.Remember + "\" - check it and import." : "Tell Hallow Financials which column is which. It's remembered for this bank's files next time.", 12, 12));
            var header = csv.Rows[0]; int ncol = csv.Rows.Max(r => r.Count);
            var colOpts = new List<string[]> { new[] { "-1", "(none)" } };
            for (int i = 0; i < ncol; i++) colOpts.Add(new[] { i.ToString(), "Column " + (i + 1) + (m.HasHeader && i < header.Count && header[i].Length > 0 ? ": " + header[i] : "") });
            var g = new WrapPanel();
            Func<string, int, Action<int>, FrameworkElement> col = (label, val, set) => Pad(W.Labeled(label, W.Pick(colOpts, val.ToString(), v => { set(int.Parse(v)); BuildPage(); }, 190)));
            g.Children.Add(col("Date", m.Date, v => m.Date = v));
            g.Children.Add(col("Description", m.Description, v => m.Description = v));
            bool split = m.Debit >= 0 || m.Credit >= 0;
            if (!split) g.Children.Add(col("Amount", m.Amount, v => m.Amount = v));
            else { g.Children.Add(col("Debit (money out)", m.Debit, v => m.Debit = v)); g.Children.Add(col("Credit (money in)", m.Credit, v => m.Credit = v)); }
            g.Children.Add(col("Balance (optional)", m.Balance, v => m.Balance = v));
            g.Children.Add(col("Memo (optional)", m.Memo, v => m.Memo = v));
            // 1.5: a category column (names) and the Split column of Hallow Financials' own export (lines with the same id = one split transaction)
            g.Children.Add(col("Category (optional)", m.Category ?? -1, v => m.Category = v < 0 ? (int?)null : v));
            if (m.Split.HasValue) g.Children.Add(col("Split id (optional)", m.Split.Value, v => m.Split = v < 0 ? (int?)null : v));
            box.Children.Add(g);
            var g2 = new WrapPanel();
            var fmts = new List<string[]> { new[] { "", "Detect" } }; fmts.AddRange(Csv.DateFormats.Select(f => new[] { f, f.ToLowerInvariant() }));
            g2.Children.Add(Pad(W.Labeled("Date format", W.Pick(fmts, m.DateFormat ?? "", v => { m.DateFormat = v; BuildPage(); }, 150))));
            var ao = W.AccountOptions(d); ao.Add(new[] { "new", "+ New account" });
            g2.Children.Add(Pad(W.Labeled("Import into", W.Pick(ao, csv.AccountId ?? "new", v => csv.AccountId = v, 210))));
            var rem = Ui.Field(csv.Remember, 220); rem.TextChanged += (s, e) => csv.Remember = rem.Text; g2.Children.Add(Pad(W.Labeled("Remember this layout as", rem)));
            box.Children.Add(g2);
            var sw = new WrapPanel { Margin = new Thickness(0, 0, 0, 8) };
            Action<string, bool, Action<bool>> S = (t, on, set) => { var x = Ui.Switch(t, on, v => { set(v); BuildPage(); }); x.Margin = new Thickness(0, 0, 18, 0); sw.Children.Add(x); };
            S("First row is a header", m.HasHeader, v => m.HasHeader = v);
            S("Separate debit / credit columns", split, v => { if (v) { m.Debit = m.Amount; m.Credit = -1; m.Amount = -1; } else { m.Amount = m.Debit >= 0 ? m.Debit : m.Credit; m.Debit = -1; m.Credit = -1; } });
            S("Decimal comma (12,50)", m.DecimalComma, v => m.DecimalComma = v);
            S("Purchases are positive numbers (flip signs)", m.Flip, v => m.Flip = v);
            box.Children.Add(sw);
            // the preview: what each row becomes
            var rows = Csv.Read(csv.Rows, m);
            string acct = csv.AccountId != null && csv.AccountId != "new" ? csv.AccountId : null;
            if (acct != null) Dedup.Mark(d, acct, rows);
            int ok = rows.Count(r => r.Problem == null && !r.Duplicate), dup = rows.Count(r => r.Duplicate), bad = rows.Count(r => r.Problem != null);
            var prow = new List<UIElement[]>();
            foreach (var r in rows.Take(8))
                prow.Add(new UIElement[] { W.Cell(r.Date.Length > 0 ? Dates.Nice(r.Date) : "?", "Muted", true), W.Cell(r.Description), W.MoneyText(r.Amount, acct == null ? Home : d.AccountById(acct).Currency),
                    W.Cell(r.Problem != null ? "can't read: " + r.Problem : r.Duplicate ? "already here - skipped" : r.Parts != null ? "new \u00B7 split in " + r.Parts.Count : "new", r.Problem != null ? "Red" : r.Duplicate ? "Amber" : "Green") });
            box.Children.Add(Ui.Card(W.Table(new double[] { 120, 0, 130, 220 }, new[] { "Date", "Description", "Amount", "Status" }, prow), 0));
            box.Children.Add(Ui.Muted(rows.Count + " rows: " + ok + " new, " + dup + " already here, " + bad + " can't be read" + (rows.Count > 8 ? " (the first 8 shown)" : ""), 11.5, 10));
            if (m.Date < 0 || (m.Amount < 0 && m.Debit < 0 && m.Credit < 0)) box.Children.Add(Ui.T("Pick the date and amount columns first.", 12, false, Ui.R("Amber"), 8));
            var btns = new WrapPanel();
            var go = Ui.Btn("Import " + ok + " transaction" + (ok == 1 ? "" : "s"), () =>
            {
                if (m.Date < 0 || (m.Amount < 0 && m.Debit < 0 && m.Credit < 0)) { Say("Pick the date and amount columns first."); return; }
                var target = csv.AccountId;
                if (target == null || target == "new") { var na = new Account { Name = string.IsNullOrWhiteSpace(csv.Remember) ? "Imported account" : csv.Remember, Currency = Home, StartDate = rows.Where(r => r.Problem == null).Select(r => r.Date).DefaultIfEmpty(Dates.Str(c.Today)).Min() }; d.Accounts.Add(na); target = na.Id; Dedup.Mark(d, target, rows); }
                var res = Importer.Commit(d, target, rows, "csv", null, null);
                if (m.HasHeader && csv.Rows.Count > 0)
                {
                    m.Signature = Csv.Signature(csv.Rows[0]); m.Name = string.IsNullOrWhiteSpace(csv.Remember) ? csv.Name : csv.Remember.Trim(); m.AccountId = target;
                    d.Mappings.RemoveAll(x => x.Signature == m.Signature); d.Mappings.Add(m);
                }
                csv = null; Save(ImportSaid(res));
            }, true);
            go.IsEnabled = ok > 0; btns.Children.Add(go); btns.Children.Add(Ui.Btn("Cancel", () => { csv = null; BuildPage(); }));
            box.Children.Add(btns);
            var card = Ui.Card(box, 16); card.Margin = new Thickness(0, 0, 0, 14); card.Background = Ui.R("PanelHi"); return card;
        }
        static string ImportSaid(Importer.Result r) { return "Imported " + r.Added + " transaction" + (r.Added == 1 ? "" : "s") + (r.Duplicates > 0 ? ", skipped " + r.Duplicates + " already here" : "") + (r.Transfers > 0 ? ", found " + r.Transfers + " transfer" + (r.Transfers == 1 ? "" : "s") + " between your accounts" : "") + "."; }

        FrameworkElement OfxPreview()
        {
            var d = c.D; var box = new StackPanel();
            box.Children.Add(Ui.T(ofx.Kind.ToUpperInvariant() + ": " + ofx.Name, 15, true, null, 2));
            box.Children.Add(Ui.Muted(ofx.Statements.Count + " statement" + (ofx.Statements.Count == 1 ? "" : "s") + " in this file. Pick the account each one goes into (matched by the last 4 digits when it can).", 12, 12));
            int total = 0;
            for (int i = 0; i < ofx.Statements.Count; i++)
            {
                var s = ofx.Statements[i]; int ii = i;
                var target = ofx.Targets[i];
                if (target != "new") Dedup.Mark(d, target, s.Rows); else foreach (var r in s.Rows) r.Duplicate = false;
                int ok = s.Rows.Count(r => r.Problem == null && !r.Duplicate), dup = s.Rows.Count(r => r.Duplicate); total += ok;
                var line = new DockPanel { Margin = new Thickness(0, 0, 0, 8) };
                var ao = W.AccountOptions(d); ao.Add(new[] { "new", "+ New account" });
                var pick = W.Pick(ao, target, v => { ofx.Targets[ii] = v; BuildPage(); }, 220); DockPanel.SetDock(pick, Dock.Right); line.Children.Add(pick);
                var desc = (s.Org.Length > 0 ? s.Org + " " : "") + (s.AccountType.Length > 0 ? AccountTypes.Label(s.AccountType == "credit" ? "credit" : s.AccountType == "savings" ? "savings" : "checking").ToLowerInvariant() + " " : "") + (s.AccountId.Length > 0 ? "\u2022\u2022" + s.AccountId : "");
                var t = new StackPanel(); t.Children.Add(new TextBlock { Text = desc.Trim().Length > 0 ? desc.Trim() : "Statement " + (i + 1), FontWeight = FontWeights.SemiBold });
                t.Children.Add(Ui.Muted(s.Rows.Count + " transactions: " + ok + " new, " + dup + " already here" + (s.LedgerBalance.HasValue ? " \u00B7 balance " + Money.Fmt(s.LedgerBalance.Value, s.Currency.Length == 3 ? s.Currency : Home) + " on " + Dates.Nice(s.LedgerDate) : ""), 11.5));
                line.Children.Add(t); box.Children.Add(line);
            }
            var btns = new WrapPanel();
            var go = Ui.Btn("Import " + total + " transaction" + (total == 1 ? "" : "s"), () =>
            {
                var said = new List<string>(); var all = new Importer.Result();
                for (int i = 0; i < ofx.Statements.Count; i++)
                {
                    var s = ofx.Statements[i]; var target = ofx.Targets[i];
                    if (target == "new")
                    {
                        var type = s.AccountType == "credit" ? "credit" : s.AccountType == "savings" ? "savings" : "checking";
                        var na = new Account { Name = (s.Org.Length > 0 ? s.Org + " " : "") + AccountTypes.Label(type) + (s.AccountId.Length > 0 ? " " + s.AccountId : ""), Type = type, Mask = s.AccountId, Bank = s.Org, Currency = s.Currency.Length == 3 ? s.Currency.ToUpperInvariant() : Home,
                            StartDate = s.Rows.Where(r => r.Problem == null).Select(r => r.Date).DefaultIfEmpty(Dates.Str(c.Today)).Min() };
                        d.Accounts.Add(na); target = na.Id; Dedup.Mark(d, target, s.Rows);
                    }
                    else { var a = d.AccountById(target); if (a != null && a.Mask == "" && s.AccountId.Length > 0) a.Mask = s.AccountId; }
                    var res = Importer.Commit(d, target, s.Rows, ofx.Kind, s.LedgerBalance, s.LedgerDate);
                    all.Added += res.Added; all.Duplicates += res.Duplicates; all.Transfers += res.Transfers;
                }
                ofx = null; Save(ImportSaid(all));
            }, true);
            go.IsEnabled = total > 0; btns.Children.Add(go); btns.Children.Add(Ui.Btn("Cancel", () => { ofx = null; BuildPage(); }));
            box.Children.Add(btns);
            var card = Ui.Card(box, 16); card.Margin = new Thickness(0, 0, 0, 14); card.Background = Ui.R("PanelHi"); return card;
        }

        FrameworkElement SimpleFinCard()
        {
            var d = c.D; var box = new StackPanel();
            var head = new DockPanel(); head.Children.Add(Ui.Caps("Bank connection (optional)")); box.Children.Add(head); box.Children.Add(new Border { Height = 6 });
            var set = d.SimpleFin != null && !string.IsNullOrEmpty(d.SimpleFin.AccessUrl);
            if (!set)
            {
                box.Children.Add(Ui.Muted("Off. If you use SimpleFIN Bridge (a paid service at simplefin.org that connects to your bank - you sign in to your bank there, never here), paste a setup token to sync your accounts' transactions read-only. Apart from checking for updates, that sync is the only thing Hallow Financials ever sends over the internet; your access is kept inside the encrypted vault.", 12, 10));
                var tok = Ui.Field("", 460); var row = new WrapPanel(); row.Children.Add(tok); row.Children.Add(new Border { Width = 8 });
                row.Children.Add(Ui.Btn("Set up", () => { var t = tok.Text; tok.Text = ""; c.SetupSimpleFin(t, e => Say(e ?? "Your bank connection is set up - click Sync now.")); }, true));
                box.Children.Add(W.Labeled("Setup token", row, 0));
            }
            else
            {
                DateTime last; var ls = DateTime.TryParse(d.SimpleFin.LastSync, CultureInfo.InvariantCulture, DateTimeStyles.None, out last) ? last.ToString("d MMM yyyy HH:mm", CultureInfo.InvariantCulture) : "never";
                var conn = Ui.T("Connected \u00B7 last sync: " + ls, 12.5, false, null, 4); conn.ToolTip = SimpleFin.Host(d.SimpleFin.AccessUrl); box.Children.Add(conn);   // 1.1.1: the host only in the tooltip
                if (!string.IsNullOrEmpty(d.SimpleFin.LastError)) box.Children.Add(Ui.T(d.SimpleFin.LastError, 12, false, Ui.R("Amber"), 4));
                box.Children.Add(Ui.Muted("Read-only: your bank connection can't move money. Sync fetches the last 90 days the first time, then from a week before the last sync; duplicates are skipped.", 11.5, 10));
                var row = new WrapPanel();
                row.Children.Add(Ui.Btn("Sync now", () => c.SyncSimpleFin((msg, e) => Say(e ?? ("Bank sync: " + msg))), true));
                row.Children.Add(Ui.Btn("Forget bank connection", () => { if (Dialogs.Confirm(this, "Forget your bank connection?", "The saved access is removed from the vault. Your transactions stay. To stop it on SimpleFIN Bridge's side too, revoke the app there.", "Forget", true)) { c.ForgetSimpleFin(); Say("Your bank connection is off."); } }));
                box.Children.Add(row);
            }
            var card = Ui.Card(box, 14); card.Margin = new Thickness(0, 0, 0, 14); return card;
        }
    }
}
