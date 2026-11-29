// Hallow Financials - "--snap <folder>": every page rendered off-screen with the made-up household (FakeHousehold - never real data,
// never the real vault), in dark and in light ("-light"). Nothing is saved, nothing is sent, no window is shown.
using System;
using System.IO;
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
            MainWindow.SnapPhoneFolder = null;
            // an empty vault (first run)
            c.V = Vault.Pretend(FinData.NewDefault()); w.Show("overview"); Snap.Save(w, F("overview-empty"), 1300, 820);
            // the dialogs
            Snap.Save(Dialogs.ConfirmWindow("Delete Everyday Checking?", "Its 214 transactions are deleted with it (the daily encrypted backups still have them for 14 days).", "Delete", true, null), F("dialog-delete"), 460, 0);
            Snap.Save(CrashNotice.Make(Path.Combine(dir, "example.txt")), F("crash"), 440, 0);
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
        public void SnapClear() { ResetPageState(); newAccount = false; newBill = false; newBudget = false; newRule = false; newTxn = false; showKey = false; BuildPage(); }
        public void SnapLearn(string key, string cat, string name, int others) { learn = new[] { key, cat, name, others.ToString() }; BuildPage(); }
        public void SnapForecast(int days) { fcDays = days; BuildPage(); }
        public void SnapEdit(string what)
        {
            if (what == "account") editAccount = c.D.Accounts[0];
            if (what == "bill") newBill = true;
            if (what == "key") showKey = true;
            BuildPage();
        }
    }
}
