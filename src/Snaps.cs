// Hallow Financials - "--snap <folder>": every page rendered off-screen with the made-up household (FakeHousehold - never real data,
// never the real vault), in dark and in light ("-light"). Nothing is saved, nothing is sent, no window is shown.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;

namespace HallowFinancials
{
    public static class Snaps
    {
        public static void All(string dir)
        {
            foreach (var light in new[] { false, true }) { Program.ForceLight = light; Program.LoadTheme(Application.Current); Pass(dir, light ? "-light" : ""); }
        }
        static void Pass(string dir, string sfx)
        {
            Func<string, string> F = n => Path.Combine(dir, n + sfx + ".png");
            var today = DateTime.Today;
            var c = new Controller(true, true) { SnapToday = today };
            c.S.AutoLockMinutes = 5; c.S.Look = "hallow"; c.S.UseHello = true; c.S.Reminders = true;
            // the lock screens first (no vault open)
            c.SnapHasVault = false; var w = new MainWindow(c); Snap.Save(w, F("create"), 1300, 820);
            c.SnapHasVault = true; w.Rebuild(); Snap.Save(w, F("unlock"), 1300, 820);
            c.V = Vault.Pretend(FakeHousehold.Make(today));
            w.SnapKit("HF-EXAMPL-E2KEY3-NOTRE4-AL5678-ABCD9Z"); Snap.Save(w, F("emergency-kit"), 1300, 820); w.SnapKit(null);
            foreach (var p in MainWindow.Pages) { w.Show(p[0]); Snap.Save(w, F(p[0]), 1300, 860); }
            // the smallest window (1040 px): tabs that don't fit fold into the More menu
            foreach (var n in new[] { "overview", "transactions", "budgets" }) { w.Show(n); Snap.Save(w, F(n + "-narrow"), 1040, 700); }
            // a CSV being mapped, and an OFX file with two statements
            w.Show("import"); w.LoadImport("example-bank-checking.csv", SampleCsv(today)); Snap.Save(w, F("import-csv"), 1300, 900);
            w.LoadImport("example-card.ofx", SampleOfx(today)); Snap.Save(w, F("import-ofx"), 1300, 860); w.SnapClear();
            // "always categorise like this?"
            w.Show("transactions"); w.SnapLearn("corner cafe", "dining", "Corner Cafe", 37); Snap.Save(w, F("transactions-learn"), 1300, 860); w.SnapClear();
            // editors
            w.Show("accounts"); w.SnapEdit("account"); Snap.Save(w, F("accounts-edit"), 1300, 860); w.SnapClear();
            w.Show("bills"); w.SnapEdit("bill"); Snap.Save(w, F("bills-edit"), 1300, 860); w.SnapClear();
            w.Show("forecast"); w.SnapForecast(90); Snap.Save(w, F("forecast-90"), 1300, 900); w.SnapForecast(30);
            w.Show("settings"); w.SnapEdit("key"); Snap.Save(w, F("settings-key"), 1300, 1300); w.SnapClear();
            // 1.1.1: the whole Settings page down to About, and a bank connection that's set up (made-up host, one linked account)
            w.Show("settings"); Snap.Save(w, F("settings-full"), 1300, 0);
            var sd = c.D; var a0 = sd.Accounts[0]; sd.SimpleFin = new SimpleFinState { AccessUrl = "https://demo:demo@bridge.example/simplefin", LastSync = today.AddHours(-3).ToString("s") }; a0.SimpleFinId = "ACT-DEMO";
            w.Show("import"); Snap.Save(w, F("import-bank-connected"), 1300, 0); w.Show("accounts"); Snap.Save(w, F("accounts-bank-connected"), 1300, 860);
            sd.SimpleFin = null; a0.SimpleFinId = null;
            // 1.2: Settings > Phone copy, off and on (a made-up folder - nothing is written in this mode)
            MainWindow.SnapPhoneFolder = null; w.Show("settings"); Snap.Save(w, F("settings-phone-off"), 1300, 0);
            MainWindow.SnapPhoneFolder = @"C:\Users\Example\OneDrive\Hallow Financials"; w.Show("settings"); Snap.Save(w, F("settings-phone-on"), 1300, 0); Snap.Save(w, F("settings-phone-on-narrow"), 1040, 0);
            // 1.3: expenses from the phone - made-up results (added, held, refused) and outboxes, in Settings and in Transactions
            var ph = new PhoneDevice { Dev = "0123456789abcdef0123456789abcdef", Name = "Example Phone", Seq = 4, Seen = DateTime.Now.AddMinutes(-3).ToString("s") };
            var cash = sd.Accounts.FirstOrDefault(a => a.Type == "cash") ?? a0; var card = sd.Accounts.FirstOrDefault(a => a.Type == "credit") ?? a0;
            Func<int, string, decimal, Account, string, string, PhoneResult> R = (seq, payee, amt, acct, cat, note) => new PhoneResult { Seq = seq, Id = seq.ToString("x32"), When = DateTime.Now.AddMinutes(-10 + seq).ToString("s"), Date = Dates.Str(today.AddDays(seq - 4)), Payee = payee, Amount = amt, AccountId = acct.Id, Category = cat, Note = note };
            var r1 = R(1, "Farmers market", -18.50m, cash, "groceries", "Apples and bread"); var r2 = R(2, "Corner Cafe", -4.75m, card, "dining", "");
            var r3 = R(3, "Parking", -6m, card, "transport", ""); r3.State = "held"; r3.Why = "Looks like CITY PARKING 0042 on " + Dates.Nice(Dates.Str(today.AddDays(-1)));
            var r4 = R(4, "Book fair", -12m, a0, "shopping", ""); r4.State = "refused"; r4.Why = "The date is in the future.";
            foreach (var rr in new[] { r1, r2 }) { var t = new Txn { AccountId = rr.AccountId, Date = rr.Date, Amount = rr.Amount, Description = rr.Payee, Note = rr.Note, Category = rr.Category, CatSource = "manual", FitId = PhoneExpenses.FitPrefix + rr.Id, ImportId = "snap-phone" }; sd.Txns.Add(t); rr.TxnId = t.Id; rr.State = "added"; }
            ph.Results.AddRange(new[] { r1, r2, r3, r4 }); sd.Phones.Add(ph);
            MainWindow.SnapOutbox = new List<PhoneOutbox.Status> { new PhoneOutbox.Status { File = PhoneOutbox.NameFor(1), Dev = ph.Dev, State = "ok", Records = 2, Seqs = new List<long> { 4, 5 } }, new PhoneOutbox.Status { File = PhoneOutbox.NameFor(2), State = "waiting" } };
            w.Show("settings"); Snap.Save(w, F("settings-phone-expenses"), 1300, 0); Snap.Save(w, F("settings-phone-expenses-narrow"), 1040, 0);
            w.Show("transactions"); Snap.Save(w, F("transactions-phone"), 1300, 860); Snap.Save(w, F("transactions-phone-narrow"), 1040, 700);
            sd.Txns.RemoveAll(t => t.ImportId == "snap-phone"); sd.Phones.Clear(); MainWindow.SnapOutbox = null;
            // 1.4: Settings > Off-PC backup (made-up drive ID and NAS name - nothing is looked at or written in this mode): not set up while the
            // phone copy is the only copy outside the PC, a USB drive that's fine, waiting for it, due, a NAS that failed; Change sync folder's note
            var S = c.S; var now = DateTime.Now;
            Action<string> Off = n => { w.ShowBackup(); Snap.Save(w, F("settings-offsite-" + n), 1300, 0); Snap.Save(w, F("settings-offsite-" + n + "-narrow"), 1040, 0); };
            S.OffsiteKind = null; S.OffsiteOn = false; Off("setup");
            S.OffsiteKind = "usb"; S.OffsiteVolume = "1A2B-3C4D"; S.OffsitePath = ""; S.OffsiteOn = true; S.OffsiteKeep = 10; S.OffsiteSince = now.AddDays(-20).ToString("s");
            S.OffsiteLast = now.AddHours(-2).ToString("s"); c.OffsiteReachable = true; Off("usb");
            S.OffsiteLast = now.AddDays(-3).ToString("s"); c.OffsiteReachable = false; Off("waiting");
            S.OffsiteLast = now.AddDays(-34).ToString("s"); Off("due");
            S.OffsiteKind = "nas"; S.OffsiteVolume = null; S.OffsitePath = @"\\nas.example\family\backups"; S.OffsiteLast = now.AddDays(-2).ToString("s"); S.OffsiteFailed = true; c.OffsiteReachable = true;
            S.OffsiteProblem = "Couldn't write the backup: there isn't enough space on the disk."; Off("failed");
            S.OffsiteKind = null; S.OffsiteOn = false; S.OffsiteLast = null; S.OffsiteFailed = false; S.OffsiteProblem = null; c.OffsiteReachable = null;
            MainWindow.SnapOldPhoneFolder = @"C:\Users\Example\Dropbox\Hallow Financials"; w.Show("settings"); Snap.Save(w, F("settings-phone-moved"), 1300, 0); Snap.Save(w, F("settings-phone-moved-narrow"), 1040, 0);
            MainWindow.SnapOldPhoneFolder = null;
            MainWindow.SnapPhoneFolder = null;
            // 1.5: a split transaction (a grocery run with household things and vitamins in it) shown with its parts and the undo bar, the
            // category filter finding it by a part, the split editor with something still to put in a part; pay twice a month on the Bills page
            // (found first, then on the schedule, moved to the Friday before a weekend), its editor, the calendar, the forecast and the overview
            var gl = sd.Txns.Where(t => t.Description.StartsWith("GREEN LEAF") && t.Amount < -60m).OrderByDescending(t => t.Date).First();
            var glu = Splits.Set(sd, gl, new List<SplitPart> { new SplitPart { Category = "groceries", Amount = gl.Amount + 22.50m }, new SplitPart { Category = "shopping", Amount = -12.50m, Note = "Kitchen towels" }, new SplitPart { Category = "health", Amount = -10m, Note = "Vitamins" } });
            w.Show("transactions"); w.SnapSplit(gl, glu); Snap.Save(w, F("transactions-split"), 1300, 860); Snap.Save(w, F("transactions-split-narrow"), 1040, 700);
            w.SnapSplit(gl, null); w.SnapCategoryFilter("health"); Snap.Save(w, F("transactions-split-filter"), 1300, 700); w.SnapClear();
            var other = sd.Txns.Where(t => t.Amount < -20m && !t.IsTransfer && !t.IsSplit).OrderByDescending(t => t.Date).First();
            w.SnapSplitEditor(other, new[] { new[] { other.Category, "20.00", "" }, new[] { "shopping", "", "Gift wrap" }, new[] { "", "", "" } });
            Snap.Save(w, F("transactions-split-editor"), 1300, 860); Snap.Save(w, F("transactions-split-editor-narrow"), 1040, 760); w.SnapClear();
            w.Show("bills"); Snap.Save(w, F("bills-pay-found"), 1300, 0);
            var payDays = new[] { 1, 15 };
            var pay = new Bill { Name = "Acme Works pay", Amount = 2150m, Currency = "USD", Days = payDays, Repeat = "monthly", Weekend = "before", Holidays = true, Category = "income", Income = true, Merchant = Categorizer.MerchantKey("ACME WORKS PAYROLL"), NextDue = Dates.Str(TwiceMonthly.OnOrAfter(payDays, today)), RemindDays = 0 };
            sd.Incomes.Add(pay);
            w.Show("bills"); Snap.Save(w, F("bills-pay"), 1300, 0); Snap.Save(w, F("bills-pay-narrow"), 1040, 0);
            w.SnapEditBill(pay); Snap.Save(w, F("bills-pay-edit"), 1300, 0); Snap.Save(w, F("bills-pay-edit-narrow"), 1040, 0); w.SnapClear();
            w.Show("forecast"); Snap.Save(w, F("forecast-pay"), 1300, 0);
            w.Show("overview"); Snap.Save(w, F("overview-pay"), 1300, 860);
            sd.Incomes.Clear(); Splits.Restore(sd, glu);
            // 1.6: receipts on a purchase (a drawn picture, a PDF, a file that's gone), the filter and the undo bar; a euro account with a typed
            // rate counting in the totals, the hint once a rate is old, and the two new Settings cards
            MainWindow.SnapReceipt = r => r.Name.StartsWith("coffee") ? DrawnReceipt() : null;
            Func<string, string, long, ReceiptRef> Rcpt = (n, k, s) => new ReceiptRef { Id = Guid.NewGuid().ToString("N"), Name = n, Kind = k, Size = s, Added = Dates.Str(today) };
            Receipts.Attach(other, Rcpt("coffee machine.jpg", "jpg", 412000)); Receipts.Attach(other, Rcpt("warranty.pdf", "pdf", 1290000)); Receipts.Attach(other, Rcpt("box label.png", "png", 88000));
            Receipts.Attach(sd.Txns.Where(t => t.Amount < 0 && t != other).OrderByDescending(t => t.Date).Skip(2).First(), Rcpt("coffee beans.jpg", "jpg", 230000));
            w.Show("transactions"); w.SnapReceipts(other, 0, null); Snap.Save(w, F("receipts"), 1300, 900); Snap.Save(w, F("receipts-narrow"), 1040, 820);
            w.SnapReceipts(other, 2, null); Snap.Save(w, F("receipts-missing"), 1300, 860);
            w.SnapReceipts(null, 0, null); w.SnapReceiptFilter(Receipts.Remove(other, other.Receipts[1])); Snap.Save(w, F("receipts-filter"), 1300, 600); w.SnapClear();
            var eu = new Account { Name = "Euro Travel", Type = "checking", Currency = "EUR", StartBalance = 1450m, StartDate = Dates.Str(today.AddMonths(-13)) }; var gb = new Account { Name = "Pound Savings", Type = "savings", Currency = "GBP", StartBalance = 300m, StartDate = eu.StartDate };
            sd.Accounts.Add(eu); sd.Accounts.Add(gb);
            for (int i = 0; i < 5; i++) { sd.Txns.Add(new Txn { AccountId = eu.Id, Date = Dates.Str(today.AddMonths(-i).AddDays(-2)), Amount = -9.99m, Description = "STREAMDIENST BERLIN", Category = "subscriptions", CatSource = "user" }); sd.Txns.Add(new Txn { AccountId = eu.Id, Date = Dates.Str(today.AddMonths(-i).AddDays(-1)), Amount = -42.10m - i, Description = "MARKTHALLE BERLIN", Category = "groceries", CatSource = "user" }); }
            Rates.Set(sd, "EUR", "1.0834", Dates.Str(today.AddDays(-23)), today);
            foreach (var n in new[] { "overview", "accounts", "transactions", "insights", "budgets", "subscriptions", "networth", "forecast", "settings" }) { w.Show(n); Snap.Save(w, F("rates-" + n), 1300, n == "transactions" ? 700 : 0); }
            sd.Rates[0].Date = Dates.Str(today.AddDays(-120)); sd.ReceiptsGone.Add(new ReceiptGone { Id = new string('0', 32), Since = Dates.Str(today) });
            w.Show("overview"); Snap.Save(w, F("rates-overview-old"), 1300, 860); w.Show("settings"); Snap.Save(w, F("rates-settings-old-narrow"), 1040, 0); w.Show("accounts"); Snap.Save(w, F("rates-accounts-narrow"), 1040, 0);
            MainWindow.SnapReceipt = null;
            // an empty vault (first run)
            c.V = Vault.Pretend(FinData.NewDefault()); w.Show("overview"); Snap.Save(w, F("overview-empty"), 1300, 820);
            // the dialogs
            Snap.Save(Dialogs.ConfirmWindow("Delete Everyday Checking?", "Its 214 transactions are deleted with it (the daily encrypted backups still have them for 14 days).", "Delete", true, null), F("dialog-delete"), 460, 0);
            Snap.Save(CrashNotice.Make(Path.Combine(dir, "example.txt")), F("crash"), 440, 0);
        }
        static System.Windows.Media.Imaging.BitmapSource DrawnReceipt()
        {
            var p = new System.Windows.Controls.StackPanel { Background = System.Windows.Media.Brushes.White, Width = 300 };
            foreach (var l in new[] { "MADE-UP STORE", "-----------------------", "Coffee machine    79.90", "Filters            6.50", "Beans 1 kg        12.40", "-----------------------", "TOTAL             98.80", "", "Thank you!" })
                p.Children.Add(new System.Windows.Controls.TextBlock { Text = l, FontFamily = new System.Windows.Media.FontFamily("Consolas"), FontSize = 16, Foreground = System.Windows.Media.Brushes.Black, Margin = new Thickness(20, 6, 0, 6) });
            p.Measure(new Size(300, 1000)); p.Arrange(new Rect(p.DesiredSize)); p.UpdateLayout();
            var b = new System.Windows.Media.Imaging.RenderTargetBitmap(300, (int)p.DesiredSize.Height, 96, 96, System.Windows.Media.PixelFormats.Pbgra32); b.Render(p); b.Freeze(); return b;
        }
        public static string SampleCsv(DateTime today)
        {
            var d = today.AddDays(-3);
            Func<int, string> D = n => d.AddDays(-n).ToString("MM/dd/yyyy", System.Globalization.CultureInfo.InvariantCulture);
            return "Date,Description,Amount,Balance\r\n" +
                D(0) + ",GREEN LEAF MARKET #0421,-84.12,2310.55\r\n" + D(1) + ",SQ *CORNER CAFE 0423,-6.40,2394.67\r\n" + D(2) + ",ACME WORKS PAYROLL,2150.00,2401.07\r\n" +
                D(3) + ",\"LUNA PIZZA KITCHEN, DOWNTOWN\",-31.80,-248.93\r\n" + D(4) + ",NETFLIX.COM,-15.49,-217.13\r\n" + D(5) + ",ONLINE TRANSFER TO SAVINGS,-300.00,-201.64\r\n" +
                D(6) + ",SHELL OIL 57441,-44.10,98.36\r\n" + D(7) + ",STEAMGAMES.COM 4259522985,-19.99,142.46\r\n";
        }
        public static string SampleOfx(DateTime today)
        {
            Func<int, string> D = n => today.AddDays(-n).ToString("yyyyMMdd", System.Globalization.CultureInfo.InvariantCulture) + "120000";
            return "OFXHEADER:100\r\nDATA:OFXSGML\r\nVERSION:102\r\n\r\n<OFX><SIGNONMSGSRSV1><SONRS><STATUS><CODE>0<SEVERITY>INFO</STATUS><FI><ORG>Example Bank<FID>9999</FI></SONRS></SIGNONMSGSRSV1>" +
                "<CREDITCARDMSGSRSV1><CCSTMTTRNRS><CCSTMTRS><CURDEF>USD<CCACCTFROM><ACCTID>4000123412340093</CCACCTFROM><BANKTRANLIST>" +
                "<STMTTRN><TRNTYPE>DEBIT<DTPOSTED>" + D(1) + "<TRNAMT>-16.99<FITID>CC-9001<NAME>MICROSOFT*XBOX GAME PASS</STMTTRN>" +
                "<STMTTRN><TRNTYPE>DEBIT<DTPOSTED>" + D(2) + "<TRNAMT>-8.99<FITID>CC-9002<NAME>FORTNITE V-BUCKS</STMTTRN>" +
                "<STMTTRN><TRNTYPE>DEBIT<DTPOSTED>" + D(3) + "<TRNAMT>-62.40<FITID>CC-9003<NAME>GREEN LEAF MARKET #0421</STMTTRN>" +
                "</BANKTRANLIST><LEDGERBAL><BALAMT>-412.77<DTASOF>" + D(0) + "</LEDGERBAL></CCSTMTRS></CCSTMTTRNRS></CREDITCARDMSGSRSV1>" +
                "<BANKMSGSRSV1><STMTTRNRS><STMTRS><CURDEF>USD<BANKACCTFROM><BANKID>000000000<ACCTID>99887766554821<ACCTTYPE>CHECKING</BANKACCTFROM><BANKTRANLIST>" +
                "<STMTTRN><TRNTYPE>CREDIT<DTPOSTED>" + D(2) + "<TRNAMT>2150.00<FITID>BK-77001<NAME>ACME WORKS PAYROLL</STMTTRN>" +
                "</BANKTRANLIST><LEDGERBAL><BALAMT>2310.55<DTASOF>" + D(0) + "</LEDGERBAL></STMTRS></STMTTRNRS></BANKMSGSRSV1></OFX>";
        }
    }

    public partial class MainWindow
    {
        public void SnapKit(string key) { kit = key; Rebuild(); }
        public void SnapClear() { ResetPageState(); newAccount = false; newBill = false; newPay = false; newBudget = false; newRule = false; newTxn = false; showKey = false; BuildPage(); }
        public void SnapLearn(string key, string cat, string name, int others) { learn = new[] { key, cat, name, others.ToString() }; BuildPage(); }
        public void SnapForecast(int days) { fcDays = days; BuildPage(); }
        public void SnapSplit(Txn open, Splits.Undo undo) { openSplits.Clear(); if (open != null) openSplits.Add(open.Id); splitUndo = undo; BuildPage(); }   // 1.5
        public void SnapSplitEditor(Txn t, string[][] rows) { OpenSplitEditor(t); if (rows != null) splitRows = rows.ToList(); BuildPage(); }
        public void SnapCategoryFilter(string cat) { catFilter = cat; BuildPage(); }
        public void SnapReceipts(Txn t, int i, Receipts.Undo u) { receiptUndo = u; if (t == null) receiptTxn = null; else { OpenReceipts(t); ShowReceipt(t.Receipts[i]); } BuildPage(); }   // 1.6
        public void SnapReceiptFilter(Receipts.Undo u) { receiptOnly = true; receiptUndo = u; BuildPage(); }
        public void SnapEditBill(Bill b) { editBill = b; newBill = newPay = false; BuildPage(); }
        public void SnapEdit(string what)
        {
            if (what == "account") editAccount = c.D.Accounts[0];
            if (what == "bill") newBill = true;
            if (what == "key") showKey = true;
            BuildPage();
        }
    }
}
