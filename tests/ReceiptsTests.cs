// Hallow Financials 1.6 unit tests - receipts (Receipts.cs) and your own exchange rates (Rates.cs). Made-up data and drawn pictures only;
// every file is in the temporary test folder (HALLOW_FIN_TESTDIR).
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace HallowFinancials.Tests
{
    public static partial class Run
    {
        static BitmapSource Drawn(int w, int h)   // left half red, right half blue, a little noise so it doesn't compress to nothing
        {
            var px = new byte[w * h * 4]; var rnd = new Random(7);
            for (int y = 0; y < h; y++) for (int x = 0; x < w; x++) { int i = (y * w + x) * 4; px[i] = (byte)(x < w / 2 ? 10 : 220); px[i + 1] = (byte)rnd.Next(12); px[i + 2] = (byte)(x < w / 2 ? 220 : 10); px[i + 3] = 255; }
            return BitmapSource.Create(w, h, 96, 96, PixelFormats.Bgra32, null, px, w * 4);
        }
        static byte[] Enc(BitmapEncoder e, BitmapSource s, BitmapMetadata m = null) { e.Frames.Add(BitmapFrame.Create(s, null, m, null)); using (var o = new MemoryStream()) { e.Save(o); return o.ToArray(); } }
        // a "phone photo": a place, a camera, a time, and lying on its side (orientation 6)
        static byte[] PhonePhoto(int w, int h)
        {
            var m = new BitmapMetadata("jpg"); m.SetQuery("/app1/ifd/{ushort=271}", "MADEUPCAMERA"); m.SetQuery("/app1/ifd/{ushort=274}", (ushort)6);
            m.SetQuery("/app1/ifd/gps/{ushort=1}", "N"); m.SetQuery("/app1/ifd/gps/{ushort=29}", "2026:03:10"); m.SetQuery("/app1/ifd/exif/{ushort=36867}", "2026:03:10 12:34:56");
            return Enc(new JpegBitmapEncoder { QualityLevel = 90 }, Drawn(w, h), m);
        }
        static byte[] Pdf(string text) { return Encoding.ASCII.GetBytes("%PDF-1.4\n% made up\n1 0 obj << /Author (Madeup) >> endobj\n" + text + "\n%%EOF"); }
        static string Text(byte[] b) { return Encoding.ASCII.GetString(b); }
        static bool Says(Action a, string part) { try { a(); return false; } catch (VaultException e) { return e.Message.Contains(part); } }
        static ReceiptRef Put(Vault v, Txn t, byte[] file, string name)
        {
            using (var s = new Receipts.Store(v)) { var p = Receipts.Prepare(file, name); var r = Receipts.NewRef(p, T0); s.Write(r, p.Bytes); Receipts.Attach(t, r); return r; }
        }

        static void ReceiptTests()
        {
            // ---- what's kept of a file
            var photo = PhonePhoto(3000, 1500); var ph = Receipts.Prepare(photo, "IMG_0001.JPG"); var shown = Receipts.Show(ph.Bytes);
            Check("the made-up photo really has a place, camera and time in it", Text(photo).Contains("MADEUPCAMERA") && Text(photo).Contains("2026:03:10"));
            Check("a photo is kept without them", !Text(ph.Bytes).Contains("MADEUPCAMERA") && !Text(ph.Bytes).Contains("2026:03:10") && !Text(ph.Bytes).Contains("Exif") && ph.What.Contains("location"));
            Check("... scaled to 2400 on the long side, and upright", shown.PixelWidth == 1200 && shown.PixelHeight == 2400 && ph.What.Contains("scaled down") && ph.Kind == "jpg" && ph.Name == "IMG_0001.jpg", shown.PixelWidth + "x" + shown.PixelHeight);
            var one = new byte[4]; shown.CopyPixels(new System.Windows.Int32Rect(600, 100, 1, 1), one, 4, 0);
            Check("... turned the right way (its left side is now the top)", one[2] > 180 && one[0] < 60, one[2] + "," + one[0]);
            var png = Receipts.Prepare(Enc(new PngBitmapEncoder(), Drawn(300, 200)), "till slip.png"); var ps = Receipts.Show(png.Bytes);
            Check("a small PNG stays a PNG of the same size", png.Kind == "png" && png.Name == "till slip.png" && ps.PixelWidth == 300 && ps.PixelHeight == 200 && !png.What.Contains("scaled"));
            var pdf = Pdf("hello"); var pp = Receipts.Prepare(pdf, "bill.pdf");
            Check("a PDF is kept byte for byte (and says so)", pp.Kind == "pdf" && pp.Bytes.SequenceEqual(pdf) && pp.What.Contains("exactly"));
            Check("it goes by what's in the file, not the name", Receipts.Prepare(pdf, "photo.jpg").Name == "photo.pdf");
            Check("wrong input: a text file called .jpg, an empty file and nothing are refused", Says(() => Receipts.Prepare(A("just some text, no picture"), "x.jpg"), "isn't a picture") && Says(() => Receipts.Prepare(new byte[0], "x.png"), "isn't a picture") && Says(() => Receipts.Prepare(null, null), "isn't a picture"));
            Check("wrong input: a picture that's only its first bytes is refused in words", Says(() => Receipts.Prepare(photo.Take(40).ToArray(), "cut.jpg"), "damaged"));
            Check("wrong input: something calling itself WebP that isn't", Says(() => Receipts.Prepare(A("RIFF1234WEBPVP8 garbage garbage"), "x.webp"), "WebP"));
            var big = new byte[Receipts.MaxFile + 1]; Buffer.BlockCopy(pdf, 0, big, 0, pdf.Length);
            Check("a PDF over the cap is refused, one at the cap isn't", Says(() => Receipts.Prepare(big, "big.pdf"), "at most 10 MB") && Receipts.Prepare(big.Take(Receipts.MaxFile).ToArray(), "big.pdf").Kind == "pdf");
            Check("caps: 20 on a transaction, 500 MB in all", Receipts.NoRoom(0, 19, 5) == null && Receipts.NoRoom(0, 20, 5) != null && Receipts.NoRoom(Receipts.MaxTotal - 5, 0, 5) == null && Receipts.NoRoom(Receipts.MaxTotal - 5, 0, 6) != null);
            Check("odd names are made harmless", Receipts.Prepare(pdf, "a:b*c?.pdf").Name.IndexOfAny(Path.GetInvalidFileNameChars()) < 0 && Receipts.Prepare(pdf, "").Name == "receipt.pdf" && Receipts.Prepare(pdf, "..pdf").Name == "receipt.pdf");

            // ---- beside the vault
            var root = Path.Combine(TestDir, "rc"); Directory.CreateDirectory(root); var path = Path.Combine(root, "test.hfvault"); byte[] sk;
            var v = Vault.Create(path, A("made-up password one"), out sk); var d = v.Data;
            var chk = new Account { Name = "Chk", StartDate = "2026-01-01" }; d.Accounts.Add(chk);
            var t1 = T(d, chk, "2026-03-10", -89.90m, "COFFEE MACHINE SHOP"); var t2 = T(d, chk, "2026-03-11", -12m, "PARKING"); v.Save(); long before = new FileInfo(path).Length;
            var r1 = Put(v, t1, photo, "machine.jpg"); var r2 = Put(v, t1, Pdf("warranty text"), "warranty.pdf"); var r3 = Put(v, t2, Pdf("parking"), "parking.pdf"); v.Save();
            var dir = Receipts.Dir(path, v.VaultId); var files = Directory.GetFiles(dir);
            Check("three encrypted files beside the vault, with names that say nothing", files.Length == 3 && files.All(f => System.Text.RegularExpressions.Regex.IsMatch(Path.GetFileName(f), "^[0-9a-f]{32}\\.hfr$")) && dir.StartsWith(root));
            Check("nothing of a receipt is readable in its file", files.All(f => { var x = Text(File.ReadAllBytes(f)); return !x.Contains("%PDF") && !x.Contains("warranty") && !x.Contains("JFIF"); }));
            Check("the vault stays small: it only holds a note about each", new FileInfo(path).Length - before < 2000 && File.ReadAllBytes(files[0]).Length > 0, (new FileInfo(path).Length - before).ToString());
            v.ChangePassword(A("made-up password two")); v.Dispose(); v = Vault.Open(path, A("made-up password two"), sk); d = v.Data; t1 = d.Txns[0]; t2 = d.Txns[1]; r1 = t1.Receipts[0]; r2 = t1.Receipts[1]; r3 = t2.Receipts[0];
            using (var s = new Receipts.Store(v))
            {
                Check("after a password change and reopening every receipt still reads", s.Read(r1).SequenceEqual(ph.Bytes) && s.Read(r2).SequenceEqual(Pdf("warranty text")) && s.Good(r3));
                var f2 = Path.Combine(dir, r2.Id + ".hfr"); var good = File.ReadAllBytes(f2);
                bool all = true; foreach (var i in new[] { 0, 9, 12, 30, 60, good.Length - 1 }) { var x = (byte[])good.Clone(); x[i] ^= 1; File.WriteAllBytes(f2, x); if (s.Good(r2)) all = false; }
                Check("a changed byte anywhere is noticed", all);
                File.WriteAllBytes(f2, good.Take(20).ToArray()); Check("a cut-off file is damaged, in words", Says(() => s.Read(r2), "damaged"));
                File.Copy(Path.Combine(dir, r3.Id + ".hfr"), f2, true); Check("another receipt's file under its name isn't taken for it", !s.Good(r2));
                File.WriteAllBytes(f2, good); Check("a receipt that isn't the one the vault noted (its fingerprint differs) is refused", Says(() => s.Read(new ReceiptRef { Id = r2.Id, Sha = Receipts.Sha(A("another")) }), "isn't the one"));
                using (var hold = new FileStream(f2, FileMode.Open, FileAccess.ReadWrite, FileShare.None)) { var free = new System.Threading.Thread(() => { System.Threading.Thread.Sleep(120); hold.Dispose(); }); free.Start(); var ok = s.Good(r2); free.Join(); Check("a file another program holds for a moment is waited for", ok); }
                File.Delete(f2); Check("a missing file is missing, in words", Says(() => s.Read(r2), "missing"));
                using (var again = Vault.Open(path, A("made-up password two"), sk)) Check("the vault opens all the same, with its notes", again.Data.Txns[0].Receipts.Count == 2 && again.Data.Txns.Count == 2);
                File.WriteAllBytes(f2, good);
                Check("an entry with a made-up path as its id reads nothing", Says(() => s.Read(new ReceiptRef { Id = "..\\..\\test" }), "damaged"));
            }
            byte[] sk2; using (var ov = Vault.Create(Path.Combine(root, "other.hfvault"), A("x made-up pw"), out sk2)) using (var os = new Receipts.Store(ov, dir)) Check("another vault's key can't read them", !os.Good(r1));

            // ---- cleaning up, Undo, and a crash in the middle
            var day = T0; Func<ReceiptRef, bool> There = r => File.Exists(Path.Combine(dir, r.Id + ".hfr"));
            File.WriteAllText(Path.Combine(dir, "notes.txt"), "not ours"); var otherDir = Path.Combine(root, "receipts", "0123456789abcdef"); Directory.CreateDirectory(otherDir); var foreign = Path.Combine(otherDir, new string('a', 32) + ".hfr"); File.WriteAllText(foreign, "another vault's");
            Check("nothing to clean: nothing changes", !Receipts.Sweep(d, dir, day) && d.ReceiptsGone.Count == 0);
            var u = Receipts.Remove(t1, r1); Receipts.Sweep(d, dir, day);
            Check("a removed receipt's file stays for now, noted", There(r1) && d.ReceiptsGone.Count == 1 && t1.Receipts.Count == 1);
            Check("Undo puts it back in its place; the note goes", Receipts.Restore(d, u) && t1.Receipts[0] == r1 && Receipts.Sweep(d, dir, day.AddDays(20)) && d.ReceiptsGone.Count == 0 && There(r1));
            Receipts.Remove(t1, r1); Receipts.Sweep(d, dir, day); Receipts.Sweep(d, dir, day.AddDays(14)); var still = There(r1); Receipts.Sweep(d, dir, day.AddDays(15));
            Check("it's deleted 15 days later, not before - no orphan left", still && !There(r1) && d.ReceiptsGone.Count == 0);
            d.Txns.Remove(t2); var ub = new Receipts.Undo { Txn = t2, Ref = r3 }; Check("Undo on a transaction that's gone does nothing", !Receipts.Restore(d, ub));
            Receipts.Sweep(d, dir, day); Check("a removed transaction's receipt is cleaned up the same way", There(r3) && d.ReceiptsGone.Any(g => g.Id == r3.Id));
            Receipts.Sweep(d, dir, day, true); Check("\"Delete them now\" deletes only what nothing refers to", !There(r3) && There(r2));
            Check("files with other names and other vaults' folders are never touched", File.Exists(Path.Combine(dir, "notes.txt")) && File.Exists(foreign));
            d.ReceiptsGone.Add(new ReceiptGone { Id = r2.Id, Since = "2026-01-01" }); Receipts.Sweep(d, dir, day); Check("a receipt in use is never deleted, whatever an old note says", There(r2) && d.ReceiptsGone.Count == 0);
            v.Save();
            foreach (var at in new[] { "before write", "written" })
            {
                Receipts.TestCrash = w => { if (w == at) throw new InvalidOperationException("crash"); };
                bool crashed; try { crashed = Throws(() => Put(v, t1, Pdf("crash " + at), "c.pdf")); } finally { Receipts.TestCrash = null; }
                using (var again = Vault.Open(path, A("made-up password two"), sk))   // the next start
                {
                    int loose = Directory.GetFiles(dir, "*.hfr").Length - 1;
                    Check("a crash (" + at + "): the vault opens as it was, " + (at == "written" ? "one file nothing refers to" : "no file"), crashed && again.Data.Txns[0].Receipts.Count == 1 && loose == (at == "written" ? 1 : 0), loose.ToString());
                    Receipts.Sweep(again.Data, dir, day); Receipts.Sweep(again.Data, dir, day.AddDays(15)); Check("... and it's cleaned up by itself", Directory.GetFiles(dir, "*.hfr").Length == 1 && There(r2));
                }
            }
            var tmp = Path.Combine(dir, new string('b', 32) + ".hfr.tmp"); File.WriteAllText(tmp, "half"); Receipts.Sweep(d, dir, day); var fresh = File.Exists(tmp); File.SetLastWriteTimeUtc(tmp, DateTime.UtcNow.AddDays(-2)); Receipts.Sweep(d, dir, day);
            Check("a half-written file is removed a day later (not one being written now)", fresh && !File.Exists(tmp));

            // ---- the encrypted backup
            var r4 = Put(v, t1, photo, "again.jpg"); v.Save(); var bk = Path.Combine(root, "all.hfbackup"); int left, miss;
            using (var s = new Receipts.Store(v)) Receipts.WriteBackup(bk, A("backup password"), d.Clone(), s, out left);
            Check("the backup has the receipts in it, unreadable without its password", left == 0 && new FileInfo(bk).Length > r4.Size && !Text(File.ReadAllBytes(bk)).Contains("%PDF") && !File.Exists(bk + ".tmp"), "left out " + left + ", " + new FileInfo(bk).Length + " > " + r4.Size + ", tmp " + File.Exists(bk + ".tmp"));
            byte[] sk3; var nv = Vault.Create(Path.Combine(root, "newpc.hfvault"), A("new pc password"), out sk3);
            using (var s = new Receipts.Store(nv))
            {
                var got = Receipts.ReadBackup(bk, A("backup password"), s, out miss);
                Check("restored on another PC: every receipt is there, under that vault's own key", miss == 0 && got.Txns[0].Receipts.Count == 2 && s.Read(got.Txns[0].Receipts[0]).SequenceEqual(Pdf("warranty text")) && s.Read(got.Txns[0].Receipts[1]).SequenceEqual(ph.Bytes));
                Check("wrong password: nothing", Throws(() => Receipts.ReadBackup(bk, A("nope"), s, out miss)));
                var cut = Path.Combine(root, "cut.hfbackup"); File.WriteAllBytes(cut, File.ReadAllBytes(bk).Take((int)new FileInfo(bk).Length - 500).ToArray());
                foreach (var f in Directory.GetFiles(s.Folder)) File.Delete(f);
                var part = Receipts.ReadBackup(cut, A("backup password"), s, out miss); Check("a cut-short backup still gives the money data and the whole receipts, and counts the missing one", part.Txns.Count == 1 && miss == 1 && s.Good(part.Txns[0].Receipts[0]));
                File.WriteAllBytes(cut, File.ReadAllBytes(bk).Take(300).ToArray()); Check("cut in the vault part: refused", Throws(() => Receipts.ReadBackup(cut, A("backup password"), s, out miss)));
                var old = Path.Combine(root, "old.hfbackup"); Vault.WriteExport(old, A("old one"), HouseData()); Check("a backup from before 1.6 still restores", Receipts.ReadBackup(old, A("old one"), s, out miss).Txns.Count > 0 && miss == 0);
                var plainB = Path.Combine(root, "none.hfbackup"); Receipts.WriteBackup(plainB, A("p"), HouseData(), s, out left); Check("without receipts the backup is the old format (older versions can restore it)", BitConverter.ToUInt16(File.ReadAllBytes(plainB), 8) == 1 && Vault.ReadExport(plainB, A("p")).Txns.Count > 0);
            }
            nv.Dispose();
            var f4 = Path.Combine(dir, r4.Id + ".hfr"); var keep4 = File.ReadAllBytes(f4); File.Delete(f4);
            using (var s = new Receipts.Store(v)) { Receipts.WriteBackup(bk, A("backup password"), d.Clone(), s, out left); Receipts.ReadBackup(bk, A("backup password"), s, out miss); }
            Check("a missing receipt is left out of a backup and counted, both ways", left == 1 && miss == 1); File.WriteAllBytes(f4, keep4);

            // ---- the off-PC backup and going back to one of its copies
            var off = Path.Combine(root, "usb"); var b1 = Offsite.BackUp(path, off, 3, day); var od = Receipts.BackupDir(off, v.VaultId);
            Check("the off-PC backup brings the receipt files along, as they are", b1.Ok && b1.Receipts == 2 && Directory.GetFiles(od).Length == 2 && File.ReadAllBytes(Path.Combine(od, r4.Id + ".hfr")).SequenceEqual(keep4), b1.Error);
            var b2 = Offsite.BackUp(path, off, 3, day.AddDays(1)); Check("the next one copies only new ones", b2.Ok && b2.Receipts == 0);
            File.Delete(f4); File.WriteAllText(Path.Combine(dir, r2.Id + ".hfr"), "damaged");
            using (var s = new Receipts.Store(v)) Check("restoring a copy brings back missing and damaged receipts", Receipts.BringBack(d, s, off) == 0 && s.Good(r2) && s.Good(r4));
            File.Delete(f4); File.Delete(Path.Combine(od, r4.Id + ".hfr"));
            using (var s = new Receipts.Store(v)) Check("... and counts the ones that aren't there either", Receipts.BringBack(d, s, off) == 1 && s.Good(r2));
            Directory.Delete(od, true); File.WriteAllText(od, "in the way"); var b3 = Offsite.BackUp(path, off, 3, day.AddDays(2)); Check("receipts that can't be copied: the backup says so instead of \"done\"", !b3.Ok && b3.Error.Contains("receipt"), b3.Error);
            var older = FinData.NewDefault(); Check("a vault without receipts stores nothing new", older.Clone().Txns.Count == 0 && t2.Receipts != null && new Txn().Receipts == null);
            v.Dispose();
        }
        static FinData HouseData() { return FakeHousehold.Make(T0); }

        // ================= 1.6: your own exchange rates
        static void RateTests()
        {
            decimal x; string e;
            Check("rates as typed: a point or a comma", Rates.TryParse("1.0834", out x, out e) && x == 1.0834m && Rates.TryParse(" 1,0834 ", out x, out e) && x == 1.0834m && Rates.TryParse("0.0067", out x, out e) && x == 0.0067m);
            foreach (var bad in new[] { "", "0", "-1.1", "abc", "1.2.3", "1,234.5", "1,2,3", "1e3", "2000000", "0.0000001", "$1.08" }) Check("wrong input: the rate \"" + bad + "\" is refused in words", !Rates.TryParse(bad, out x, out e) && !string.IsNullOrEmpty(e) && x == 0);
            var today = new DateTime(2026, 6, 15); var d = FinData.NewDefault();
            var usd = new Account { Name = "Chk", StartBalance = 1000m, StartDate = "2026-01-01" }; var eur = new Account { Name = "Euro", Currency = "EUR", StartBalance = 200m, StartDate = "2026-01-01" }; var gbp = new Account { Name = "Pound", Currency = "GBP", StartBalance = 50m, StartDate = "2026-01-01" };
            d.Accounts.Add(usd); d.Accounts.Add(eur); d.Accounts.Add(gbp);
            T(d, usd, "2026-05-10", -100m, "GREEN LEAF MARKET").Category = "groceries";
            var e1 = T(d, eur, "2026-05-11", -10.05m, "MARKT BERLIN"); e1.Category = "groceries"; var e2 = T(d, eur, "2026-05-12", 500m, "EURO JOB"); e2.Category = "income";
            var sp = T(d, eur, "2026-05-13", -30.01m, "KAUFHAUS"); Splits.Set(d, sp, new List<SplitPart> { P("groceries", -10.01m), P("shopping", -20m) });
            var json0 = PhoneCopy.Json(PhoneCopy.Payload(d, today, today));
            var w0 = NetWorth.Series(d, today, 2).Last(); decimal s0 = Spending.Total(d, "2026-05"), i0 = Spending.IncomeTotal(d, "2026-05");
            Check("no rate: only the home currency counts, exactly as before", w0.Assets == 900m && w0.Debts == 0m && s0 == 100m && i0 == 0m && NetWorth.Others(d).Count == 2 && Rates.Note(d) == null && Forecast.Cash(d, today) == 900m);
            Check("no rate: the phone copy has none of the new keys", !json0.Contains("\"rates\"") && !json0.Contains("\"conv\"") && !json0.Contains("\"h\"") && !json0.Contains("\"netWorthConv\"") && !json0.Contains("\"rc\""));
            Check("wrong input: a bad currency, home itself, a bad date and a date to come are refused", Rates.Set(d, "EURO", "1.1", "2026-06-01", today) != null && Rates.Set(d, "usd", "1.1", "2026-06-01", today) != null && Rates.Set(d, "EUR", "1.1", "June", today) != null && Rates.Set(d, "EUR", "1.1", "2026-06-16", today) != null && d.Rates.Count == 0);
            Check("setting one", Rates.Set(d, "eur", "1.0834", "2026-06-01", today) == null && d.Rates.Count == 1 && Rates.For(d, "EUR").Rate == 1.0834m && Rates.For(d, "GBP") == null && Rates.For(d, "USD") == null);
            // 659.94 EUR x 1.0834 = 714.978996
            var w1 = NetWorth.Series(d, today, 2).Last();
            Check("net worth: the euro account converted, the pound one still listed", w1.Assets == 900m + 714.98m && NetWorth.Others(d).Single() == gbp && Rates.Converted(d).Single() == eur, w1.Assets.ToString());
            Check("... home-currency only when asked (older phones)", NetWorth.Series(d, today, 2, false).Last().Assets == 900m);
            var by = Spending.ByCategory(d, "2026-05");   // 10.05 -> 10.88817, 10.01 -> 10.844834, 20 -> 21.668
            Check("spending: each amount (and split part) converted and rounded once; the total is the sum of the categories", by["groceries"] == 100m + 10.89m + 10.84m && by["shopping"] == 21.67m && Spending.Total(d, "2026-05") == by.Values.Sum() && Spending.IncomeTotal(d, "2026-05") == 541.70m, by["groceries"] + " " + by["shopping"]);
            Check("budgets count it too", Budgets.Spent(d, "groceries", "2026-05") == 121.73m);
            Check("the amounts themselves never change", e1.Amount == -10.05m && sp.Amount == -30.01m && sp.Splits[0].Amount == -10.01m && Balances.Now(d, eur) == 659.94m && !e1.Original.HasValue);
            var view = Spending.Countable(d).First(t => t.Id == e1.Id); Check("a converted copy says what the real amount was", view != e1 && view.Amount == -10.89m && view.Original == -10.05m && view.OriginalCurrency == "EUR");
            var csv = Export.Csv(d); Check("the CSV keeps the real amounts and their currency", csv.Contains("-10.05") && csv.Contains("EUR") && !csv.Contains("10.89"));
            Check("the forecast starts from the converted cash", Forecast.Cash(d, today) == 1614.98m && Forecast.Run(d, today, 30).Start == 1614.98m);
            var bill = new Bill { Name = "Euro rent", Amount = 100m, Currency = "EUR", NextDue = "2026-06-20", Repeat = "monthly" }; d.Bills.Add(bill); var pound = new Bill { Name = "Pound club", Amount = 10m, Currency = "GBP", NextDue = "2026-06-21", Repeat = "monthly" };
            Check("a bill in euros counts converted, one without a rate as typed (as before)", Rates.BillAmount(d, bill) == 108.34m && Rates.IsConverted(d, bill) && Rates.BillAmount(d, pound) == 10m && !Rates.IsConverted(d, pound) && Forecast.Run(d, today, 30).Events.Any(v => v.Amount == -108.34m && v.Converted));
            for (int m = 1; m <= 5; m++) T(d, eur, "2026-0" + m + "-03", -9.99m, "STREAMDIENST").Category = "subscriptions";
            var sub = Recurring.Find(d, new DateTime(2026, 5, 20)).FirstOrDefault(f => f.Name.ToLowerInvariant().Contains("streamdienst"));
            Check("a subscription paid in euros: converted, and knows what's really charged", sub != null && sub.Amount == 10.82m && sub.Original == 9.99m && sub.OriginalCurrency == "EUR", sub == null ? "not found" : sub.Amount.ToString());
            Check("the note names the rate and its date", Rates.Note(d).Contains("1 EUR = 1.0834 USD") && Rates.Note(d).Contains(Dates.Nice("2026-06-01")), Rates.Note(d));
            Check("the hint comes after 90 days, not on the 90th", Rates.OldNote(d, new DateTime(2026, 8, 30)) == null && Rates.OldNote(d, new DateTime(2026, 8, 31)).Contains("91 days"));
            var copy = d.Clone(); Check("rates survive a save", copy.Rates.Count == 1 && copy.Rates[0].Rate == 1.0834m && copy.Rates[0].Date == "2026-06-01");
            // the phone copy
            Receipts.Attach(sp, new ReceiptRef { Id = new string('c', 32), Name = "secret name.pdf", Kind = "pdf", Size = 5 }); Receipts.Attach(sp, new ReceiptRef { Id = new string('d', 32), Name = "b.pdf", Kind = "pdf", Size = 5 });
            var js = PhoneCopy.Json(PhoneCopy.Payload(d, today, today)); var j = J(js); var ts = L(j["txns"]); var parts = ts.Where(t => (string)t["desc"] == "KAUFHAUS").ToList();
            Check("phone copy: converted amounts beside the real ones; \"s\" stays false so an older phone adds nothing twice", parts.Count == 2 && parts.All(t => t["s"].Equals(false) && t["hs"].Equals(true)) && parts.Any(t => Convert.ToDecimal(t["h"]) == -10.84m && Convert.ToDecimal(t["amt"]) == -10.01m));
            Check("phone copy: how many receipts, never their names or ids", parts.All(t => t["rc"].Equals(2)) && !js.Contains("secret name") && !js.Contains(new string('c', 32)));
            Check("phone copy: rates, the account's converted balance, both net worths", Convert.ToDecimal(L(j["rates"]).Single()["rate"]) == 1.0834m && L(j["accounts"]).Count(a => a.ContainsKey("conv")) == 1 && L(j["netWorth"]).Count == L(j["netWorthConv"]).Count && Convert.ToDecimal(L(j["netWorth"]).Last()["assets"]) == 900m);
            d.HomeCurrency = "GBP"; Check("another home currency: the typed rate no longer counts", Rates.For(d, "EUR") == null && Rates.For(d, "USD") == null && Rates.Note(d) == null); d.HomeCurrency = "USD";
            Check("removing it: as if it had never been there", Rates.Remove(d, "EUR") && Spending.Total(d, "2026-05") == s0 && NetWorth.Series(d, today, 2).Last().Assets == w0.Assets);
        }
    }
}
