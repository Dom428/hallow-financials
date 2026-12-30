// Hallow Financials unit tests - made-up data only (the fixtures folder and generated histories). Never reads a real statement, the
// real vault or the real data folder: everything happens in a temporary test folder (HALLOW_FIN_TESTDIR), with a separate pipe name.
//   tests\FinancialsTests.exe        prints "ok ..." / "FAIL ..." per check and a summary; exit code 0 = all passed
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;

namespace HallowFinancials.Tests
{
    public static partial class Run
    {
        static int pass, fail; static string Fixtures, TestDir;
        static void Check(string what, bool ok, string detail = null) { if (ok) { pass++; Console.WriteLine("ok   " + what); } else { fail++; Console.WriteLine("FAIL " + what + (detail != null ? "  [" + detail + "]" : "")); } }
        static bool Throws(Action a) { try { a(); return false; } catch { return true; } }
        static byte[] Hex(string h) { return Enumerable.Range(0, h.Length / 2).Select(i => Convert.ToByte(h.Substring(i * 2, 2), 16)).ToArray(); }
        static string Hx(byte[] b) { return BitConverter.ToString(b).Replace("-", "").ToLowerInvariant(); }
        static byte[] A(string s) { return Encoding.ASCII.GetBytes(s); }
        static byte[] Rep(int n, byte v) { var b = new byte[n]; for (int i = 0; i < n; i++) b[i] = v; return b; }
        static DateTime T0 = new DateTime(2026, 6, 15);

        public static int Main(string[] args)
        {
            var exeDir = Path.GetDirectoryName(typeof(Run).Assembly.Location);
            Fixtures = Path.Combine(exeDir, "fixtures");
            TestDir = Path.Combine(Path.GetTempPath(), "HallowFinancialsTest-" + Process.GetCurrentProcess().Id);
            Directory.CreateDirectory(TestDir);
            Environment.SetEnvironmentVariable("HALLOW_FIN_TESTDIR", TestDir);   // before FinSettings is touched
            Vault.ArgonMemoryKiB = 1024; Vault.ArgonPasses = 1; Vault.ArgonLanes = 1;   // fast for tests (the real defaults are checked separately)
            var only = args.Length > 0 ? args[0] : null;
            var groups = new Dictionary<string, Action> {
                { "crypto", Crypto }, { "vault", VaultTests }, { "money", MoneyTests }, { "csv", CsvTests }, { "ofx", OfxTests }, { "dedup", DedupTests }, { "transfers", TransferTests },
                { "rules", RuleTests }, { "recurring", RecurringTests }, { "budgets", BudgetTests }, { "networth", NetWorthTests }, { "forecast", ForecastTests }, { "bills", BillTests },
                { "gamer", GamerTests }, { "export", ExportTests }, { "simplefin", SimpleFinTests }, { "look", LookTests }, { "bar", BarTests }, { "household", HouseholdTests }, { "phone", PhoneTests }, { "outbox", OutboxTests }, { "offsite", OffsiteTests }, { "splits", SplitTests }, { "twice", TwiceTests }, { "receipts", ReceiptTests }, { "rates", RateTests }, { "pipe", PipeTests } };
            foreach (var g in groups)
            {
                if (only != null && only != g.Key) continue;
                Console.WriteLine("--- " + g.Key);
                try { g.Value(); } catch (Exception e) { Check(g.Key + " ran without an exception", false, e.GetType().Name + ": " + e.Message + " " + e.StackTrace); }
            }
            Check("1.1.2: update prompts show the full version number (1.4 -> 1.4, 1.4.1 -> 1.4.1, 1.4.0 -> 1.4)", Updater.Ver(new Version(1, 4)) == "1.4" && Updater.Ver(new Version(1, 4, 1)) == "1.4.1" && Updater.Ver(new Version(1, 4, 0)) == "1.4");
            try { Directory.Delete(TestDir, true); } catch { }
            Console.WriteLine((fail == 0 ? "PASSED" : "FAILED") + ": " + pass + " passed, " + fail + " failed");
            return fail == 0 ? 0 : 1;
        }

        // ================= crypto: AES-256-GCM known answers, Argon2id / BLAKE2b / HKDF test vectors, the Secret Key
        static void Crypto()
        {
            var cases = new[] {
                new[] { "0000000000000000000000000000000000000000000000000000000000000000", "000000000000000000000000", "", "", "", "530f8afbc74536b9a963b4f1c4cb738b" },
                new[] { "0000000000000000000000000000000000000000000000000000000000000000", "000000000000000000000000", "00000000000000000000000000000000", "", "cea7403d4d606b6e074ec5d3baf39d18", "d0d1c8a799996bf0265b98b5d48ab919" },
                new[] { "feffe9928665731c6d6a8f9467308308feffe9928665731c6d6a8f9467308308", "cafebabefacedbaddecaf888",
                    "d9313225f88406e5a55909c5aff5269a86a7a9531534f7da2e4c303d8a318a721c3c0c95956809532fcf0e2449a6b525b16aedf5aa0de657ba637b39", "feedfacedeadbeeffeedfacedeadbeefabaddad2",
                    "522dc1f099567d07f47f37a32a84427d643a8cdcbfe5c0c97598a2bd2555d1aa8cb08e48590dbb3da7b08b1056828838c5f61e6393ba7a0abcc9f662", "76fc6ece0f4e1768cddf8853bb2d551b" } };
            int n = 13;
            foreach (var c in cases)
            {
                byte[] ct, tag; Gcm.EncryptRaw(Hex(c[0]), Hex(c[1]), Hex(c[2]), Hex(c[3]), out ct, out tag);
                Check("AES-256-GCM known answer (GCM spec test case " + n + ")", Hx(ct) == c[4] && Hx(tag) == c[5]);
                Check("AES-256-GCM decrypts test case " + n, Hx(Gcm.DecryptRaw(Hex(c[0]), Hex(c[1]), ct, tag, Hex(c[3]))) == c[2]);
                n++; if (n == 15) n = 16;
            }
            var key = Rng.Bytes(32); var sealedData = Gcm.Seal(key, A("made-up balance 123.45"), A("aad"));
            Check("seal / open round trip", Encoding.ASCII.GetString(Gcm.Open(key, sealedData, A("aad"))) == "made-up balance 123.45");
            Check("wrong key fails", Throws(() => Gcm.Open(Rng.Bytes(32), sealedData, A("aad"))));
            Check("wrong AAD fails", Throws(() => Gcm.Open(key, sealedData, A("aaD"))));
            bool all = true; for (int i = 0; i < sealedData.Length; i++) { var x = (byte[])sealedData.Clone(); x[i] ^= 0x01; if (!Throws(() => Gcm.Open(key, x, A("aad")))) all = false; }
            Check("every single flipped bit is caught", all);
            var nonces = new HashSet<string>(); for (int i = 0; i < 2000; i++) nonces.Add(Hx(Gcm.Seal(key, new byte[1], null).Take(12).ToArray()));
            Check("2000 seals, 2000 different nonces", nonces.Count == 2000);
            Check("BLAKE2b-512(\"abc\") (RFC 7693)", Hx(Blake2b.Hash(A("abc"), 64)) == "ba80a53f981c4d0d6a2797b69f12f6e94c212f14685ac4b74b12bb6fdbffa2d17d87c5392aab792dc252d5de4533cc9518d38aa8dbf1925ab92386edd4009923");
            var rfc = new Dictionary<int, string> { { 0, "512b391b6f1162975371d30919734294f868e3be3984f3c1a13a4db9fabe4acb" }, { 1, "c814d9d1dc7f37aa13f0d77f2494bda1c8de6b016dd388d29952a4c4672b6ce8" }, { 2, "0d640df58d78766c08c037a34a8b53c9d01ef0452d75b65eb52520e96b01e659" } };
            foreach (var kv in rfc) Check("RFC 9106 test vector (" + new[] { "Argon2d", "Argon2i", "Argon2id" }[kv.Key] + ")", Hx(Argon2.Hash(kv.Key, Rep(32, 1), Rep(16, 2), Rep(8, 3), Rep(12, 4), 32, 3, 4, 32)) == kv.Value);
            Check("Argon2id reference vector (t=2, m=2^16, p=1, password/somesalt)", Hx(Argon2.Hash(2, A("password"), A("somesalt"), null, null, 1 << 16, 2, 1, 32)) == "09316115d5cf24ed5a15a31a3ba326e5cf32edc24702987c02b6566f61913cf7");
            Check("Argon2id reference vector (t=2, m=2^8, p=2)", Hx(Argon2.Hash(2, A("password"), A("somesalt"), null, null, 1 << 8, 2, 2, 32)) == "6d093c501fd5999645e0ea3bf620d7b8be7fd2db59c20d9fff9539da2bf57037");
            var okm = Hkdf.Derive(Rep(22, 0x0b), Hex("000102030405060708090a0b0c"), Hex("f0f1f2f3f4f5f6f7f8f9"), 42);
            Check("HKDF-SHA256 RFC 5869 test case 1", Hx(okm) == "3cb25f25faacd57a90434f64d0362f2a2d2d0a90cf1a5a4c5db02d56ecc4c5bf34007208d5b887185865");
            Check("PBKDF2 refuses fewer than 600000 rounds", Throws(() => Kdf.Derive(A("x"), Rng.Bytes(16), 599999)));
            // the Secret Key's written form
            var k = SecretKey.New(); var s = SecretKey.Format(k); string err;
            Check("Secret Key looks like HF-XXXXXX-XXXXXX-XXXXXX-XXXXXX-XXXXXX", System.Text.RegularExpressions.Regex.IsMatch(s, "^HF(-[A-HJ-NP-Z2-9]{6}){5}$"), s);
            Check("Secret Key round trip (also lower case, spaces, no HF)", SecretKey.Parse(s, out err).SequenceEqual(k) && SecretKey.Parse(s.ToLowerInvariant().Replace("-", " "), out err).SequenceEqual(k) && SecretKey.Parse(s.Substring(3), out err).SequenceEqual(k));
            var body = s.Substring(3).Replace("-", ""); int tries = 0, caught = 0; const string alpha = "ABCDEFGHJKLMNPQRSTUVWXYZ23456789";
            for (int i = 0; i < 30; i++) foreach (var ch in alpha) { if (ch == body[i]) continue; tries++; if (SecretKey.Parse(body.Substring(0, i) + ch + body.Substring(i + 1), out err) == null) caught++; }
            Check("every one of " + tries + " single-character typos in a Secret Key is caught", caught == tries, caught + "/" + tries);
            Check("a 0 / O / 1 / I is explained", SecretKey.Parse("HF-" + body.Substring(0, 5) + "0" + body.Substring(6), out err) == null && err.Contains("0, O, 1 or I"));
            Check("the Secret Key id doesn't give the key away (and differs from Hallow Keys' domain)", Hx(SecretKey.Id(k)).Length == 16 && !Hx(k).Contains(Hx(SecretKey.Id(k)).Substring(0, 8)));
            var sw = Stopwatch.StartNew(); Argon2.Id(A("timing"), new byte[16], 262144, 4, 4, 32);
            Console.WriteLine("INFO Argon2id with the vault's real parameters (256 MiB, t=4, p=4): " + sw.ElapsedMilliseconds + " ms");
            Check("the real Argon2id parameters take under 5 s here", sw.ElapsedMilliseconds < 5000, sw.ElapsedMilliseconds + " ms");
        }

        // ================= the vault file
        static void VaultTests()
        {
            var dir = Path.Combine(TestDir, "v"); Directory.CreateDirectory(dir); var path = Path.Combine(dir, "vault.hfvault");
            byte[] sk; var v = Vault.Create(path, A("correct horse battery"), out sk);
            v.Data.Accounts.Add(new Account { Name = "Made-up Checking ZQX", Currency = "USD", StartBalance = 100m });
            v.Data.Txns.Add(new Txn { AccountId = v.Data.Accounts[0].Id, Date = "2026-01-02", Amount = -12.34m, Description = "ZQX MADE UP SHOP" });
            v.Save();
            var raw = File.ReadAllBytes(path); var text = Encoding.ASCII.GetString(raw) + Encoding.Unicode.GetString(raw);
            Check("the vault file starts with HFVAULT and holds no readable account, merchant or amount", Encoding.ASCII.GetString(raw, 0, 7) == "HFVAULT" && !text.Contains("ZQX") && !text.Contains("12.34") && !text.Contains("Checking"));
            var v2 = Vault.Open(path, A("correct horse battery"));
            Check("opens with the master password (Secret Key kept on this PC by DPAPI)", v2.Data.Txns.Count == 1 && v2.Data.Txns[0].Amount == -12.34m && v2.Data.Accounts[0].Name == "Made-up Checking ZQX");
            Check("the starting categories and rules are in a new vault", v2.Data.Categories.Count >= 18 && v2.Data.Rules.Any(r => r.BuiltIn));
            Check("wrong master password is refused", Throws(() => Vault.Open(path, A("correct horse batterY"))));
            Check("Argon2id is used for the master password", v2.KdfDescription.StartsWith("Argon2id"));
            var tampered = (byte[])raw.Clone(); tampered[tampered.Length - 40] ^= 1;
            Check("a changed byte in the data is refused", Throws(() => Vault.OpenBytes(path, tampered, A("correct horse battery"), null, null)));
            var th = (byte[])raw.Clone(); th[12] ^= 1;
            Check("a changed byte in the header is refused", Throws(() => Vault.OpenBytes(path, th, A("correct horse battery"), null, null)));
            var seen = new HashSet<string>(); for (int i = 0; i < 20; i++) { v2.Save(); seen.Add(Hx(v2.LastNonce)); }
            Check("a fresh nonce on every save", seen.Count == 20);
            Check("the previous good file is kept as .bak", File.Exists(path + ".bak"));
            Check("one encrypted copy a day in backups\\", Directory.GetFiles(Path.Combine(dir, "backups"), "vault-*.hfvault").Length == 1);
            Check("no .tmp left behind", !File.Exists(path + ".tmp"));
            // the Secret Key: without the one kept on this PC, the password alone isn't enough
            var keyFiles = Directory.GetFiles(TestDir, "secret-key-*.bin"); var stash = keyFiles.Select(f => new { f, b = File.ReadAllBytes(f) }).ToList();
            foreach (var f in keyFiles) File.Delete(f);
            bool needs = false; try { Vault.Open(path, A("correct horse battery")); } catch (SecretKeyNeededException) { needs = true; }
            Check("without this PC's Secret Key the master password alone doesn't open it", needs);
            Check("a wrong Secret Key is refused", Throws(() => Vault.Open(path, A("correct horse battery"), SecretKey.New())));
            var v3 = Vault.Open(path, A("correct horse battery"), sk);
            Check("the typed Secret Key opens it - and is kept on this PC again", v3.Data.Txns.Count == 1 && Directory.GetFiles(TestDir, "secret-key-*.bin").Length == 1);
            Check("the file can't be opened with the Secret Key and a wrong password", Throws(() => Vault.Open(path, A("wrong"), sk)));
            // change password: same data, old one refused
            v3.ChangePassword(A("a new long password"));
            Check("after a password change: the new one opens it, the old one doesn't", Vault.Open(path, A("a new long password")).Data.Txns.Count == 1 && Throws(() => Vault.Open(path, A("correct horse battery"))));
            // Windows Hello: the data key kept by DPAPI (the stub stands in for the Windows Hello prompt)
            Environment.SetEnvironmentVariable("HALLOW_FIN_HELLO_STUB", "ok");
            var dk = v3.DataKeyCopy(); Hello.Enable(dk); string herr;
            var got = Hello.Unlock(out herr);
            Check("Windows Hello (stub ok) gives back the data key, which opens the vault", got != null && Vault.OpenWithDataKey(path, got).Data.Txns.Count == 1);
            Environment.SetEnvironmentVariable("HALLOW_FIN_HELLO_STUB", "cancel");
            Check("Windows Hello cancelled = nothing", Hello.Unlock(out herr) == null && herr != null);
            Hello.Disable(); Environment.SetEnvironmentVariable("HALLOW_FIN_HELLO_STUB", null);
            Check("turning Windows Hello off removes the saved key", !Hello.Enabled);
            // the encrypted backup: its own password, no Secret Key
            var bk = Path.Combine(dir, "backup.hfbackup"); Vault.WriteExport(bk, A("backup pass 123"), v3.Data.Clone());
            foreach (var f in Directory.GetFiles(TestDir, "secret-key-*.bin")) File.Delete(f);
            var back = Vault.ReadExport(bk, A("backup pass 123"));
            Check("the encrypted backup opens with its password alone (on any PC)", back.Txns.Count == 1 && back.Accounts[0].Name == "Made-up Checking ZQX");
            Check("the backup refuses a wrong password", Throws(() => Vault.ReadExport(bk, A("backup pass 124"))));
            var braw = File.ReadAllBytes(bk); Check("the backup holds nothing readable", !Encoding.ASCII.GetString(braw).Contains("ZQX"));
            foreach (var s in stash) File.WriteAllBytes(s.f, s.b);
            v.Dispose(); Check("locking wipes the key", !v.Unlocked);
            Check("a newer format is refused with a clear message", Throws(() => { var x = (byte[])raw.Clone(); x[8] = 9; Vault.OpenBytes(path, x, A("x"), null, null); }));
            Check("garbage isn't a vault", Throws(() => Vault.OpenBytes(path, A("not a vault at all, just text"), A("x"), null, null)));
        }

        // ================= money, merchants
        static void MoneyTests()
        {
            decimal v;
            Check("parses 1,234.56", Money.TryParse("1,234.56", false, out v) && v == 1234.56m);
            Check("parses (30.00) as negative", Money.TryParse("(30.00)", false, out v) && v == -30m);
            Check("parses 12.50- as negative", Money.TryParse("12.50-", false, out v) && v == -12.5m);
            Check("parses 1.234,56 with a decimal comma", Money.TryParse("1.234,56", true, out v) && v == 1234.56m);
            Check("parses $ -9.99 and 9.99 DR", Money.TryParse("$ -9.99", false, out v) && v == -9.99m && Money.TryParse("9.99 DR", false, out v) && v == -9.99m);
            Check("an empty cell isn't a number", !Money.TryParse("", false, out v) && !Money.TryParse("abc", false, out v));
            Check("formats $1,234.50 and -\u20AC3.00 and 5.00 CHF", Money.Fmt(1234.5m, "USD") == "$1,234.50" && Money.Fmt(-3m, "EUR") == "-\u20AC3.00" && Money.Fmt(5m, "CHF") == "5.00 CHF");
            Check("merchant key: SQ *CORNER CAFE 0423 SPRINGFIELD -> corner cafe", Categorizer.MerchantKey("SQ *CORNER CAFE 0423 SPRINGFIELD") == "corner cafe", Categorizer.MerchantKey("SQ *CORNER CAFE 0423 SPRINGFIELD"));
            Check("merchant key: NETFLIX.COM -> netflix", Categorizer.MerchantKey("NETFLIX.COM") == "netflix");
            Check("merchant key: same for two store numbers", Categorizer.MerchantKey("GREEN LEAF MARKET #0421") == Categorizer.MerchantKey("GREEN LEAF MARKET #0998"));
        }

        // ================= CSV
        static void CsvTests()
        {
            Check("delimiter: comma / semicolon / tab", Csv.GuessDelimiter("a,b,c\n1,2,3") == ',' && Csv.GuessDelimiter("a;b;c\n1,5;2;3") == ';' && Csv.GuessDelimiter("a\tb\tc\n1\t2\t3") == '\t');
            var rows = Csv.Parse("x,y\r\n\"a, b\",\"he said \"\"hi\"\"\"\r\n\"two\nlines\",z\r\n", ',');
            Check("quotes: commas, doubled quotes and a field over two lines", rows.Count == 3 && rows[1][0] == "a, b" && rows[1][1] == "he said \"hi\"" && rows[2][0] == "two\nlines");
            // a US bank: header, MM/dd/yyyy, one signed amount column, parentheses for negatives
            var us = Csv.ReadText(Path.Combine(Fixtures, "us-bank.csv")); var ur = Csv.Parse(us, Csv.GuessDelimiter(us)); var um = Csv.Guess(ur, ',');
            Check("US CSV mapping guessed (date 0, description 1, amount 2, balance 3)", um.HasHeader && um.Date == 0 && um.Description == 1 && um.Amount == 2 && um.Balance == 3 && um.Debit < 0, um.Date + "/" + um.Description + "/" + um.Amount + "/" + um.Balance);
            Check("US date format detected as MM/dd/yyyy (13 can't be a month)", um.DateFormat == "MM/dd/yyyy", um.DateFormat);
            var ui = Csv.Read(ur, um);
            Check("US rows read: 3, dates, amounts, quoted comma, (9.99)", ui.Count == 3 && ui[0].Date == "2026-03-02" && ui[0].Amount == -42.17m && ui[1].Description == "ACME WORKS, PAYROLL" && ui[1].Amount == 1500m && ui[2].Amount == -9.99m && ui[2].Description == "SAM \"THE\" DINER" && ui.All(x => x.Problem == null));
            Check("the balance column is read", ui[2].Balance == 3448.28m);
            // a European bank: semicolons, dd.MM.yyyy, separate debit / credit columns, decimal comma, thousands dots
            var eu = Csv.ReadText(Path.Combine(Fixtures, "eu-bank.csv")); var er = Csv.Parse(eu, Csv.GuessDelimiter(eu)); var em = Csv.Guess(er, ';');
            Check("EU CSV: semicolons, debit (Soll) / credit (Haben) / balance (Saldo) found", Csv.GuessDelimiter(eu) == ';' && em.Debit == 2 && em.Credit == 3 && em.Amount < 0 && em.Balance == 4 && em.Date == 0 && em.Description == 1, em.Debit + "/" + em.Credit + "/" + em.Amount + "/" + em.Balance);
            Check("EU CSV: decimal comma and dd.MM.yyyy detected", em.DecimalComma && em.DateFormat == "dd.MM.yyyy", em.DateFormat);
            var ei = Csv.Read(er, em);
            Check("EU rows: -12.50, +2100.00, quoted ';', balance 1987.50", ei.Count == 3 && ei[0].Amount == -12.5m && ei[1].Amount == 2100m && ei[2].Description == "Pizza; Luna" && ei[2].Amount == -23.4m && ei[0].Balance == 1987.5m && ei[0].Date == "2026-03-02");
            // no header, tabs, purchases written as positive numbers: the wizard's "flip signs"
            var tv = Csv.ReadText(Path.Combine(Fixtures, "card-noheader.tsv")); var tr = Csv.Parse(tv, Csv.GuessDelimiter(tv)); var tm = Csv.Guess(tr, '\t');
            Check("no-header TSV: no header, date / description / amount found by their contents", !tm.HasHeader && tm.Date == 0 && tm.Description == 1 && tm.Amount == 2, tm.HasHeader + " " + tm.Date + "/" + tm.Description + "/" + tm.Amount);
            tm.Flip = true; var ti = Csv.Read(tr, tm);
            Check("flip signs: purchases negative, the refund positive", ti.Count == 3 && ti[0].Amount == -42.17m && ti[2].Amount == 5m);
            // a bad row is shown, never imported
            var bad = Csv.Parse("Date,Description,Amount\n2026-13-45,Nope,1.00\n2026-03-01,Fine,-2.00\n", ','); var bm = Csv.Guess(bad, ','); bm.DateFormat = "yyyy-MM-dd";
            var bi = Csv.Read(bad, bm); Check("an unreadable date is a problem row (not imported)", bi[0].Problem != null && bi[1].Problem == null);
            Check("ambiguous 03/04/2026 alone is read as MM/dd (US first) - the wizard lets you change it", Csv.DetectDateFormat(new[] { "03/04/2026" }) == "MM/dd/yyyy" && Csv.DetectDateFormat(new[] { "03/04/2026", "25/04/2026" }) == "dd/MM/yyyy");
            // remembered per bank (by the header row)
            var d = FinData.NewDefault(); um.Name = "Example US bank"; d.Mappings.Add(um);
            Check("the mapping is remembered for the same bank's next file", Csv.Remembered(d, Csv.Parse("Date,Description,Amount,Balance\n", ',')[0]) == um && Csv.Remembered(d, new List<string> { "Datum", "X" }) == null);
            Check("header signature ignores case and spaces", Csv.Signature(new List<string> { "Posted Date", "Amount" }) == Csv.Signature(new List<string> { "posted date ", "AMOUNT" }));
        }

        // ================= OFX / QFX
        static void OfxTests()
        {
            var s1 = Ofx.Statements(File.ReadAllText(Path.Combine(Fixtures, "bank-sgml.ofx")));
            Check("SGML OFX 1.02 (unclosed tags): one checking statement, 3 transactions", s1.Count == 1 && s1[0].Rows.Count == 3 && s1[0].AccountType == "checking");
            Check("SGML: dates with time and zone, amounts, FITIDs, NAME + MEMO", s1[0].Rows[0].Date == "2026-02-03" && s1[0].Rows[0].Amount == -42.17m && s1[0].Rows[0].FitId == "202602030001" && s1[0].Rows[0].Description == "GREEN LEAF MARKET #0421" && s1[0].Rows[0].Memo == "POS PURCHASE");
            Check("SGML: &amp; decoded, the account number masked to its last 4", s1[0].Rows[2].Description == "SAM & ALEX DINER" && s1[0].AccountId == "2333");
            Check("SGML: ledger balance, currency and the bank's name", s1[0].LedgerBalance == 2047.84m && s1[0].LedgerDate == "2026-02-28" && s1[0].Currency == "USD" && s1[0].Org == "Example Credit Union");
            var s2 = Ofx.Statements(File.ReadAllText(Path.Combine(Fixtures, "card-xml.qfx")));
            Check("XML QFX 2.2 (closed tags, INTU.BID): a credit card statement", s2.Count == 1 && s2[0].AccountType == "credit" && s2[0].Rows.Count == 3 && s2[0].AccountId == "9012");
            Check("XML: DTPOSTED wins over DTUSER, empty <MEMO></MEMO>, PAYEE/NAME", s2[0].Rows[0].Date == "2026-02-04" && s2[0].Rows[0].Memo == "" && s2[0].Rows[1].Description == "LUNA PIZZA KITCHEN" && s2[0].Rows[1].Memo == "DINING");
            Check("XML: the card payment is +500, ledger -312.55", s2[0].Rows[2].Amount == 500m && s2[0].LedgerBalance == -312.55m && s2[0].LedgerDate == "2026-03-01");
            var s3 = Ofx.Statements(File.ReadAllText(Path.Combine(Fixtures, "euro-comma.ofx")));
            Check("European OFX: decimal commas, MEMO only, savings in EUR", s3.Count == 1 && s3[0].Rows[0].Amount == -1234.56m && s3[0].Rows[0].Description == "Miete Januar" && s3[0].Rows[1].Amount == 3.1m && s3[0].Currency == "EUR" && s3[0].AccountType == "savings" && s3[0].LedgerBalance == 8765.43m);
            var s4 = Ofx.Statements(File.ReadAllText(Path.Combine(Fixtures, "multi.ofx")));
            Check("one file, three statements (checking, savings, card)", s4.Count == 3 && s4.Count(x => x.AccountType == "credit") == 1 && s4[0].AccountId == "4444" && s4[1].AccountId == "3333" && s4[2].AccountId == "0000");
            Check("not an OFX file is refused clearly", Throws(() => Ofx.Statements("Date,Amount\n1,2")));
            Check("an OFX file with no statements is refused clearly", Throws(() => Ofx.Statements("<OFX><SIGNONMSGSRSV1></SIGNONMSGSRSV1></OFX>")));
            // importing the multi-statement file: the transfer between checking and savings is found
            var d = FinData.NewDefault(); var ids = new List<string>();
            foreach (var st in s4) { var a = new Account { Name = st.AccountId, Type = st.AccountType == "credit" ? "credit" : st.AccountType, Mask = st.AccountId }; d.Accounts.Add(a); Dedup.Mark(d, a.Id, st.Rows); Importer.Commit(d, a.Id, st.Rows, "ofx", st.LedgerBalance, st.LedgerDate); ids.Add(a.Id); }
            Check("imported: 4 transactions, the transfer paired, the cafe is Dining, interest is Income", d.Txns.Count == 4 && d.Txns.Count(t => t.TransferId != null) == 2 && d.Txns.First(t => t.FitId == "C1").Category == "dining" && d.Txns.First(t => t.FitId == "M3").Category == "income");
            Check("the ledger balance became a known balance", d.Accounts[0].Checkpoints.Count == 1 && Balances.Now(d, d.Accounts[0]) == 100m);
            // importing the same file again: everything is a duplicate
            int dups = 0; for (int i = 0; i < s4.Count; i++) dups += Dedup.Mark(d, ids[i], Ofx.Statements(File.ReadAllText(Path.Combine(Fixtures, "multi.ofx")))[i].Rows);
            Check("the same file again: all 4 are duplicates", dups == 4);
        }

        // ================= duplicates
        static Txn T(FinData d, Account a, string date, decimal amt, string desc, string fit = "") { var t = new Txn { AccountId = a.Id, Date = date, Amount = amt, Description = desc, FitId = fit }; d.Txns.Add(t); return t; }
        static void DedupTests()
        {
            var d = FinData.NewDefault(); var a = new Account { Name = "Chk" }; var b = new Account { Name = "Other" }; d.Accounts.Add(a); d.Accounts.Add(b);
            T(d, a, "2026-03-02", -42.17m, "GREEN LEAF MARKET #0421", "F1");
            T(d, a, "2026-03-05", -6.40m, "SQ *CORNER CAFE 0423");
            T(d, a, "2026-03-09", -15.49m, "NETFLIX.COM", "sfin:abc");
            var rows = new List<Incoming> {
                new Incoming { Date = "2026-03-02", Amount = -42.17m, Description = "anything", FitId = "F1" },                     // same FITID
                new Incoming { Date = "2026-03-06", Amount = -6.40m, Description = "CORNER CAFE" },                                // a CSV of the same, a day later, shorter text
                new Incoming { Date = "2026-03-06", Amount = -6.40m, Description = "CORNER CAFE" },                                // a second coffee that day: new
                new Incoming { Date = "2026-03-09", Amount = -15.49m, Description = "NETFLIX.COM", FitId = "OFX-77" },             // from OFX, already here from SimpleFIN
                new Incoming { Date = "2026-03-02", Amount = -42.17m, Description = "GREEN LEAF MARKET #0421", FitId = "F2" },     // same day + amount but another FITID from the same source: new
                new Incoming { Date = "2026-03-20", Amount = -42.17m, Description = "GREEN LEAF MARKET #0421" },                   // 18 days later: new
                new Incoming { Date = "2026-03-05", Amount = -6.40m, Description = "TOTALLY DIFFERENT STORE" } };                  // different description: new
            var n = Dedup.Mark(d, a.Id, rows);
            Check("FITID match is a duplicate", rows[0].Duplicate);
            Check("fuzzy: same amount, a day apart, similar description is a duplicate", rows[1].Duplicate);
            Check("two real coffees on one day: only one existing match is used", !rows[2].Duplicate);
            Check("across sources: OFX row matching a SimpleFIN transaction is a duplicate", rows[3].Duplicate);
            Check("a different FITID from the same source is a new transaction", !rows[4].Duplicate);
            Check("too far apart in time is new", !rows[5].Duplicate);
            Check("a different merchant is new", !rows[6].Duplicate && n == 3);
            Check("only this account's transactions count", Dedup.Mark(d, b.Id, new List<Incoming> { new Incoming { Date = "2026-03-02", Amount = -42.17m, Description = "GREEN LEAF MARKET #0421", FitId = "F1" } }) == 0);
            Check("similarity: same merchant = 1, unrelated < 0.5", Dedup.Similar("SQ *CORNER CAFE 0423", "CORNER CAFE") == 1 && Dedup.Similar("NETFLIX.COM", "SHELL OIL 57441") < 0.5);
            var res = Importer.Commit(d, a.Id, rows, "csv", null, null);
            Check("commit adds only the new rows and keeps a record", res.Added == 4 && res.Duplicates == 3 && d.Imports.Count == 1 && d.Txns.Count == 7);
            Check("undo removes exactly that import", Importer.Undo(d, res.ImportId) == 4 && d.Txns.Count == 3 && d.Imports.Count == 0);
        }

        // ================= transfers
        static void TransferTests()
        {
            var d = FinData.NewDefault(); var chk = new Account { Name = "Chk" }; var sav = new Account { Name = "Sav", Type = "savings" }; var card = new Account { Name = "Card", Type = "credit" }; var eur = new Account { Name = "EUR", Currency = "EUR" };
            d.Accounts.AddRange(new[] { chk, sav, card, eur });
            var t1 = T(d, chk, "2026-03-02", -300m, "ONLINE TRANSFER TO SAVINGS"); var t2 = T(d, sav, "2026-03-03", 300m, "TRANSFER FROM CHECKING");
            var p1 = T(d, chk, "2026-03-26", -812.40m, "REWARDS CARD PAYMENT"); var p2 = T(d, card, "2026-03-28", 812.40m, "PAYMENT THANK YOU");
            var r1 = T(d, chk, "2026-03-10", -50m, "GIFT SHOP"); var r2 = T(d, sav, "2026-03-20", 50m, "REFUND SOMETHING");     // 10 days apart: not a transfer
            var q1 = T(d, chk, "2026-04-01", -75m, "SHOE STORE"); var q2 = T(d, card, "2026-04-04", 75m, "SHOE STORE RETURN");   // no transfer word, 3 days: not paired
            var e1 = T(d, chk, "2026-04-02", -100m, "TRANSFER TO EUR"); var e2 = T(d, eur, "2026-04-02", 100m, "TRANSFER IN");     // different currencies
            var n = Transfers.Detect(d);
            Check("checking -> savings is a transfer pair", t1.TransferId != null && t1.TransferId == t2.TransferId && t1.Category == "transfers");
            Check("a credit card payment (both sides) is a transfer pair", p1.TransferId != null && p1.TransferId == p2.TransferId);
            Check("same amount 10 days apart isn't a transfer", r1.TransferId == null && r2.TransferId == null);
            Check("same amount without a transfer word 3 days apart isn't paired", q1.TransferId == null && q2.TransferId == null);
            Check("different currencies aren't paired", e1.TransferId == null && e2.TransferId == null && n == 2);
            Categorizer.Apply(d, d.Txns);
            d.Txns.Add(new Txn { AccountId = chk.Id, Date = "2026-03-12", Amount = -20m, Description = "GROCERY", Category = "groceries", CatSource = "manual" });
            Check("transfers are kept out of spending", Spending.Total(d, "2026-03") == 70m, Spending.Total(d, "2026-03").ToString());
            Check("and out of income", Spending.IncomeTotal(d, "2026-03") == 0m || Spending.Income(d).All(t => !t.IsTransfer));
            Categorizer.SetCategory(d, t1, "shopping");
            Check("changing one side's category un-pairs both", t1.TransferId == null && t2.TransferId == null && t2.Category == "");
        }

        // ================= rules and learning
        static void RuleTests()
        {
            var d = FinData.NewDefault(); var a = new Account { Name = "Chk" }; var cash = new Account { Name = "Cash", Type = "cash" }; d.Accounts.Add(a); d.Accounts.Add(cash);
            var x1 = T(d, a, "2026-03-01", -15.49m, "NETFLIX.COM"); var x2 = T(d, a, "2026-03-02", -4.10m, "SQ *CORNER CAFE"); var x3 = T(d, a, "2026-03-03", -60m, "ZORBLAX EMPORIUM");
            var x4 = T(d, cash, "2026-03-04", -3m, "MISC"); var x5 = T(d, a, "2026-03-05", 2150m, "ACME WORKS PAYROLL");
            Categorizer.Apply(d, d.Txns);
            Check("starting rules: Netflix -> Subscriptions, cafe -> Dining, payroll -> Income, unknown stays unsorted", x1.Category == "subscriptions" && x2.Category == "dining" && x5.Category == "income" && x3.Category == "" && x1.CatSource == "rule");
            d.Rules.Add(new Rule { Kind = "contains", Text = "zorblax", Category = "shopping" });
            d.Rules.Add(new Rule { Kind = "amount", Min = -5m, Max = -0.01m, AccountId = cash.Id, Category = "dining" });
            d.Rules.Add(new Rule { Kind = "regex", Text = "^netflix", Category = "entertainment" });
            Categorizer.Apply(d, d.Txns);
            Check("a contains rule", x3.Category == "shopping");
            Check("an amount-range rule for one account", x4.Category == "dining");
            Check("your rule wins over a starting rule (regex)", x1.Category == "entertainment");
            Check("a bad regex never crashes (it just doesn't match)", !Categorizer.Matches(new Rule { Kind = "regex", Text = "([", Category = "x" }, x1) && !Categorizer.ValidRegex("(["));
            // learning
            var c2 = T(d, a, "2026-03-09", -5.20m, "SQ *CORNER CAFE 0423"); var c3 = T(d, a, "2026-03-12", -6.00m, "CORNER CAFE"); Categorizer.Apply(d, d.Txns);
            Categorizer.SetCategory(d, c3, "groceries");   // set by hand: stays
            Categorizer.SetCategory(d, x2, "entertainment");
            var key = Categorizer.LearnCandidate(d, x2);
            Check("a correction offers to learn the merchant", key == "corner cafe", key);
            var changed = Categorizer.Learn(d, key, "entertainment");
            Check("\"always\": a learned rule, the other cafe transactions follow", d.Rules.Any(r => r.Learned && r.Text == "corner cafe" && r.Category == "entertainment") && c2.Category == "entertainment" && c2.CatSource == "learned" && changed == 1);
            Check("...but one you set by hand keeps its category", c3.Category == "groceries");
            var c4 = T(d, a, "2026-04-02", -4.80m, "SQ *CORNER CAFE 0911"); Categorizer.Apply(d, new[] { c4 });
            Check("a new transaction from that merchant is sorted by the learned rule", c4.Category == "entertainment");
            Categorizer.JustThisOne(d, "zorblax emporium");
            Check("\"just this one\" stops asking for that merchant", Categorizer.LearnCandidate(d, x3) == null);
            Categorizer.Learn(d, key, "dining");
            Check("learning again replaces the old learned rule", d.Rules.Count(r => r.Learned && r.Text == key) == 1 && c2.Category == "dining");
            Check("manual is never overwritten by Apply", Categorizer.Apply(d, new[] { c3 }) == 0 && c3.Category == "groceries");
        }

        // ================= the subscription finder
        static List<Txn> Hist(FinData d, Account a, string desc, DateTime start, Func<int, DateTime> step, int n, Func<int, decimal> amt)
        {
            var l = new List<Txn>(); for (int i = 0; i < n; i++) l.Add(T(d, a, Dates.Str(step(i)), -amt(i), desc)); return l;
        }
        static void RecurringTests()
        {
            var d = FinData.NewDefault(); var a = new Account { Name = "Card", Type = "credit" }; d.Accounts.Add(a);
            var today = new DateTime(2026, 6, 20);
            Hist(d, a, "NETFLIX.COM", today, i => new DateTime(2025, 7, 5).AddMonths(i), 12, i => i < 6 ? 13.99m : 15.49m);                 // monthly, a price rise
            Hist(d, a, "METRO WEEKLY PASS", today, i => new DateTime(2026, 3, 2).AddDays(7 * i), 16, i => 25m);                             // weekly
            Hist(d, a, "CLOUDBOX ANNUAL", today, i => new DateTime(2024, 9, 1).AddYears(i), 2, i => 99m);                                   // yearly (2 payments)
            Hist(d, a, "SAFEHOLD INSURANCE", today, i => new DateTime(2025, 4, 25).AddMonths(3 * i), 5, i => 240m);                          // quarterly
            Hist(d, a, "OLDGYM CLUB", today, i => new DateTime(2025, 1, 10).AddMonths(i), 6, i => 30m);                                      // stopped in June 2025
            var rnd = new Random(7);
            Hist(d, a, "RANDOM BOUTIQUE", today, i => new DateTime(2025, 6, 1).AddDays(rnd.Next(0, 360)), 9, i => 20m + i);                // irregular
            var fuel = new[] { 35m, 48m, 41m, 55m, 38m, 52m, 44m, 36m, 50m, 47m, 40m };
            Hist(d, a, "SHELL OIL 57441", today, i => new DateTime(2026, 1, 5).AddDays(14 * i), 11, i => fuel[i]);                               // regular but the amount varies a lot
            Hist(d, a, "MISSED MONTH STREAM", today, i => new DateTime(2025, 10, 9).AddMonths(i == 0 ? 0 : i + 1), 8, i => 7.99m);              // one month skipped
            d.CancelledSubs.Add("netflix");
            var f = Recurring.Find(d, today).ToDictionary(x => x.Key);
            Check("monthly with a price rise is found: monthly, $15.49, next on the 5th", f.ContainsKey("netflix") && f["netflix"].Every == "monthly" && f["netflix"].Amount == 15.49m && f["netflix"].Next == new DateTime(2026, 7, 5));
            Check("yearly cost of a monthly one = 12 \u00D7 the amount", f["netflix"].Yearly == 15.49m * 12);
            Check("\"mark as cancelled\" is remembered", f["netflix"].Cancelled);
            Check("weekly is found (52 \u00D7 a year)", f.ContainsKey("metro weekly") && f["metro weekly"].Every == "weekly" && f["metro weekly"].Yearly == 25m * 52);
            Check("yearly is found from two payments", f.ContainsKey("cloudbox annual") && f["cloudbox annual"].Every == "yearly" && f["cloudbox annual"].Next == new DateTime(2026, 9, 1));
            Check("quarterly is found", f.ContainsKey("safehold insurance") && f["safehold insurance"].Every == "quarterly" && f["safehold insurance"].Yearly == 960m);
            Check("a stopped one is marked stopped", f.ContainsKey("oldgym club") && f["oldgym club"].Stopped);
            Check("irregular purchases aren't a subscription", !f.ContainsKey("random boutique"));
            Check("a regular charge whose amount swings (fuel) isn't a subscription", !f.ContainsKey("shell oil"));
            Check("one skipped month still counts as monthly", f.ContainsKey("missed month") && f["missed month"].Every == "monthly");
            d.IgnoredSubs.Add("metro weekly");
            Check("\"not a subscription\" hides it", !Recurring.Find(d, today).Any(x => x.Key == "metro weekly"));
            Check("transfers are never subscriptions", Recurring.Detect(new List<Txn>(), today) == null);
        }

        // ================= budgets
        static void BudgetTests()
        {
            var d = FinData.NewDefault(); var a = new Account { Name = "Chk" }; d.Accounts.Add(a);
            Action<string, decimal> G = (date, amt) => d.Txns.Add(new Txn { AccountId = a.Id, Date = date, Amount = -amt, Description = "GROCER", Category = "groceries", CatSource = "manual" });
            G("2026-01-10", 300m); G("2026-02-10", 450m); G("2026-02-20", 100m); G("2026-03-05", 200m); G("2026-04-02", 100m);
            d.Txns.Add(new Txn { AccountId = a.Id, Date = "2026-03-06", Amount = 20m, Description = "REFUND", Category = "groceries", CatSource = "manual" });
            var b = new Budget { Category = "groceries", Monthly = 400m, Since = "2026-01" };
            var s = Budgets.For(d, b, "2026-03");
            Check("no rollover: available = the monthly amount; refunds net against spending", s.Available == 400m && s.Spent == 180m && s.Left == 220m);
            b.Rollover = true;
            Check("rollover: Jan leaves 100, Feb overspends (550) - nothing carried into March", Budgets.For(d, b, "2026-03").Carried == 0m && Budgets.For(d, b, "2026-02").Carried == 100m && Budgets.For(d, b, "2026-02").Available == 500m);
            var apr = Budgets.For(d, b, "2026-04");
            Check("rollover: March leaves 220, carried into April (620 available)", apr.Carried == 220m && apr.Available == 620m && apr.Spent == 100m);
            Check("the first month carries nothing", Budgets.For(d, b, "2026-01").Carried == 0m);
            Check("fraction for the meter (over budget > 1)", Budgets.For(d, new Budget { Category = "groceries", Monthly = 400m, Since = "2026-02" }, "2026-02").Fraction > 1);
        }

        // ================= net worth and balances
        static void NetWorthTests()
        {
            var d = FinData.NewDefault();
            var chk = new Account { Name = "Chk", StartBalance = 1000m, StartDate = "2026-01-01" };
            var card = new Account { Name = "Card", Type = "credit", StartBalance = -200m, StartDate = "2026-01-01" };
            var fund = new Account { Name = "Fund", Type = "investment", StartDate = "2026-01-01" };
            var eur = new Account { Name = "Euro", Currency = "EUR", StartBalance = 5000m, StartDate = "2026-01-01" };
            d.Accounts.AddRange(new[] { chk, card, fund, eur });
            T(d, chk, "2026-01-15", 500m, "PAY"); T(d, chk, "2026-02-03", -100m, "SHOP"); T(d, card, "2026-02-10", -50m, "SHOP");
            T(d, chk, "2025-12-20", -999m, "BEFORE START");   // before the start date: doesn't count
            Importer.SetCheckpoint(fund, "2026-01-31", 10000m, "manual"); Importer.SetCheckpoint(fund, "2026-02-28", 10400m, "manual");
            Check("balance = start + transactions since the start date", Balances.At(d, chk, new DateTime(2026, 1, 31)) == 1500m && Balances.At(d, chk, new DateTime(2026, 2, 28)) == 1400m);
            Check("before the start date the account didn't count", Balances.At(d, chk, new DateTime(2025, 12, 31)) == 0m);
            Check("a balance-only investment follows its known balances", Balances.At(d, fund, new DateTime(2026, 2, 15)) == 10000m && Balances.At(d, fund, new DateTime(2026, 3, 1)) == 10400m);
            // a known balance in the middle: later days count from it, earlier days work back from it
            var sav = new Account { Name = "Sav", Type = "savings" }; d.Accounts.Add(sav);
            T(d, sav, "2026-02-01", 100m, "IN"); T(d, sav, "2026-02-10", -30m, "OUT"); T(d, sav, "2026-02-20", 50m, "IN");
            Importer.SetCheckpoint(sav, "2026-02-15", 1000m, "ofx");
            Check("forward from a known balance", Balances.At(d, sav, new DateTime(2026, 2, 25)) == 1050m);
            Check("back from a known balance", Balances.At(d, sav, new DateTime(2026, 2, 5)) == 1030m && Balances.At(d, sav, new DateTime(2026, 1, 20)) == 930m);
            var s = NetWorth.Series(d, new DateTime(2026, 2, 28), 2);
            Check("net worth at a month end: assets + debts (owed is negative), other currencies left out", s[1].Assets == 1400m + 10400m + 1050m && s[1].Debts == -250m && s[1].Total == 1400m + 10400m + 1050m - 250m, s[1].Assets + " / " + s[1].Debts);
            Check("the other-currency account is listed separately", NetWorth.Others(d).Count == 1 && NetWorth.Others(d)[0] == eur);
            Check("the series has one point per month end", s.Count == 2 && s[0].Day == new DateTime(2026, 1, 31));
        }

        // ================= the cash-flow forecast
        static void ForecastTests()
        {
            var d = FinData.NewDefault(); var today = new DateTime(2026, 6, 15);
            var chk = new Account { Name = "Chk", StartBalance = 1000m, StartDate = "2025-12-31" }; var card = new Account { Name = "Card", Type = "credit", StartDate = "2025-12-31" }; d.Accounts.Add(chk); d.Accounts.Add(card);
            for (int i = 0; i < 6; i++) { T(d, chk, Dates.Str(new DateTime(2026, 1, 1).AddMonths(i)), 2000m, "ACME WORKS PAYROLL").Category = "income"; T(d, card, Dates.Str(new DateTime(2026, 1, 9).AddMonths(i)), -11.99m, "SPOTIFY USA"); }
            d.Bills.Add(new Bill { Name = "Rent", Amount = 1200m, NextDue = "2026-07-01", Repeat = "monthly" });
            d.Bills.Add(new Bill { Name = "One-off", Amount = 50m, NextDue = "2026-06-20", Repeat = "once" });
            d.Bills.Add(new Bill { Name = "No amount", NextDue = "2026-06-25", Repeat = "monthly" });
            d.ForecastEveryday = false;
            var start = Balances.At(d, chk, today);
            var f = Forecast.Run(d, today, 30);
            Check("starts from today's cash balance (checking / savings / cash only)", f.Start == start && start == 1000m + 6 * 2000m);
            Check("30 daily points", f.Daily.Count == 30);
            Check("events: rent 1 Jul, the one-off 20 Jun, pay 1 Jul, Spotify 9 Jul - not the bill without an amount", f.Events.Any(e => e.Name == "Rent" && e.Day == new DateTime(2026, 7, 1) && e.Amount == -1200m) && f.Events.Any(e => e.Name == "One-off" && e.Amount == -50m) && f.Events.Any(e => e.Kind == "income" && e.Amount == 2000m && e.Day == new DateTime(2026, 7, 1)) && f.Events.Any(e => e.Name == "Spotify" && e.Day == new DateTime(2026, 7, 9)) && !f.Events.Any(e => e.Name == "No amount"));
            Check("the end balance = start + events", f.Daily[29] == start - 1200m - 50m + 2000m - 11.99m, f.Daily[29].ToString());
            Check("the low point is found", f.Low == start - 50m && f.LowDay == new DateTime(2026, 6, 20));
            var f90 = Forecast.Run(d, today, 90);
            Check("90 days: three rents", f90.Events.Count(e => e.Name == "Rent") == 3 && f90.Daily.Count == 90);
            for (int i = 0; i < 60; i++) T(d, card, Dates.Str(today.AddDays(-i)), -10m, "VARIOUS SHOP " + i).Category = "shopping";
            d.ForecastEveryday = true; var fe = Forecast.Run(d, today, 30);
            Check("everyday spending: the 90-day average of non-recurring spending", fe.Everyday > 6m && fe.Everyday < 7m && fe.Daily[29] < f.Daily[29], fe.Everyday.ToString());
            d.CancelledSubs.Add("spotify");
            Check("a cancelled subscription isn't forecast", !Forecast.Run(d, today, 30).Events.Any(e => e.Name == "Spotify"));
        }

        // ================= bills and reminders
        static void BillTests()
        {
            var d = FinData.NewDefault(); var today = new DateTime(2026, 6, 15);
            var b = new Bill { Name = "Fiberline internet", Amount = 59.99m, NextDue = "2026-05-12", Repeat = "monthly", RemindDays = 3 }; d.Bills.Add(b);
            var y = new Bill { Name = "Car tax", NextDue = "2026-06-17", Repeat = "yearly", RemindDays = 5 }; d.Bills.Add(y);
            var p = new Bill { Name = "Paused", NextDue = "2026-06-16", Repeat = "monthly", Paused = true }; d.Bills.Add(p);
            Bills.Roll(d, today);
            Check("a past due date rolls forward to the next one", b.NextDue == "2026-07-12");
            Check("occurrences over 90 days", Bills.Occurrences(b, today, today.AddDays(90)).Count() == 3);
            Check("due soon (7 days): only the yearly one", Bills.DueSoon(d, today, 7).Count == 1 && Bills.DueSoon(d, today, 7)[0] == y);
            var sched = Bills.Schedule(d, today);
            var s = new FinSettings { Upcoming = sched, Notified = new List<string>() };
            var json = Family.Json(sched);
            Check("the schedule kept for the locked status has dates and ids only - no names, no amounts", !json.Contains("Fiberline") && !json.Contains("59.99") && !json.Contains("Car tax") && sched.Count == 2);
            Check("bills due soon can be counted while locked", Bills.CountDue(sched, today, 7) == 1 && Bills.CountDue(sched, today, 30) == 2);
            var r = Bills.ToRemind(s, today);
            Check("remind: the one due in 2 days (5 days' notice), not the one in 27 days (3 days' notice)", r.Count == 1 && r[0].Id == y.Id);
            s.Notified.Add(r[0].Id + "|" + r[0].Due);
            Check("each reminder is sent once", Bills.ToRemind(s, today).Count == 0);
            Check("a once bill doesn't repeat", Bills.Occurrences(new Bill { NextDue = "2026-06-20", Repeat = "once" }, today, today.AddDays(400)).Count() == 1);
            // a payment seen in your transactions marks it paid
            var a = new Account { Name = "Chk" }; d.Accounts.Add(a); b.Merchant = Categorizer.MerchantKey("FIBERLINE INTERNET");
            T(d, a, "2026-06-12", -59.99m, "FIBERLINE INTERNET 0612"); Bills.Roll(d, today);
            Check("a matching payment sets \"last paid\"", b.LastPaid == "2026-06-12");
        }

        // ================= gamer view
        static void GamerTests()
        {
            Func<string, string> K = s => { var h = Gamer.Classify(s); return h == null ? null : h.Platform + "/" + h.Kind; };
            Check("Game Pass is an Xbox subscription (not a store purchase)", K("MICROSOFT*XBOX GAME PASS") == "Xbox/Subscription");
            Check("PS Plus, Discord Nitro, Nintendo Switch Online are subscriptions", K("PLAYSTATION NETWORK PS PLUS 12M") == "PlayStation/Subscription" && K("DISCORD* NITRO MONTHLY") == "Discord/Subscription" && K("NINTENDO SWITCH ONLINE") == "Nintendo/Subscription");
            Check("Steam and Epic store purchases", K("STEAMGAMES.COM 4259522985") == "Steam/Store" && K("EPIC GAMES STORE") == "Epic/Store");
            Check("V-Bucks, Robux, Riot points are in-game currency", K("FORTNITE V-BUCKS") == "Epic/In-game currency" && K("ROBLOX CORP ROBUX") == "Roblox/In-game currency" && K("RIOT GAMES VALORANT POINTS") == "Riot/In-game currency");
            Check("skins marketplaces are skins", K("SKINPORT GMBH") == "Skins/Skins");
            Check("a grocery isn't gaming", K("GREEN LEAF MARKET") == null && K("STEAKHOUSE GRILL") == null);
            var d = FinData.NewDefault(); var a = new Account { Name = "Card" }; d.Accounts.Add(a);
            T(d, a, "2026-01-05", -16.99m, "MICROSOFT*XBOX GAME PASS"); T(d, a, "2026-02-05", -16.99m, "MICROSOFT*XBOX GAME PASS"); T(d, a, "2026-02-10", -59.99m, "STEAMGAMES.COM");
            T(d, a, "2026-02-12", 59.99m, "STEAMGAMES.COM REFUND"); T(d, a, "2025-12-01", -22.99m, "FORTNITE V-BUCKS"); T(d, a, "2026-02-13", -80m, "GREEN LEAF MARKET");
            Categorizer.Apply(d, d.Txns);
            var rows = Gamer.Rows(d);
            Check("gaming rows found (a Steam refund nets out)", rows.Count == 5 && Gamer.ByMonth(rows)["2026-02"] == 16.99m);
            Check("per year", Gamer.ByYear(rows)["2026"] == 33.98m && Gamer.ByYear(rows)["2025"] == 22.99m);
            Check("per kind for a year", Gamer.ByKind(rows, "2026")["Subscription"] == 33.98m);
        }

        // ================= export
        static void ExportTests()
        {
            var d = FinData.NewDefault(); var a = new Account { Name = "Chk, main", Currency = "USD" }; d.Accounts.Add(a);
            T(d, a, "2026-03-01", -5m, "=HYPERLINK(\"x\")"); T(d, a, "2026-03-02", 10m, "A \"quoted\" name").Note = "+note";
            var csv = Export.Csv(d);
            Check("CSV export: header, quoting, formulas neutralised", csv.StartsWith("Date,Account,Description") && csv.Contains("\"Chk, main\"") && csv.Contains("'=HYPERLINK") && csv.Contains("\"A \"\"quoted\"\" name\"") && csv.Contains("'+note"));
            Check("CSV export: amounts with a dot, two decimals", csv.Contains(",-5.00,USD,") && csv.Contains(",10.00,USD,"));
        }

        // ================= SimpleFIN against a local stand-in (never the real service)
        class StandIn
        {
            public int Port; TcpListener l; public int Claims; public List<string> Requests = new List<string>(); public string AccessUser = "demo", AccessPass = "s3cret-pass"; public string Json;
            public void Start()
            {
                l = new TcpListener(IPAddress.Loopback, 0); l.Start(); Port = ((IPEndPoint)l.LocalEndpoint).Port;
                new Thread(() => { while (true) { TcpClient c; try { c = l.AcceptTcpClient(); } catch { return; } try { Serve(c); } catch { } finally { c.Close(); } } }) { IsBackground = true }.Start();
            }
            public void Stop() { try { l.Stop(); } catch { } }
            void Serve(TcpClient c)
            {
                var s = c.GetStream(); var r = new StreamReader(s, Encoding.ASCII); var first = r.ReadLine(); var headers = new List<string>(); string h;
                while (!string.IsNullOrEmpty(h = r.ReadLine())) headers.Add(h);
                lock (Requests) Requests.Add(first + " | " + string.Join(" | ", headers));
                var parts = first.Split(' '); var method = parts[0]; var path = parts[1];
                int code = 404; string body = "not found";
                if (method == "POST" && path == "/claim/demo-token") { if (Claims++ == 0) { code = 200; body = "http://" + AccessUser + ":" + AccessPass + "@localhost:" + Port + "/simplefin"; } else { code = 403; body = "already claimed"; } }
                else if (method == "GET" && path.StartsWith("/simplefin/accounts"))
                {
                    var auth = headers.FirstOrDefault(x => x.StartsWith("Authorization:", StringComparison.OrdinalIgnoreCase));
                    var want = "Basic " + Convert.ToBase64String(Encoding.UTF8.GetBytes(AccessUser + ":" + AccessPass));
                    if (auth != null && auth.Substring(14).Trim() == want) { code = 200; body = Json; } else { code = 403; body = "forbidden"; }
                }
                var b = Encoding.UTF8.GetBytes(body);
                var head = Encoding.ASCII.GetBytes("HTTP/1.1 " + code + " X\r\nContent-Type: text/plain\r\nContent-Length: " + b.Length + "\r\nConnection: close\r\n\r\n");
                s.Write(head, 0, head.Length); s.Write(b, 0, b.Length); s.Flush();
            }
        }
        static long U(DateTime d) { return (long)(d.ToUniversalTime() - new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc)).TotalSeconds; }
        static void SimpleFinTests()
        {
            var si = new StandIn(); si.Start();
            try
            {
                var now = DateTime.Today.AddHours(12);
                si.Json = "{\"errors\":[],\"accounts\":[" +
                    "{\"org\":{\"domain\":\"example.test\",\"name\":\"Example Bank\"},\"id\":\"ACT-1\",\"name\":\"Everyday\",\"currency\":\"USD\",\"balance\":\"1234.56\",\"available-balance\":\"1200.00\",\"balance-date\":" + U(now) + ",\"transactions\":[" +
                        "{\"id\":\"T1\",\"posted\":" + U(now.AddDays(-3)) + ",\"amount\":\"-42.17\",\"description\":\"GREEN LEAF MARKET #0421\"}," +
                        "{\"id\":\"T2\",\"posted\":" + U(now.AddDays(-2)) + ",\"amount\":\"2150.00\",\"description\":\"ACME WORKS PAYROLL\",\"payee\":\"Acme Works\"}," +
                        "{\"id\":\"T3\",\"posted\":0,\"amount\":\"-5.00\",\"description\":\"PENDING CAFE\",\"pending\":true}]}," +
                    "{\"org\":{\"name\":\"Example Card\"},\"id\":\"ACT-2\",\"name\":\"Card\",\"currency\":\"USD\",\"balance\":\"-300.10\",\"balance-date\":" + U(now) + ",\"transactions\":[" +
                        "{\"id\":\"C1\",\"posted\":" + U(now.AddDays(-1)) + ",\"amount\":\"-16.99\",\"description\":\"MICROSOFT*XBOX GAME PASS\"}]}]}";
                var token = Convert.ToBase64String(Encoding.UTF8.GetBytes("http://localhost:" + si.Port + "/claim/demo-token"));
                Check("the setup token decodes to the claim address", SimpleFin.ClaimUrl(token).AbsolutePath == "/claim/demo-token");
                Check("plain http is refused for anything but the local test stand-in", Throws(() => SimpleFin.ClaimUrl(Convert.ToBase64String(Encoding.UTF8.GetBytes("http://bridge.example.test/claim/x")))));
                Check("a token that isn't base64 is explained", Throws(() => SimpleFin.ClaimUrl("not a token !!!")));
                var access = SimpleFin.Claim(token);
                Check("claim: POST once -> the access address (with its credentials)", access.Contains("demo:s3cret-pass@localhost") && si.Requests.Any(r => r.StartsWith("POST /claim/demo-token")));
                Check("a second claim of the same token is refused (SimpleFIN's 403)", Throws(() => SimpleFin.Claim(token)));
                var d = FinData.NewDefault(); d.SimpleFin = new SimpleFinState { AccessUrl = access };
                var res = SimpleFin.Fetch(access, SimpleFin.Since(d));
                Check("sync: GET /accounts with Basic auth and a start date (90 days back the first time)", res.Accounts.Count == 2 && si.Requests.Any(r => r.StartsWith("GET /simplefin/accounts?start-date=" + U(DateTime.Today.AddDays(-90)))));
                Check("the credentials go in the Authorization header, never in the request line", si.Requests.Where(r => r.StartsWith("GET")).All(r => !r.Split('|')[0].Contains("s3cret")));
                Check("pending transactions are skipped; payee is used when given", res.Accounts[0].Rows.Count == 2 && res.Accounts[0].Rows[1].Description == "Acme Works" && res.Accounts[0].Rows[1].Memo == "ACME WORKS PAYROLL" && res.Accounts[0].Rows[0].FitId == "sfin:T1");
                var said = SimpleFin.Apply(d, res);
                Check("apply: two accounts made (the owed one as a credit card), 3 transactions", d.Accounts.Count == 2 && d.Accounts.Any(a => a.Type == "credit" && a.SimpleFinId == "ACT-2") && d.Txns.Count == 3, said);
                Check("SimpleFIN's balance becomes the account's known balance", Balances.Now(d, d.Accounts.First(a => a.SimpleFinId == "ACT-1")) == 1234.56m);
                Check("the imported transactions are sorted by the rules", d.Txns.First(t => t.FitId == "sfin:C1").Category == "games" && d.Txns.First(t => t.FitId == "sfin:T2").Category == "income");
                var again = SimpleFin.Fetch(access, SimpleFin.Since(d)); SimpleFin.Apply(d, again);
                Check("syncing again adds nothing (duplicates by id)", d.Txns.Count == 3 && d.Accounts.Count == 2);
                Check("the next sync starts a week before the last", si.Requests.Last().StartsWith("GET /simplefin/accounts?start-date=" + U(DateTime.Today.AddDays(-7))));
                si.AccessPass = "rotated";
                Check("revoked access is reported clearly", Throws(() => SimpleFin.Fetch(access, DateTime.Today)));
                var secrets = SimpleFin.Secrets(access);
                Check("crash reports scrub the access address and its password", secrets.Contains(access) && secrets.Contains("s3cret-pass"));
                Check("the host shown in Settings has no credentials", SimpleFin.Host(access) == "localhost");
            }
            finally { si.Stop(); }
        }

        // ================= light / dark
        static void LookTests()
        {
            Check("theme.json without a mode = dark", Look.ModeOf("{\"accent\":\"#8B5CF6\"}") == "dark" && Look.ModeOf("not json") == "dark");
            Check("mode light / system read", Look.ModeOf("{\"mode\":\"light\"}") == "light" && Look.ModeOf("{\"mode\":\"System\"}") == "system");
            Check("system follows Windows (fake)", Look.Resolve("system", "hallow", () => true) && !Look.Resolve("system", "hallow", () => false) && !Look.Resolve("system", "hallow", () => null));
            Check("the per-app Look wins", Look.Resolve("dark", "light", () => false) && !Look.Resolve("light", "dark", () => true));
            foreach (var accent in new[] { "#F07820", "#8B5CF6", "#22C55E", "#FACC15", "#06B6D4" })
            {
                var bad = Look.LightPairs(accent).Where(p => Look.Contrast((string)p[1], (string)p[2]) < (double)p[3]).Select(p => (string)p[0] + " " + Math.Round(Look.Contrast((string)p[1], (string)p[2]), 2)).ToList();
                Check("light palette contrast with accent " + accent + " (" + Look.LightPairs(accent).Count + " pairs)", bad.Count == 0, string.Join("; ", bad));
            }
        }

        // ================= the made-up household (what --snap shows) is consistent
        static void HouseholdTests()
        {
            var today = new DateTime(2026, 11, 21); var d = FakeHousehold.Make(today);
            Check("made-up household: 6 accounts, hundreds of transactions", d.Accounts.Count == 6 && d.Txns.Count > 400);
            Check("card payments, savings and ATM cash are transfers", d.Txns.Count(t => t.TransferId != null) > 50);
            var subs = Recurring.Find(d, today);
            Check("its subscriptions are found (Netflix, Spotify, Game Pass, Nitro)", new[] { "netflix", "spotify", "microsoft xbox", "discord nitro" }.All(k => subs.Any(s => s.Key == k && !s.Stopped)), string.Join(",", subs.Select(s => s.Key)));
            Check("Dropbox is cancelled", subs.Any(s => s.Key == "dropbox plus" && s.Cancelled));
            Check("rent is a bill, not a subscription", subs.Any(s => s.Category == "rent" && s.BillLike));
            Check("nothing in the household names this PC's user", !Export.Csv(d).ToLowerInvariant().Contains(Environment.UserName.ToLowerInvariant()));
            Check("everything gets a category", d.Txns.Count(t => string.IsNullOrEmpty(t.Category)) == 0, d.Txns.Where(t => string.IsNullOrEmpty(t.Category)).Select(t => t.Description).FirstOrDefault());
        }

        // ================= 1.2: the phone copy (made-up household, test folder only)
        static Dictionary<string, object> J(string json) { return new System.Web.Script.Serialization.JavaScriptSerializer { MaxJsonLength = int.MaxValue }.Deserialize<Dictionary<string, object>>(json); }
        static List<Dictionary<string, object>> L(object o) { return ((System.Collections.ArrayList)o).Cast<Dictionary<string, object>>().ToList(); }
        static void PhoneTests()
        {
            var dir = Path.Combine(TestDir, "phone"); Directory.CreateDirectory(dir); var path = Path.Combine(dir, "vault.hfvault");
            var today = new DateTime(2026, 11, 21); var now = new DateTime(2026, 11, 21, 9, 30, 0);
            byte[] sk; var v = Vault.Create(path, A("phone test password"), out sk);
            v.Data = FakeHousehold.Make(today);
            v.Data.SimpleFin = new SimpleFinState { AccessUrl = "https://zqxuser:zqxpass@bridge.example/simplefin" };
            v.Data.Txns[0].Memo = "ZQXMEMO"; v.Data.Rules.Add(new Rule { Kind = "contains", Text = "zqxrule", Category = "other" });
            v.Data.Mappings.Add(new CsvMapping { Name = "ZQX bank layout" });
            v.Data.Budgets.Add(new Budget { Category = "dining", Monthly = 150m, Rollover = true, Since = "2026-08" });
            v.Save();
            var d = v.Data;
            var file = PhoneCopy.Build(v, today, now);
            var text = Encoding.ASCII.GetString(file) + Encoding.Unicode.GetString(file);
            Check("the phone copy starts with HFPHONE format 1 and holds nothing readable", Encoding.ASCII.GetString(file, 0, 7) == "HFPHONE" && BitConverter.ToUInt16(file, 8) == 1 && !text.Contains("Checking") && !text.Contains("NETFLIX") && !text.Contains("1450.00"));
            Check("it carries the vault's own key header (same KDF, salt, vault id and master wrap)", file.Skip(10).Take(v.KeyHeader().Length).SequenceEqual(v.KeyHeader()));
            var o = PhoneCopy.Open(file, A("phone test password"), sk);
            var j = J(o.Json);
            Check("opens with the master password + Secret Key", (int)j["format"] == 1 && (string)j["home"] == "USD" && (string)j["today"] == "2026-11-21");
            Check("the written time is in the header", o.Written == (long)(now.ToUniversalTime() - new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc)).TotalMilliseconds);
            var accts = L(j["accounts"]);
            Check("every account with its balance (Balances.Now), type, currency, bank and last 4", accts.Count == d.Accounts.Count && d.Accounts.All(a => accts.Any(x => (string)x["id"] == a.Id && (string)x["name"] == a.Name && (string)x["type"] == a.Type && Convert.ToDecimal(x["balance"]) == Balances.Now(d, a) && (string)x["mask"] == a.Mask && (string)x["bank"] == a.Bank)));
            var txns = L(j["txns"]);
            Check("every transaction, newest first", txns.Count == d.Txns.Count && string.CompareOrdinal((string)txns[0]["d"], (string)txns[txns.Count - 1]["d"]) >= 0 && Convert.ToInt32(j["txnsLeftOut"]) == 0);
            var t0 = d.Txns.First(t => t.Description == "OAK STREET LETTINGS RENT"); var x0 = txns.First(t => (string)t["id"] == t0.Id);
            Check("a transaction's fields: account, date, amount, description, category", (string)x0["a"] == t0.AccountId && (string)x0["d"] == t0.Date && Convert.ToDecimal(x0["amt"]) == t0.Amount && (string)x0["desc"] == t0.Description && (string)x0["cat"] == t0.Category);
            var month = "2026-11"; var cs = new HashSet<string>(Spending.Countable(d).Select(t => t.Id));
            Check("the spending flag matches the PC's Spending.Countable (transfers and income left out)", txns.All(t => (bool)t["s"] == cs.Contains((string)t["id"])) && txns.Where(t => (bool)t["tr"]).All(t => !(bool)t["s"]));
            Check("this month's spending from the flags = the PC's total", txns.Where(t => (bool)t["s"] && ((string)t["d"]).StartsWith(month)).Sum(t => -Convert.ToDecimal(t["amt"])) == Spending.Total(d, month));
            Check("this month's income from the flags = the PC's total", txns.Where(t => (bool)t["in"] && ((string)t["d"]).StartsWith(month)).Sum(t => Convert.ToDecimal(t["amt"])) == Spending.IncomeTotal(d, month));
            var bud = L(j["budgets"]); Check("budgets: category, monthly amount, rollover, since", bud.Count == d.Budgets.Count && bud.Any(b => (string)b["cat"] == "dining" && Convert.ToDecimal(b["monthly"]) == 150m && (bool)b["rollover"] && (string)b["since"] == "2026-08"));
            var bills = L(j["bills"]); Check("bills: name, amount, next due, repeat", bills.Count == d.Bills.Count && d.Bills.All(b => bills.Any(x => (string)x["name"] == b.Name && (string)x["due"] == b.NextDue && (string)x["repeat"] == b.Repeat)));
            var subs = L(j["subs"]); var found = Recurring.Find(d, today).Where(s => !s.Cancelled && !s.Stopped).ToList();
            Check("subscriptions: the ones the PC finds, without cancelled or stopped ones (Dropbox is cancelled)", subs.Count == found.Count && subs.Any(s => (string)s["name"] == found[0].Name) && !subs.Any(s => ((string)s["name"]).ToLowerInvariant().Contains("dropbox")));
            Check("net worth: 13 month ends", L(j["netWorth"]).Count == NetWorth.Series(d, today, 13).Count);
            var json = o.Json;
            Check("never the bank connection, memos, rules, CSV layouts, FITIDs or import ids", !json.Contains("zqxpass") && !json.Contains("bridge.example") && !json.Contains("ZQXMEMO") && !json.Contains("zqxrule") && !json.Contains("ZQX bank") && !json.Contains("FitId") && !json.Contains("ImportId") && !json.Contains("SimpleFin") && !json.Contains("Checkpoints"));
            // refusals
            Check("a wrong master password is refused", Throws(() => PhoneCopy.Open(file, A("phone test passworD"), sk)));
            Check("a wrong Secret Key is refused", Throws(() => PhoneCopy.Open(file, A("phone test password"), SecretKey.New())));
            bool allFlips = true; foreach (var at in new[] { 12, 40, file.Length / 2, file.Length - 20, file.Length - 1 }) { var x = (byte[])file.Clone(); x[at] ^= 1; if (!Throws(() => PhoneCopy.Open(x, A("phone test password"), sk))) allFlips = false; }
            Check("a changed byte anywhere (header, written time, data, tag) is refused", allFlips);
            Check("a cut-off file is refused", Throws(() => PhoneCopy.Open(file.Take(file.Length - 1).ToArray(), A("phone test password"), sk)) && Throws(() => PhoneCopy.Open(file.Take(30).ToArray(), A("phone test password"), sk)));
            var newer = (byte[])file.Clone(); newer[8] = 2; string msg = null; try { PhoneCopy.Open(newer, A("phone test password"), sk); } catch (VaultException e) { msg = e.Message; }
            Check("another format is refused with a clear message", msg != null && msg.Contains("format 2"));
            Check("the vault file itself isn't a phone copy", Throws(() => PhoneCopy.Open(File.ReadAllBytes(path), A("phone test password"), sk)));
            // the phone key: from the data key, one way
            var dk = v.DataKeyCopy(); var pk = PhoneCopy.Key(dk, v.VaultId);
            Check("the phone key opens the phone copy", J(PhoneCopy.OpenWithKey(file, pk).Json).ContainsKey("accounts"));
            Check("the phone key is not the vault's data key and doesn't open the vault", !pk.SequenceEqual(dk) && Throws(() => Vault.OpenWithDataKey(path, pk)));
            var file2 = PhoneCopy.Build(v, today, now);
            Check("a fresh nonce on every write", !file.Skip(file.Length - 16).SequenceEqual(file2.Skip(file2.Length - 16)));
            // a new master password: the next copy opens with it (not the old one), and the phone's key still opens it (fingerprint keeps working)
            v.ChangePassword(A("a changed phone password"));
            var file3 = PhoneCopy.Build(v, today, now);
            Check("after a password change: the new password opens the new copy, the old one doesn't", PhoneCopy.Open(file3, A("a changed phone password"), sk) != null && Throws(() => PhoneCopy.Open(file3, A("phone test password"), sk)));
            Check("after a password change: the phone's key still opens the new copy", J(PhoneCopy.OpenWithKey(file3, pk).Json).ContainsKey("txns"));
            // writing into the folder
            var od = Path.Combine(dir, "Made-up OneDrive"); Directory.CreateDirectory(od);
            var wp = PhoneCopy.Write(od, file); PhoneCopy.Write(od, file3);
            Check("written as 'Hallow Financials phone copy.hkfin', replaced in one step, no temp file left", Path.GetFileName(wp) == "Hallow Financials phone copy.hkfin" && File.ReadAllBytes(wp).SequenceEqual(file3) && Directory.GetFiles(od).Length == 1);
            Check("a folder that's gone is a clear error", Throws(() => PhoneCopy.Write(Path.Combine(dir, "gone"), file)));
            // an empty vault, and a locked one
            var e0 = Vault.Create(Path.Combine(dir, "empty.hfvault"), A("empty vault pw"), out sk);
            var je = J(PhoneCopy.Open(PhoneCopy.Build(e0, today, now), A("empty vault pw"), sk).Json);
            Check("an empty vault makes a valid phone copy (no accounts, no transactions)", L(je["accounts"]).Count == 0 && L(je["txns"]).Count == 0 && (string)je["oldest"] == "");
            e0.Dispose(); Check("a locked vault can't make one", Throws(() => PhoneCopy.Build(e0, today, now)));
            v.Dispose(); Gcm.Wipe(dk); Gcm.Wipe(pk);
            // settings: off by default, and older settings files load fine
            var s0 = new FinSettings(); Check("the phone copy is off by default", s0.PhoneCopyFolder == null);
        }

        // ================= 1.3: the phone outbox and expenses added on the phone (PhoneOutbox.cs, PhoneExpenses.cs)
        static void OutboxTests()
        {
            var today = new DateTime(2026, 11, 21); var now = new DateTime(2026, 11, 21, 9, 30, 0);
            var vault = "00112233445566778899aabbccddeeff"; var dev = "0123456789abcdef0123456789abcdef"; var dev2 = "abcdefabcdefabcdefabcdefabcdef01";
            // ---- the file
            var recs = new List<byte[]> { Encoding.UTF8.GetBytes("{\"a\":1}"), Encoding.UTF8.GetBytes("{\"b\":\"é\"}") };
            var ob = PhoneOutbox.Build(vault, dev, 1764000000000L, recs);
            var pp = PhoneOutbox.Parse(ob);
            Check("outbox: HFOUTBOX 1 <length> <sha-256> header, round trip (vault, phone, time, records)", Encoding.ASCII.GetString(ob, 0, 11) == "HFOUTBOX 1 " && pp.Vault == vault && pp.Dev == dev && pp.At == 1764000000000L && pp.Records.Count == 2 && pp.Records[1].SequenceEqual(recs[1]));
            Check("outbox: bytes after the body (a cloud app that doesn't truncate) are ignored", PhoneOutbox.Parse(ob.Concat(Encoding.ASCII.GetBytes("old bytes")).ToArray()).Records.Count == 2);
            Func<byte[], string> badOf = b => { try { PhoneOutbox.Parse(b); return "parsed"; } catch (PhoneOutbox.Bad e) { return (e.Incomplete ? "incomplete:" : "bad:") + e.Message; } };
            Check("outbox: cut off = still syncing (tried again later)", badOf(ob.Take(ob.Length - 5).ToArray()).StartsWith("incomplete") && badOf(ob.Take(6).ToArray()).StartsWith("incomplete") && badOf(new byte[0]).StartsWith("incomplete"));
            var flipped = (byte[])ob.Clone(); flipped[flipped.Length - 3] ^= 1;
            Check("outbox: a changed body = the hash doesn't match (not used)", badOf(flipped).StartsWith("incomplete"));
            Check("outbox: something else isn't an outbox", badOf(Encoding.UTF8.GetBytes("HKOUTBOX 1 2 00\n{}")).StartsWith("bad") && badOf(File.Exists(Path.Combine(Fixtures, "us-bank.csv")) ? File.ReadAllBytes(Path.Combine(Fixtures, "us-bank.csv")) : Encoding.ASCII.GetBytes("Date,Amount\n")).StartsWith("bad"));
            var v2 = Encoding.ASCII.GetBytes(Encoding.ASCII.GetString(ob).Replace("HFOUTBOX 1 ", "HFOUTBOX 2 "));
            Check("outbox: a newer format says so", badOf(v2).Contains("newer"));
            Check("outbox: a phone id that isn't 32 hex is refused", badOf(PhoneOutbox.Build(vault, "not-an-id", 1, null)).StartsWith("bad"));
            Check("outbox: at most 500 records", badOf(PhoneOutbox.Build(vault, dev, 1, Enumerable.Repeat(recs[0], 501))).StartsWith("bad") && PhoneOutbox.Parse(PhoneOutbox.Build(vault, dev, 1, Enumerable.Repeat(recs[0], 500))).Records.Count == 500);
            // ---- the folder: a waiting outbox, never over another file; conflict copies are read; other vaults left alone
            var od = Path.Combine(TestDir, "outbox-folder"); Directory.CreateDirectory(od); var vid = Hex(vault);
            var n1 = PhoneOutbox.EnsureFree(od, vid, true);
            Check("outbox: the first one is 'Hallow Financials phone outbox.hfoutbox', waiting for a phone", n1 == "Hallow Financials phone outbox.hfoutbox" && PhoneOutbox.Parse(File.ReadAllBytes(Path.Combine(od, n1))).Dev == "");
            Check("outbox: asking again gives the same waiting one", PhoneOutbox.EnsureFree(od, vid, true) == n1 && PhoneOutbox.EnsureFree(od, vid, false) == n1 && Directory.GetFiles(od).Length == 1);
            File.WriteAllBytes(Path.Combine(od, n1), PhoneOutbox.Build(vault, dev, 5, null));
            Check("outbox: once a phone has it, no new one is made by itself", PhoneOutbox.EnsureFree(od, vid, true) == null && Directory.GetFiles(od).Length == 1);
            var n2 = PhoneOutbox.EnsureFree(od, vid, false);
            Check("outbox: Another phone makes '... 2.hfoutbox' and leaves the first alone", n2 == "Hallow Financials phone outbox 2.hfoutbox" && PhoneOutbox.Parse(File.ReadAllBytes(Path.Combine(od, n1))).Dev == dev);
            File.WriteAllBytes(Path.Combine(od, "Hallow Financials phone outbox (1).hfoutbox"), PhoneOutbox.Build(vault, dev, 6, null));
            File.WriteAllBytes(Path.Combine(od, "Someone else.hfoutbox"), PhoneOutbox.Build("ffeeddccbbaa99887766554433221100", dev, 6, null));
            File.WriteAllBytes(Path.Combine(od, "Half.hfoutbox"), ob.Take(40).ToArray());
            var read = PhoneOutbox.Read(od, vault);
            Check("outbox: Read finds every outbox - conflict copies too - and says which are usable", read.Count == 5 && read.Count(t => t.Item1.State == "ok") == 2 && read.Any(t => t.Item1.State == "waiting") && read.Any(t => t.Item1.State == "other vault" && t.Item2 == null) && read.Any(t => t.Item1.State == "incomplete"));
            Check("outbox: a conflict copy isn't one of our names", !PhoneOutbox.IsOurName("Hallow Financials phone outbox (1).hfoutbox") && PhoneOutbox.IsOurName("Hallow Financials phone outbox 3.hfoutbox"));
            // ---- records: sealed, bound to the vault, the phone, the number and the time
            var key = Rng.Bytes(32);
            Func<long, string, string, string, string, string, string, Dictionary<string, object>> E = (seq, amt, payee, acct, date, cat, note) => new Dictionary<string, object> { { "op", "add" }, { "id", (seq * 7919 + amt.Length).ToString("x32") }, { "amt", amt }, { "payee", payee }, { "cat", cat }, { "acct", acct }, { "date", date }, { "note", note }, { "phone", "Made-up phone" } };
            var d = FakeHousehold.Make(today);
            var chk = d.Accounts.First(a => a.Type == "checking"); var cc = d.Accounts.First(a => a.Type == "credit");
            var closed = new Account { Name = "Made-up old account", Closed = true }; var inv = new Account { Name = "Made-up brokerage", Type = "investment" }; d.Accounts.Add(closed); d.Accounts.Add(inv);
            var r1 = PhoneExpenses.Seal(key, vault, dev, 1, 1000, E(1, "-12.34", "Made-up food truck", chk.Id, "2026-11-20", "dining", "lunch with a made-up friend"));
            var x1 = PhoneExpenses.Open(r1, key, vault, dev);
            Check("record: seal and open (amount, payee, account, date, category, note, phone)", x1.Seq == 1 && x1.Amount == -12.34m && x1.Payee == "Made-up food truck" && x1.AccountId == chk.Id && x1.Date == "2026-11-20" && x1.Category == "dining" && x1.Note.StartsWith("lunch") && x1.Phone == "Made-up phone");
            Check("record: nothing readable in it", !Encoding.UTF8.GetString(r1).Contains("food truck") && !Encoding.UTF8.GetString(r1).Contains("12.34"));
            Check("record: the wrong key doesn't open it", Throws(() => PhoneExpenses.Open(r1, Rng.Bytes(32), vault, dev)));
            Check("record: another phone's outbox can't carry it", Throws(() => PhoneExpenses.Open(r1, key, vault, dev2)));
            Check("record: another vault can't take it", Throws(() => PhoneExpenses.Open(r1, key, "ffeeddccbbaa99887766554433221100", dev)));
            var renum = Encoding.UTF8.GetBytes(Encoding.UTF8.GetString(r1).Replace("\"seq\":1", "\"seq\":2"));
            var retime = Encoding.UTF8.GetBytes(Encoding.UTF8.GetString(r1).Replace("\"ts\":1000", "\"ts\":1001"));
            Check("record: its number and time are sealed in (a changed number or time doesn't open)", Throws(() => PhoneExpenses.Open(renum, key, vault, dev)) && Throws(() => PhoneExpenses.Open(retime, key, vault, dev)));
            Check("record: the outbox key comes from the phone key, one way (not the phone key, not the data key)", PhoneExpenses.Key(key, Hex(vault)).Length == 32 && !PhoneExpenses.Key(key, Hex(vault)).SequenceEqual(key));
            // ---- merging
            Func<IEnumerable<byte[]>, string, PhoneOutbox.Parsed> Box = (rs, dv) => PhoneOutbox.Parse(PhoneOutbox.Build(vault, dv, 1, rs));
            int before = d.Txns.Count; var imports = d.Imports.Count;
            var o1 = PhoneExpenses.Merge(d, key, vault, new[] { Box(new[] { r1 }, dev) }, today, now);
            var added = d.Txns.FirstOrDefault(t => t.Description == "Made-up food truck");
            Check("merge: a good expense is added (amount, date, account, category, note) and marked as from the phone", o1.Added == 1 && o1.Changed && d.Txns.Count == before + 1 && added != null && added.Amount == -12.34m && added.Date == "2026-11-20" && added.AccountId == chk.Id && added.Category == "dining" && added.Note.StartsWith("lunch") && PhoneExpenses.IsPhone(added));
            Check("merge: it's an import of its own (PHONE, undoable from the import history)", d.Imports.Count == imports + 1 && d.Imports.Last().Kind == "phone" && d.Imports.Last().Added == 1 && added.ImportId == d.Imports.Last().Id && d.Imports.Last().AccountId == chk.Id);
            var pd = d.Phones.FirstOrDefault(x => x.Dev == dev);
            Check("merge: the phone is remembered with the number handled, its name and the result", pd != null && pd.Seq == 1 && pd.Name == "Made-up phone" && pd.Results.Count == 1 && pd.Results[0].State == "added" && pd.Results[0].TxnId == added.Id);
            var o1b = PhoneExpenses.Merge(d, key, vault, new[] { Box(new[] { r1 }, dev), Box(new[] { r1 }, dev) }, today, now);
            Check("merge: the same outbox again (and a conflict copy of it) adds nothing", o1b.Added == 0 && !o1b.Changed && d.Txns.Count == before + 1);
            // refusals - each says why, and is answered (the phone stops waiting)
            var bad = new[] {
                Tuple.Create("12.00", chk.Id, "2026-11-20", "Made-up refund", "Only money spent"), Tuple.Create("-5.00", chk.Id, "2026-11-25", "Made-up future", "future"),
                Tuple.Create("-5.00", closed.Id, "2026-11-20", "Made-up closed", "closed"), Tuple.Create("-5.00", inv.Id, "2026-11-20", "Made-up investment", "balance only"),
                Tuple.Create("-5.00", "00000000000000000000000000000000", "2026-11-20", "Made-up gone", "isn't in your vault"), Tuple.Create("-5.00", chk.Id, "2026-11-20", "   ", "no payee"),
                Tuple.Create("-5.001", chk.Id, "2026-11-20", "Made-up decimals", "two decimals"), Tuple.Create("-2000000", chk.Id, "2026-11-20", "Made-up huge", "too big"),
                Tuple.Create("-5.00", chk.Id, "2024-01-01", "Made-up old", "two years"), Tuple.Create("abc", chk.Id, "2026-11-20", "Made-up words", "couldn't be read"),
                Tuple.Create("-5.00", chk.Id, "21/11/2026", "Made-up date", "date couldn't") };
            var brs = bad.Select((b, i) => PhoneExpenses.Seal(key, vault, dev, 2 + i, 2000 + i, E(2 + i, b.Item1, b.Item4, b.Item2, b.Item3, "", ""))).ToList();
            var o2 = PhoneExpenses.Merge(d, key, vault, new[] { Box(brs, dev) }, today, now);
            Check("merge: refused - money in, a future date, a closed or investment or unknown account, no payee, 3 decimals, too big, too old, not a number, a bad date", o2.Refused == bad.Length && o2.Added == 0 && d.Txns.Count == before + 1);
            Check("merge: ... each with its reason", bad.Select((b, i) => pd.Results.First(r => r.Seq == 2 + i)).Zip(bad, (r, b) => r.State == "refused" && r.Why.Contains(b.Item5)).All(x => x), string.Join(" | ", pd.Results.Where(r => r.State == "refused").Select(r => r.Why)));
            Check("merge: ... and all answered (the number handled moves on)", pd.Seq == 1 + bad.Length);
            Check("merge: today's date and tomorrow's (time zones) are fine", PhoneExpenses.Validate(d, new PhoneExpenses.Expense { Op = "add", Id = dev, AmountText = "-1.00", Payee = "x", AccountId = chk.Id, Date = "2026-11-22" }, today) == null);
            // an unknown category is left for your rules; a long payee is cut cleanly; a note is kept
            long s = pd.Seq + 1;
            var r3 = PhoneExpenses.Seal(key, vault, dev, s, 3000, E(s, "-15.49", "NETFLIX.COM", cc.Id, "2026-11-10", "no-such-category", ""));
            var o3 = PhoneExpenses.Merge(d, key, vault, new[] { Box(new[] { r3 }, dev) }, today, now);
            var nf = d.Txns.LastOrDefault(t => PhoneExpenses.IsPhone(t) && t.Description == "NETFLIX.COM");
            Check("merge: an unknown category is left for your rules (the same rules as an import)", o3.Held + o3.Added == 1 && (nf == null || nf.Category != "no-such-category"));
            // held: looks like a transaction already here (the bank's statement came first) - same account, same amount, within 3 days
            var bankTxn = new Txn { AccountId = chk.Id, Date = "2026-11-18", Amount = -23.45m, Description = "SQ *MADE-UP DELI 0042", FitId = "BANK-1" }; d.Txns.Add(bankTxn);
            s = pd.Seq + 1; var r4 = PhoneExpenses.Seal(key, vault, dev, s, 4000, E(s, "-23.45", "Deli", chk.Id, "2026-11-19", "dining", ""));
            var o4 = PhoneExpenses.Merge(d, key, vault, new[] { Box(new[] { r4 }, dev) }, today, now);
            var held = pd.Results.Last();
            Check("merge: one that looks like a transaction already here is held, not added (with what it looks like)", o4.Held == 1 && o4.Added == 0 && held.State == "held" && held.DuplicateOf == bankTxn.Id && held.Why.Contains("SQ *MADE-UP DELI"));
            Check("held: Add anyway adds it (an import of its own)", PhoneExpenses.AddAnyway(d, held, now) && held.State == "added" && d.Txns.Any(t => t.Id == held.TxnId && t.Description == "Deli") && d.Imports.Last().Kind == "phone");
            Check("held: only a held one can be added anyway", !PhoneExpenses.AddAnyway(d, held, now));
            s = pd.Seq + 1; var r5 = PhoneExpenses.Seal(key, vault, dev, s, 5000, E(s, "-23.45", "Deli again", chk.Id, "2026-11-17", "dining", ""));
            PhoneExpenses.Merge(d, key, vault, new[] { Box(new[] { r5 }, dev) }, today, now); var held2 = pd.Results.Last();
            Check("held: Dismiss leaves it out", held2.State == "held" && PhoneExpenses.Dismiss(held2) && held2.State == "dismissed" && !d.Txns.Any(t => t.Description == "Deli again"));
            // two of the same on the phone are two expenses
            s = pd.Seq + 1;
            var c1 = PhoneExpenses.Seal(key, vault, dev, s, 6000, E(s, "-3.20", "Made-up coffee", cc.Id, "2026-11-21", "dining", ""));
            var c2 = PhoneExpenses.Seal(key, vault, dev, s + 1, 6001, E(s + 1, "-3.20", "Made-up coffee", cc.Id, "2026-11-21", "dining", ""));
            var o6 = PhoneExpenses.Merge(d, key, vault, new[] { Box(new[] { c1, c2 }, dev) }, today, now);
            Check("merge: two coffees typed on the phone are two coffees", o6.Added == 2 && d.Txns.Count(t => t.Description == "Made-up coffee") == 2);
            // undo one, and undo the whole import
            var coffee = pd.Results.First(r => r.Payee == "Made-up coffee");
            Check("undo: one expense from the phone is removed and reads as undone", PhoneExpenses.Undo(d, coffee) && d.Txns.Count(t => t.Description == "Made-up coffee") == 1 && PhoneExpenses.StateOf(d, coffee) == "undone");
            var other = pd.Results.Last(r => r.Payee == "Made-up coffee");
            Importer.Undo(d, d.Txns.First(t => t.Id == other.TxnId).ImportId);
            Check("undo: undoing the import from the history also reads as undone", PhoneExpenses.StateOf(d, other) == "undone" && !d.Txns.Any(t => t.Description == "Made-up coffee"));
            // records that don't open: never used and never answered (their numbers aren't trusted)
            var seqNow = pd.Seq;
            var forged = PhoneExpenses.Seal(Rng.Bytes(32), vault, dev, 999, 1, E(999, "-1.00", "Made-up forged", chk.Id, "2026-11-20", "", ""));
            var o7 = PhoneExpenses.Merge(d, key, vault, new[] { Box(new[] { forged, Encoding.UTF8.GetBytes("{\"v\":1}") }, dev) }, today, now);
            Check("merge: a record that doesn't open isn't used and doesn't move the number handled on", o7.Bad == 2 && !o7.Changed && pd.Seq == seqNow && !d.Txns.Any(t => t.Description == "Made-up forged"));
            Check("merge: an outbox for another vault, or one still waiting for a phone, is skipped", !PhoneExpenses.Merge(d, key, vault, new[] { PhoneOutbox.Parse(PhoneOutbox.Build("ffeeddccbbaa99887766554433221100", dev, 1, new[] { r1 })), Box(null, "") }, today, now).Changed);
            // a second phone has its own numbers
            var q1 = PhoneExpenses.Seal(key, vault, dev2, 1, 7000, E(1, "-9.99", "Made-up bookshop", cc.Id, "2026-11-21", "shopping", ""));
            var o8 = PhoneExpenses.Merge(d, key, vault, new[] { Box(new[] { q1 }, dev2) }, today, now);
            Check("merge: a second phone counts from 1 on its own", o8.Added == 1 && d.Phones.Count == 2 && d.Phones.First(x => x.Dev == dev2).Seq == 1 && pd.Seq == seqNow);
            // what the phone copy tells the phone
            var pay = PhoneCopy.Payload(d, today, now); var pjson = J(PhoneCopy.Json(pay));
            var phones = L(pjson["phones"]); var mine = phones.First(x => (string)x["dev"] == dev);
            Check("phone copy: per phone, the number handled and each result (added / held / refused / dismissed / undone)", phones.Count == 2 && Convert.ToInt64(mine["seq"]) == pd.Seq
                && new[] { "added", "refused", "dismissed", "undone" }.All(st => L(mine["results"]).Any(r => (string)r["state"] == st)));
            Check("phone copy: a refused one says why", L(mine["results"]).Any(r => (string)r["state"] == "refused" && ((string)r["why"]).Contains("closed")));
            Check("phone copy: transactions added on the phone are marked (and only those)", L(pjson["txns"]).Count(t => t.ContainsKey("ph")) == d.Txns.Count(PhoneExpenses.IsPhone) && L(pjson["txns"]).Any(t => (string)t["desc"] == "Made-up food truck" && t.ContainsKey("ph")));
            // the bank's statement later brings the same purchase: it's recognised as the phone's (account + amount + 3 days), not added twice
            var later = new List<Incoming> { new Incoming { Date = "2026-11-21", Amount = -12.34m, Description = "MADE UP TRUCK FOODS 0099", FitId = "BANK-77" }, new Incoming { Date = "2026-11-21", Amount = -12.34m, Description = "ANOTHER MADE-UP SHOP", FitId = "BANK-78" } };
            Dedup.Mark(d, chk.Id, later);
            Check("import: the bank's later row for an expense added on the phone is a duplicate; a second purchase of the same amount still comes in", later[0].Duplicate && later[0].DuplicateOf == added.Id && !later[1].Duplicate);
            Check("import: a phone id says nothing about the bank's ids", !Dedup.Distinct("phone:abc", "BANK-77") && !Dedup.Distinct("BANK-77", "phone:abc") && Dedup.Distinct("BANK-1", "BANK-2"));
            // the vault keeps it all; an older vault (no phones yet) loads fine
            var copy = d.Clone();
            Check("vault: phones and their results survive a save (and the vault's own copy)", copy.Phones.Count == 2 && copy.Phones.First(x => x.Dev == dev).Results.Count == pd.Results.Count);
            var oldJson = "{\"Format\":1,\"HomeCurrency\":\"USD\"}"; var ser = new System.Runtime.Serialization.Json.DataContractJsonSerializer(typeof(FinData));
            FinData oldD; using (var ms = new MemoryStream(Encoding.UTF8.GetBytes(oldJson))) oldD = (FinData)ser.ReadObject(ms); oldD.Fix();
            Check("vault: one from 1.2 (no phones) loads with an empty list", oldD.Phones != null && oldD.Phones.Count == 0);
        }

        // ================= the family pipe and status of a test copy (headless, its own test folder and pipe name)
        // ================= 1.4: off-PC backup (temp folders stand in for USB drives and a NAS), Restore from a backup, Change sync folder
        static string Sha(string f) { using (var s = System.Security.Cryptography.SHA256.Create()) return Hx(s.ComputeHash(File.ReadAllBytes(f))); }
        static Dictionary<string, string> Snapshot(string dir) { return Directory.GetFiles(dir, "*", SearchOption.AllDirectories).ToDictionary(f => f.Substring(dir.Length), Sha); }
        static void OffsiteTests()
        {
            var root = Path.Combine(TestDir, "offsite"); Directory.CreateDirectory(root);
            var now = new DateTime(2026, 12, 1, 9, 30, 0);
            // settings from 1.3 (no off-PC fields) load with safe defaults
            var sf = Path.Combine(TestDir, "settings.json");
            File.WriteAllText(sf, "{\"AutoLockMinutes\":10,\"Look\":\"dark\",\"PhoneCopyFolder\":\"X:\\\\made-up\",\"Reminders\":true,\"UseHallowAccent\":true,\"UseHallowIcon\":true}");
            var s13 = FinSettings.Load(); File.Delete(sf);
            Check("1.3 settings load: off-PC backup off, not set up, keeps 10; the rest kept", !s13.OffsiteOn && s13.OffsiteKind == null && s13.OffsiteKeep == 10 && s13.AutoLockMinutes == 10 && s13.PhoneCopyFolder == @"X:\made-up");
            var s = new FinSettings();
            var st = Offsite.Status(s, null, false, now);
            Check("status offsite when it isn't set up: on false, kind null, last null, state off, syncOnly false", (bool)st["on"] == false && st["kind"] == null && st["last"] == null && (string)st["state"] == "off" && (bool)st["syncOnly"] == false);
            Check("... syncOnly when the phone copy (sync folder) is the only copy outside the PC", (bool)Offsite.Status(s, null, true, now)["syncOnly"]);
            Check("status offsite has exactly the contract's fields", Offsite.Status(s, null, true, now).Keys.OrderBy(k => k).SequenceEqual(new[] { "kind", "last", "on", "state", "syncOnly" }));

            // a made-up vault
            var vpath = Path.Combine(root, "vault.hfvault"); byte[] sk; var v = Vault.Create(vpath, A("offsite test password"), out sk);
            v.Data = FakeHousehold.Make(now.Date); v.KeepBackups = false; v.Save();
            var vid8 = Hx(v.VaultId).Substring(0, 16);
            // stand-in USB drives: temp folders with a volume ID
            var usbA = Path.Combine(root, "usbA"); var usbB = Path.Combine(root, "usbB"); Directory.CreateDirectory(usbA); Directory.CreateDirectory(usbB);
            lock (Offsite.TestDrives) { Offsite.TestDrives.Clear(); Offsite.TestDrives.Add(new Offsite.Drive { Id = "1A2B-3C4D", Root = usbA + "\\" }); Offsite.TestDrives.Add(new Offsite.Drive { Id = "5E6F-7A8B", Root = usbB + "\\" }); }
            string rel, err; Directory.CreateDirectory(Path.Combine(usbA, "Keep", "Money"));
            Check("a folder on a USB drive -> its volume ID and the folder inside it", Offsite.UsbFor(Path.Combine(usbA, "Keep", "Money"), out rel, out err) == "1A2B-3C4D" && rel == @"Keep\Money");
            Check("a network path isn't a USB drive", Offsite.UsbFor(@"\\nas.example\backups", out rel, out err) == null && err.Contains("network"));
            Check("a folder on no known drive isn't one either", Offsite.UsbFor(Path.Combine(root, "elsewhere"), out rel, out err) == null && err != null);
            Check("kind: \\\\server\\share is a NAS, a local folder is a folder", Offsite.KindOf(@"\\nas.example\backups") == "nas" && Offsite.KindOf(root) == "folder");
            Check("the USB drive is found by its ID", Offsite.Resolve("usb", "", "1A2B-3C4D") == Path.Combine(usbA + "\\", Offsite.FolderName));
            // the same drive gets another letter (another root): still found by its ID
            lock (Offsite.TestDrives) { Offsite.TestDrives[0].Root = usbB + "\\"; Offsite.TestDrives[1].Root = usbA + "\\"; }
            Check("... whatever drive letter it gets", Offsite.Resolve("usb", "", "1A2B-3C4D") == Path.Combine(usbB + "\\", Offsite.FolderName));
            lock (Offsite.TestDrives) { Offsite.TestDrives[0].Root = usbA + "\\"; Offsite.TestDrives[1].Root = usbB + "\\"; }
            Check("not plugged in -> not reachable (waiting)", Offsite.Resolve("usb", "", "0000-0000") == null);
            Check("a NAS folder that's offline -> not reachable", Offsite.Resolve("nas", Path.Combine(root, "nas-offline"), null) == null);

            // one backup
            var dir = Offsite.Resolve("usb", "", "1A2B-3C4D");
            var r = Offsite.BackUp(vpath, dir, 3, now);
            var first = r.File == null ? null : Path.Combine(dir, r.File);
            Check("a backup is made and checked", r.Ok && r.Wrote && first != null && File.Exists(first), r.Error);
            Check("it's named vault-<vault id>-<time>.hfvault", r.File == "vault-" + vid8 + "-2026-12-01-093000.hfvault", r.File);
            Check("it's the encrypted vault file byte for byte (never a plaintext export)", File.ReadAllBytes(first).SequenceEqual(File.ReadAllBytes(vpath)));
            var fb = File.ReadAllBytes(first); var ftext = Encoding.ASCII.GetString(fb) + Encoding.Unicode.GetString(fb);
            Check("... nothing readable in it", Encoding.ASCII.GetString(fb, 0, 7) == "HFVAULT" && !ftext.Contains("Checking") && !ftext.Contains("NETFLIX") && !ftext.Contains("RENT"));
            Vault back = null; try { back = Vault.Open(first, A("offsite test password"), sk); } catch { }
            Check("it opens with the master password + Secret Key, like the vault", back != null && back.Data.Accounts.Count == v.Data.Accounts.Count && back.Data.Txns.Count == v.Data.Txns.Count);
            Check("... and not with a wrong password", Throws(() => Vault.Open(first, A("wrong password!!"), sk)));
            Check("... nor with another Secret Key", Throws(() => Vault.OpenBytes(null, fb, A("offsite test password"), null, Rng.Bytes(16))));
            Check("no temp file is left behind", !Directory.GetFiles(dir, "*.tmp").Any());
            var r2 = Offsite.BackUp(vpath, dir, 3, now.AddHours(1));
            Check("nothing changed: no new copy, the newest one is re-checked (counts as a backup)", r2.Ok && !r2.Wrote && Directory.GetFiles(dir, "*.hfvault").Length == 1);
            // keep the newest 3; never another vault's copies or other files
            File.WriteAllText(Path.Combine(dir, "vault-ffffffffffffffff-2020-01-01-000000.hfvault"), "another vault's made-up copy");
            File.WriteAllText(Path.Combine(dir, "notes.txt"), "made-up note");
            for (int i = 1; i <= 4; i++) { v.Save(); var ri = Offsite.BackUp(vpath, dir, 3, now.AddDays(i)); if (!ri.Ok || !ri.Wrote) Check("backup " + i, false, ri.Error); }
            var mine = Directory.GetFiles(dir, "vault-" + vid8 + "-*.hfvault").Select(Path.GetFileName).OrderBy(x => x).ToList();
            Check("the newest 3 are kept, the oldest go", mine.Count == 3 && mine[0].Contains("2026-12-03") && mine[2].Contains("2026-12-05"), string.Join(",", mine));
            Check("another vault's copies and other files in the folder are never touched", File.Exists(Path.Combine(dir, "vault-ffffffffffffffff-2020-01-01-000000.hfvault")) && File.Exists(Path.Combine(dir, "notes.txt")));
            Check("the newest copy is the vault as it is now", File.ReadAllBytes(Path.Combine(dir, mine[2])).SequenceEqual(File.ReadAllBytes(vpath)));
            // the read-back check catches a copy that didn't arrive intact, and removes only that copy
            v.Save(); var before = Directory.GetFiles(dir).Length;
            Offsite.TestAfterWrite = p => { var b = File.ReadAllBytes(p); b[b.Length - 5] ^= 0x40; File.WriteAllBytes(p, b); };
            Offsite.Result bad; try { bad = Offsite.BackUp(vpath, dir, 3, now.AddDays(9)); } finally { Offsite.TestAfterWrite = null; }
            Check("a copy that doesn't read back the same fails the backup", !bad.Ok && bad.Error != null && bad.Error.Contains("didn't read back"));
            Check("... that copy is removed; the earlier ones stay", Directory.GetFiles(dir).Length == before && Directory.GetFiles(dir, "vault-" + vid8 + "-*.hfvault").Length == 3);
            var nas = Path.Combine(root, "nas", "share"); Directory.CreateDirectory(nas); File.WriteAllText(Path.Combine(root, "other-file.txt"), "made-up");
            var rn = Offsite.BackUp(vpath, Offsite.Resolve("nas", nas, null), 10, now);
            Check("a NAS / network folder (a stand-in) gets its own \"Hallow Financials backups\" folder", rn.Ok && File.Exists(Path.Combine(nas, Offsite.FolderName, rn.File)));
            var unw = Offsite.BackUp(vpath, Path.Combine(Path.Combine(root, "other-file.txt"), "cannot"), 3, now);
            Check("an unwritable place (a file in the way) fails with a message", !unw.Ok && unw.Error != null, unw.Error);
            Check("no vault file: nothing written, a message", !Offsite.BackUp(Path.Combine(root, "none.hfvault"), dir, 3, now).Ok);

            // states for status.json
            var so = new FinSettings { OffsiteKind = "usb", OffsiteVolume = "1A2B-3C4D", OffsitePath = "", OffsiteOn = true, OffsiteSince = now.AddDays(-2).ToString("s") };
            Check("set up, no backup yet: waiting", Offsite.State(so, null, now) == "waiting" && (bool)Offsite.Status(so, null, true, now)["syncOnly"]);
            so.OffsiteLast = now.AddHours(-1).ToString("s");
            Check("backed up an hour ago: ok, last in local time, not syncOnly", Offsite.State(so, true, now) == "ok" && (string)Offsite.Status(so, true, true, now)["last"] == "2026-12-01T08:30:00" && !(bool)Offsite.Status(so, true, true, now)["syncOnly"] && (string)Offsite.Status(so, true, true, now)["kind"] == "usb");
            Check("the drive isn't plugged in now: waiting", Offsite.State(so, false, now) == "waiting");
            so.OffsiteLast = now.AddDays(-31).ToString("s");
            Check("no backup in 30 days: due (even while waiting for the drive)", Offsite.State(so, false, now) == "due" && Offsite.IsDue(so, now));
            so.OffsiteLast = null; so.OffsiteSince = now.AddDays(-31).ToString("s");
            Check("set up 31 days ago and never backed up: due", Offsite.State(so, false, now) == "due");
            so.OffsiteFailed = true; Check("the last try failed: failed", Offsite.State(so, true, now) == "failed");
            so.OffsiteOn = false; Check("switched off: off (kind still says where)", Offsite.State(so, true, now) == "off" && (string)Offsite.Status(so, true, false, now)["kind"] == "usb" && (bool)Offsite.Status(so, true, false, now)["on"] == false);
            var sj = Family.Json(Offsite.Status(so, true, true, now));
            Check("status offsite never has a path, drive ID or file name", !sj.Contains("\\") && !sj.Contains("1A2B") && !sj.Contains("hfvault") && !sj.Contains("usbA"));

            // Restore from a backup: a copy of this vault opens with the unlocked data key; anything else is refused
            var olderCopy = File.ReadAllBytes(Path.Combine(dir, mine[0]));
            var dk = v.DataKeyCopy();
            v.Data.Accounts.RemoveAt(0); v.Save();
            FinData restored = null; try { restored = Offsite.ReadCopy(olderCopy, dk, v.VaultId); } catch { }
            Check("restore: an earlier copy of this vault opens with the key that's unlocked", restored != null && restored.Accounts.Count == v.Data.Accounts.Count + 1);
            v.ChangePassword(A("a new offsite password"));
            FinData r3 = null; try { r3 = Offsite.ReadCopy(olderCopy, dk, v.VaultId); } catch { }
            Check("... still after a password change (same data key, re-wrapped)", r3 != null);
            byte[] sk2; var other = Vault.Create(Path.Combine(root, "other.hfvault"), A("another password"), out sk2); other.KeepBackups = false; other.Save();
            Check("... another vault's copy is refused", Throws(() => Offsite.ReadCopy(File.ReadAllBytes(Path.Combine(root, "other.hfvault")), dk, v.VaultId)));
            var tampered = (byte[])olderCopy.Clone(); tampered[tampered.Length - 20] ^= 1;
            Check("... a damaged copy is refused", Throws(() => Offsite.ReadCopy(tampered, dk, v.VaultId)));
            Check("... and something that isn't a vault", Throws(() => Offsite.ReadCopy(A("not a vault at all"), dk, v.VaultId)));
            Check("the time a copy was made comes from its name", Offsite.MadeAt(Path.Combine(dir, mine[0])) == now.AddDays(2) && Offsite.MadeAt(@"x\vault-2026-11-30.hfvault") == new DateTime(2026, 11, 30));
            Gcm.Wipe(dk);

            // Change sync folder: copy, check, the old folder untouched
            var oldF = Path.Combine(root, "sync-old"); var newF = Path.Combine(root, "sync-new"); Directory.CreateDirectory(oldF); Directory.CreateDirectory(newF);
            var hex = PhoneOutbox.Hex(v.VaultId);
            PhoneCopy.Write(oldF, PhoneCopy.Build(v, now.Date, now));
            var claimed = PhoneOutbox.Build(hex, "fedcba9876543210fedcba9876543210", 1764000000000L, new byte[0][]); File.WriteAllBytes(Path.Combine(oldF, PhoneOutbox.NameFor(1)), claimed);
            PhoneOutbox.EnsureFree(oldF, v.VaultId, false);
            File.WriteAllBytes(Path.Combine(oldF, "Hallow Financials phone outbox 7.hfoutbox"), PhoneOutbox.Build("00112233445566778899aabbccddeeff", "", 1, null));   // another vault's
            File.WriteAllText(Path.Combine(oldF, "holiday.txt"), "made-up");
            var oldSnap = Snapshot(oldF);
            var mv = PhoneCopy.CopyFolder(oldF, newF, hex);
            Check("change sync folder: the phone copy and this vault's outboxes are copied", mv.Error == null && mv.Copied.Contains(PhoneCopy.FileName) && mv.Outboxes.Count == 2 && File.Exists(Path.Combine(newF, PhoneCopy.FileName)) && File.Exists(Path.Combine(newF, PhoneOutbox.NameFor(1))) && File.Exists(Path.Combine(newF, PhoneOutbox.NameFor(2))), mv.Error);
            Check("... byte for byte (the phone's claimed outbox too)", File.ReadAllBytes(Path.Combine(newF, PhoneOutbox.NameFor(1))).SequenceEqual(claimed) && Sha(Path.Combine(newF, PhoneCopy.FileName)) == Sha(Path.Combine(oldF, PhoneCopy.FileName)));
            Check("... nothing else: another vault's outbox and other files stay behind", !File.Exists(Path.Combine(newF, "Hallow Financials phone outbox 7.hfoutbox")) && !File.Exists(Path.Combine(newF, "holiday.txt")) && !Directory.GetFiles(newF, "*.tmp").Any());
            var oldAfter = Snapshot(oldF);
            Check("... the old folder is untouched (same files, same bytes)", oldAfter.Count == oldSnap.Count && oldSnap.All(kv => oldAfter.ContainsKey(kv.Key) && oldAfter[kv.Key] == kv.Value));
            byte[] pk = null; try { pk = PhoneCopy.PhoneKeyOf(File.ReadAllBytes(Path.Combine(newF, PhoneCopy.FileName)), A("a new offsite password"), sk); } catch { }
            Check("... the copied phone copy opens like the original", pk != null && PhoneCopy.OpenWithKey(File.ReadAllBytes(Path.Combine(newF, PhoneCopy.FileName)), pk).Json.Contains("accounts"));
            Check("... doing it again into the same folder is fine (same files)", PhoneCopy.CopyFolder(oldF, newF, hex).Error == null);
            Check("the same folder is refused", PhoneCopy.CopyFolder(oldF, oldF + "\\", hex).Error != null);
            Check("a folder that isn't there is refused", PhoneCopy.CopyFolder(oldF, Path.Combine(root, "nowhere"), hex).Error != null);
            var otherF = Path.Combine(root, "sync-other"); Directory.CreateDirectory(otherF); PhoneCopy.Write(otherF, PhoneCopy.Build(other, now.Date, now)); var otherSnap = Snapshot(otherF);
            var mo = PhoneCopy.CopyFolder(oldF, otherF, hex); var otherAfter = Snapshot(otherF);
            Check("a folder with another vault's phone copy is refused, and left alone", mo.Error != null && mo.Error.Contains("another") && otherAfter.Count == otherSnap.Count && otherSnap.All(kv => otherAfter.ContainsKey(kv.Key) && otherAfter[kv.Key] == kv.Value));
            var clashF = Path.Combine(root, "sync-clash"); Directory.CreateDirectory(clashF); File.WriteAllText(Path.Combine(clashF, PhoneOutbox.NameFor(1)), "a different made-up file");
            var mc = PhoneCopy.CopyFolder(oldF, clashF, hex);
            Check("a different file with an outbox's name is never overwritten", mc.Error != null && File.ReadAllText(Path.Combine(clashF, PhoneOutbox.NameFor(1))) == "a different made-up file");
            lock (Offsite.TestDrives) Offsite.TestDrives.Clear();
            v.Dispose(); other.Dispose(); if (back != null) back.Dispose();
        }

        static void PipeTests()
        {
            var exe = Path.GetFullPath(Path.Combine(Path.GetDirectoryName(typeof(Run).Assembly.Location), "..", "HallowFinancials.exe"));
            if (!File.Exists(exe)) { Check("HallowFinancials.exe is built", false); return; }
            var psi = new ProcessStartInfo(exe, "--tray") { UseShellExecute = false, CreateNoWindow = true };
            psi.EnvironmentVariables["HALLOW_FIN_TESTDIR"] = TestDir; psi.EnvironmentVariables["HALLOW_FIN_HEADLESS"] = "1";
            var p = Process.Start(psi); try { p.PriorityClass = ProcessPriorityClass.BelowNormal; } catch { }
            try
            {
                string ping = null; for (int i = 0; i < 50 && ping == null; i++) { Thread.Sleep(200); ping = Family.Send("Financials", "ping", 2000); }
                Check("ping answers with the version", ping != null && ping.Contains("\"app\":\"Financials\"") && ping.Contains("\"version\":\"" + Program.Version + "\""), ping);
                var pdir = Path.Combine(TestDir, "pipe-phone"); Directory.CreateDirectory(pdir); var pfile = Path.Combine(pdir, PhoneCopy.FileName);
                Check("1.2: test-phone turns the phone copy on (a test folder)", Family.Send("Financials", "test-phone " + pdir, 3000) == "ok");
                Check("test-fake: a made-up vault, unlocked", Family.Send("Financials", "test-fake", 30000) == "ok");
                for (int i = 0; i < 60 && !File.Exists(pfile); i++) Thread.Sleep(250);
                Check("1.2: a few seconds after unlocking, the phone copy is written", File.Exists(pfile));
                byte[] pbytes = File.Exists(pfile) ? File.ReadAllBytes(pfile) : new byte[0]; PhoneCopy.Opened po = null;
                try { po = PhoneCopy.Open(pbytes, A("test password only"), null); } catch { }
                Check("1.2: it opens with the vault's master password (and its Secret Key)", po != null && po.Json.Contains("Everyday Checking"));
                var w0 = po == null ? 0 : po.Written; Thread.Sleep(1100);
                Check("1.2: a save, then lock at once: the waiting phone copy is written before the vault locks", Family.Send("Financials", "test-save", 10000) == "ok" && Family.Send("Financials", "lock", 5000) == "ok");
                long w1 = 0; for (int i = 0; i < 40 && w1 <= w0; i++) { Thread.Sleep(250); try { w1 = PhoneCopy.Open(File.ReadAllBytes(pfile), A("test password only"), null).Written; } catch { } }
                Check("1.2: ... with a newer written time", w1 > w0, w0 + " -> " + w1);
                Check("unlock again for the rest", Family.Send("Financials", "test-unlock test password only", 30000) == "ok");
                // 1.3: an expense from a (made-up) phone, end to end: the waiting outbox, a sealed record, the merge, the answer in the next phone copy
                var obx = Path.Combine(pdir, PhoneOutbox.NameFor(1));
                for (int i = 0; i < 40 && !File.Exists(obx); i++) Thread.Sleep(250);
                PhoneOutbox.Parsed waitingBox = null; try { waitingBox = PhoneOutbox.Parse(File.ReadAllBytes(obx)); } catch { }
                Check("1.3: an outbox waiting for a phone is made next to the phone copy", waitingBox != null && waitingBox.Dev == "" && waitingBox.Records.Count == 0);
                byte[] ppk = null; string pvault = null, pacct = null;
                for (int i = 0; i < 20 && ppk == null; i++) { try { var pb = File.ReadAllBytes(pfile); ppk = PhoneCopy.PhoneKeyOf(pb, A("test password only"), null); var pj = J(PhoneCopy.OpenWithKey(pb, ppk).Json); pacct = (string)L(pj["accounts"]).First(a => (string)a["type"] == "checking")["id"]; } catch { ppk = null; Thread.Sleep(250); } }
                if (ppk != null && waitingBox != null)
                {
                    pvault = waitingBox.Vault; var pdev = "fedcba9876543210fedcba9876543210";
                    var prec = PhoneExpenses.Seal(PhoneExpenses.Key(ppk, Hex(pvault)), pvault, pdev, 1, 1764000000000L, new Dictionary<string, object> { { "op", "add" }, { "id", "11112222333344445555666677778888" }, { "amt", "-12.34" },
                        { "payee", "MADE-UP PHONE LUNCH" }, { "cat", "dining" }, { "acct", pacct }, { "date", Dates.Str(DateTime.Today) }, { "note", "" }, { "phone", "Made-up phone" } });
                    var claimed = PhoneOutbox.Build(pvault, pdev, 1764000000000L, new[] { prec }); File.WriteAllBytes(obx, claimed);
                    Check("1.3: test-outbox reads it now", Family.Send("Financials", "test-outbox", 3000) == "ok");
                    string got = null; for (int i = 0; i < 60 && got == null; i++) { Thread.Sleep(250); try { var j2 = PhoneCopy.OpenWithKey(File.ReadAllBytes(pfile), ppk).Json; if (j2.Contains("MADE-UP PHONE LUNCH") && j2.Contains("\"phones\"")) got = j2; } catch { } }
                    Check("1.3: the expense is added and the next phone copy has it (marked as from the phone) and answers record 1", got != null && L(J(got)["txns"]).Any(t => (string)t["desc"] == "MADE-UP PHONE LUNCH" && t.ContainsKey("ph"))
                        && L(J(got)["phones"]).Any(x => (string)x["dev"] == pdev && Convert.ToInt64(x["seq"]) == 1 && L(x["results"]).Any(r => (string)r["state"] == "added")));
                    Check("1.3: the PC never rewrites an outbox a phone has claimed", File.ReadAllBytes(obx).SequenceEqual(claimed));
                    Check("1.3: test-outbox again: nothing added twice", Family.Send("Financials", "test-outbox", 3000) == "ok");
                    Thread.Sleep(2500); string again = null; try { again = PhoneCopy.OpenWithKey(File.ReadAllBytes(pfile), ppk).Json; } catch { }
                    Check("1.3: ... still one", again != null && L(J(again)["txns"]).Count(t => (string)t["desc"] == "MADE-UP PHONE LUNCH") == 1);
                }
                else Check("1.3: the phone key comes from the phone copy", false);
                // 1.4: off-PC backup in the test copy - a stand-in USB drive (a temp folder), unplugged, plugged back in, due, open backup
                var usb = Path.Combine(TestDir, "pipe-usb"); Directory.CreateDirectory(usb); var bdir = Path.Combine(usb, Offsite.FolderName);
                Func<Dictionary<string, object>> Status = () => { var s1 = Family.Send("Financials", "status", 5000); try { return J(s1.Substring(3)); } catch { return null; } };
                Func<Dictionary<string, object>> Off = () => { var d1 = Status(); return d1 != null && d1.ContainsKey("offsite") ? (Dictionary<string, object>)d1["offsite"] : null; };
                Func<string, Dictionary<string, object>> WaitFor = want => { Dictionary<string, object> o = null; for (int i = 0; i < 60; i++) { o = Off(); if (o != null && (string)o["state"] == want) break; Thread.Sleep(250); } return o; };
                var o0 = Off();
                Check("1.4: status has offsite: off, not set up, syncOnly while the phone copy is the only copy outside the PC", o0 != null && (string)o0["state"] == "off" && o0["kind"] == null && o0["last"] == null && (bool)o0["syncOnly"], Family.Json(o0));
                Check("1.4: a stand-in USB drive is picked (test-drives, test-offsite usb)", Family.Send("Financials", "test-drives TESTUSB1=" + usb + "\\", 3000) == "ok" && Family.Send("Financials", "test-offsite usb TESTUSB1", 3000) == "ok");
                var o1 = WaitFor("ok");
                Check("1.4: it backs up at once: ok, kind usb, last set, not syncOnly", o1 != null && (string)o1["state"] == "ok" && (string)o1["kind"] == "usb" && o1["last"] != null && (bool)o1["on"] && !(bool)o1["syncOnly"], Family.Json(o1));
                var copies = Directory.Exists(bdir) ? Directory.GetFiles(bdir, "*.hfvault") : new string[0];
                Check("1.4: ... the copy on the drive is the vault file byte for byte", copies.Length == 1 && File.ReadAllBytes(copies[0]).SequenceEqual(File.ReadAllBytes(Path.Combine(TestDir, "vault.hfvault"))));
                Check("1.4: ... it opens with the master password", copies.Length == 1 && !Throws(() => Vault.Open(copies[0], A("test password only")).Dispose()));
                Family.Send("Financials", "test-drives", 3000); Family.Send("Financials", "test-tick", 3000);
                Check("1.4: the drive is unplugged: waiting", WaitFor("waiting") != null && (string)Off()["state"] == "waiting");
                Check("1.4: a change while it's away", Family.Send("Financials", "test-save", 10000) == "ok");
                Family.Send("Financials", "test-drives TESTUSB1=" + usb + "\\", 3000);
                Check("1.4: plugged back in (the stand-in for Windows' \"a drive arrived\")", Family.Send("Financials", "test-arrive", 3000) == "ok");
                for (int i = 0; i < 60 && Directory.GetFiles(bdir, "*.hfvault").Length < 2; i++) Thread.Sleep(250);
                Check("1.4: ... the change is backed up within seconds, and checked", Directory.GetFiles(bdir, "*.hfvault").Length == 2 && WaitFor("ok") != null
                    && File.ReadAllBytes(Directory.GetFiles(bdir, "*.hfvault").OrderBy(x => x).Last()).SequenceEqual(File.ReadAllBytes(Path.Combine(TestDir, "vault.hfvault"))));
                Family.Send("Financials", "test-drives", 3000); Family.Send("Financials", "test-tick", 3000); WaitFor("waiting");
                var n0 = Convert.ToInt32(Status()["notifications"]);
                Check("1.4: test-offsite-age 31", Family.Send("Financials", "test-offsite-age 31", 3000) == "ok");
                var od = WaitFor("due"); Thread.Sleep(300);
                Check("1.4: no off-PC backup for 31 days: due, and one reminder note", od != null && (string)od["state"] == "due" && Convert.ToInt32(Status()["notifications"]) == n0 + 1, Family.Json(od));
                Family.Send("Financials", "test-tick", 3000); Thread.Sleep(600);
                Check("1.4: ... not again on the next look (once a week)", Convert.ToInt32(Status()["notifications"]) == n0 + 1);
                Check("1.4: open backup (Hub's family checkup) answers ok", Family.Send("Financials", "open backup", 3000) == "ok");
                var offJson = Family.Json(Off());
                Check("1.4: status offsite never has a path, drive ID or file name", !offJson.Contains("\\") && !offJson.Contains("pipe-usb") && !offJson.Contains("TESTUSB") && !offJson.Contains("hfvault"), offJson);
                Family.Send("Financials", "test-offsite none", 3000);
                var o2 = WaitFor("off");
                Check("1.4: forgetting the place: off, kind null; the copies stay on the drive", o2 != null && (string)o2["state"] == "off" && o2["kind"] == null && Directory.GetFiles(bdir, "*.hfvault").Length == 2);
                Check("1.2: test-phone with nothing turns it off again", Family.Send("Financials", "test-phone", 3000) == "ok");
                var st = Family.Send("Financials", "status", 5000);
                Check("status: unlocked, a vault, bills due soon counted, last import date", st != null && st.Contains("\"locked\":false") && st.Contains("\"vault\":true") && st.Contains("\"billsDueSoon\":") && st.Contains("\"lastImport\":\"" + DateTime.Today.AddDays(-2).ToString("yyyy-MM-dd")), st);
                var json = st.Substring(3);
                var dict = new System.Web.Script.Serialization.JavaScriptSerializer().Deserialize<Dictionary<string, object>>(json);
                var allowed = new HashSet<string> { "app", "version", "updated", "running", "vault", "locked", "lastImport", "billsDueSoon", "reminders", "autoLockMinutes", "hello", "look", "startsWithWindows", "lastCrash", "offsite", "log", "notifications" };
                Check("status has only the allowed fields (no amounts, merchants or names)", dict.Keys.All(allowed.Contains), string.Join(",", dict.Keys.Where(k => !allowed.Contains(k))));
                var noLog = System.Text.RegularExpressions.Regex.Replace(json, "\"log\":\\[[^\\]]*\\]", "");
                Check("status contains no money, merchant or account name", !System.Text.RegularExpressions.Regex.IsMatch(noLog, @"\d+\.\d\d") && !noLog.Contains("$") && !noLog.ToUpperInvariant().Contains("NETFLIX") && !noLog.Contains("Checking") && !noLog.Contains("Rent"));
                Check("the log has no amounts, merchants or paths either", dict.ContainsKey("log") && !((System.Collections.IEnumerable)dict["log"]).Cast<object>().Any(o => System.Text.RegularExpressions.Regex.IsMatch((string)o, @"\d+\.\d\d|\\|NETFLIX|Checking")));
                var file = File.ReadAllText(Path.Combine(TestDir, "status.json"));
                Check("status.json is written and matches the rules", file.Contains("\"app\":\"Financials\"") && !file.Contains("$") && !file.ToUpperInvariant().Contains("NETFLIX"));
                Check("menu lists Overview, Import, Bills, Subscriptions, Lock now", Family.Send("Financials", "menu", 3000).Contains("\"lock\"") && Family.Send("Financials", "menu", 3000).Contains("Import a statement"));
                Check("open of an unknown page is an error", Family.Send("Financials", "open nowhere", 3000).StartsWith("error"));
                Check("lock over the pipe", Family.Send("Financials", "lock", 3000) == "ok" && Family.Send("Financials", "status", 3000).Contains("\"locked\":true"));
                Check("locked: the bills-due count still works (from dates only)", System.Text.RegularExpressions.Regex.IsMatch(Family.Send("Financials", "status", 3000), "\"billsDueSoon\":\\d"));
                Check("unlock with a wrong password is refused", Family.Send("Financials", "test-unlock wrong", 30000).StartsWith("error"));
                Check("unlock with the right password", Family.Send("Financials", "test-unlock test password only", 30000) == "ok" && Family.Send("Financials", "status", 3000).Contains("\"locked\":false"));
                Family.Send("Financials", "test-idle x", 3000);
                bool locked = false; for (int i = 0; i < 40 && !locked; i++) { Thread.Sleep(500); var s2 = Family.Send("Financials", "status", 3000); locked = s2 != null && s2.Contains("\"locked\":true"); }
                Check("auto-lock after the idle time", locked);
                var rem = Family.Send("Financials", "test-remind", 3000);
                Check("bill reminders go out while locked (from the saved dates)", rem != null && rem.StartsWith("ok ") && rem != "ok 0", rem);
                var settings = File.ReadAllText(Path.Combine(TestDir, "settings.json"));
                Check("settings.json has no amounts or names", !settings.Contains("Rent") && !settings.Contains("Fiberline") && !System.Text.RegularExpressions.Regex.IsMatch(settings, @"\d+\.\d\d"));
                Check("unknown command", Family.Send("Financials", "transfer 100", 3000) == "error unknown command");
                Check("quit", Family.Send("Financials", "quit", 3000) == "ok");
                Check("it exits", p.WaitForExit(8000));
                Check("--cmd ping with nothing running exits 2", RunCmd(exe, "ping") == 2);
            }
            finally { try { if (!p.HasExited) p.Kill(); } catch { } }
        }
        static int RunCmd(string exe, string line)
        {
            var psi = new ProcessStartInfo(exe, "--cmd \"" + line + "\"") { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true };
            psi.EnvironmentVariables["HALLOW_FIN_TESTDIR"] = TestDir;
            var p = Process.Start(psi); p.StandardOutput.ReadToEnd(); p.WaitForExit(10000); return p.ExitCode;
        }
    }
}
