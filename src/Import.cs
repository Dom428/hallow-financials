// Hallow Financials - bringing statements in: CSV (with a column-mapping wizard remembered per bank), OFX / QFX (both the old SGML
// flavour and the XML one - parsed here, no library), and the duplicate check across imports (FITID first, then date + amount +
// description, fuzzy). Files are only read; nothing is sent anywhere. The app never asks for or keeps a bank password.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace HallowFinancials
{
    // one row on its way in (before it becomes a Txn)
    public class Incoming
    {
        public string Date = "", Description = "", Memo = "", FitId = "", Type = "";
        public decimal Amount; public decimal? Balance;
        public bool Duplicate; public string DuplicateOf;   // set by Dedup
        public string Problem;                               // a row that couldn't be read (shown, never imported)
        public string Category = "";                         // 1.5: the category column (a name or id), "" = none
        public List<SplitPart> Parts;                        // 1.5: lines with the same Split id joined: each part (Category = the name from the file)
    }
    public class Statement
    {
        public string AccountId = "", AccountType = "", Currency = "", BankId = "", Org = "";   // AccountId here = the masked number from the file
        public decimal? LedgerBalance; public string LedgerDate = "";
        public List<Incoming> Rows = new List<Incoming>();
    }

    // ================= CSV
    public static class Csv
    {
        public static string ReadText(string path)
        {
            var b = File.ReadAllBytes(path);
            if (b.Length >= 3 && b[0] == 0xEF && b[1] == 0xBB && b[2] == 0xBF) return Encoding.UTF8.GetString(b, 3, b.Length - 3);
            if (b.Length >= 2 && b[0] == 0xFF && b[1] == 0xFE) return Encoding.Unicode.GetString(b, 2, b.Length - 2);
            try { return new UTF8Encoding(false, true).GetString(b); } catch { return Encoding.GetEncoding(1252).GetString(b); }
        }
        public static char GuessDelimiter(string text)
        {
            var lines = text.Split('\n').Where(l => l.Trim().Length > 0).Take(10).ToList();
            char best = ','; int bestScore = -1;
            foreach (var d in new[] { ',', ';', '\t', '|' })
            {
                var counts = lines.Select(l => Split(l.TrimEnd('\r'), d).Count).ToList();
                if (counts.Count == 0) continue;
                int mode = counts.GroupBy(c => c).OrderByDescending(g => g.Count()).First().Key;
                int score = mode > 1 ? counts.Count(c => c == mode) * 10 + mode : 0;
                if (score > bestScore) { bestScore = score; best = d; }
            }
            return best;
        }
        // one line -> fields (quotes, doubled quotes inside quotes)
        public static List<string> Split(string line, char d)
        {
            var r = new List<string>(); var sb = new StringBuilder(); bool q = false;
            for (int i = 0; i < line.Length; i++)
            {
                char c = line[i];
                if (q) { if (c == '"') { if (i + 1 < line.Length && line[i + 1] == '"') { sb.Append('"'); i++; } else q = false; } else sb.Append(c); }
                else if (c == '"') q = true;
                else if (c == d) { r.Add(sb.ToString().Trim()); sb.Clear(); }
                else sb.Append(c);
            }
            r.Add(sb.ToString().Trim());
            return r;
        }
        // the whole file -> rows (a quoted field may span lines)
        public static List<List<string>> Parse(string text, char d)
        {
            var rows = new List<List<string>>(); var cur = new StringBuilder(); bool q = false;
            foreach (var raw in text.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n'))
            {
                if (cur.Length > 0) cur.Append('\n'); cur.Append(raw);
                foreach (var c in raw) if (c == '"') q = !q;
                if (q) continue;
                var line = cur.ToString(); cur.Clear();
                if (line.Trim().Length == 0) continue;
                rows.Add(Split(line, d));
            }
            if (cur.Length > 0 && cur.ToString().Trim().Length > 0) rows.Add(Split(cur.ToString(), d));
            return rows;
        }
        public static string Signature(List<string> header) { return string.Join("|", header.Select(h => Regex.Replace(h.ToLowerInvariant(), "[^a-z0-9]", ""))); }

        static int Find(List<string> h, params string[] names)
        {
            for (int i = 0; i < h.Count; i++) { var x = Regex.Replace(h[i].ToLowerInvariant(), "[^a-z ]", "").Trim(); foreach (var n in names) if (x == n) return i; }
            foreach (var n in names) for (int i = 0; i < h.Count; i++) if (h[i].ToLowerInvariant().Contains(n)) return i;
            return -1;
        }
        // the wizard's first guess from the header row and the data
        public static CsvMapping Guess(List<List<string>> rows, char delimiter)
        {
            var m = new CsvMapping { Delimiter = delimiter };
            if (rows.Count == 0) return m;
            var h = rows[0];
            // a header row has no dates or amounts in it
            m.HasHeader = h.Any(x => x.Length > 0) && !h.Any(x => x.Length > 0 && (LooksNumber(x) || DetectDateFormat(new[] { x }) != null));
            if (m.HasHeader)
            {
                m.Signature = Signature(h);
                m.Date = Find(h, "date", "transaction date", "posted date", "posting date", "booking date", "value date", "trans date", "datum", "buchungstag", "fecha", "data");
                m.Description = Find(h, "description", "payee", "merchant", "details", "narrative", "name", "transaction", "reference", "empf", "verwendungszweck", "buchungstext", "beschreibung", "libell", "concepto");
                m.Memo = Find(h, "memo", "notes", "additional info");
                if (m.Description == m.Date) m.Description = -1;
                if (m.Memo == m.Description) m.Memo = -1;
                m.Debit = Find(h, "debit", "withdrawal", "withdrawals", "money out", "paid out", "debit amount", "outflow", "soll", "ausgang", "dbit");
                m.Credit = Find(h, "credit", "deposit", "deposits", "money in", "paid in", "credit amount", "inflow", "haben", "eingang");
                m.Amount = Find(h, "amount", "value", "transaction amount", "amt", "betrag", "montant", "importe");
                if (m.Amount == m.Debit || m.Amount == m.Credit) m.Amount = -1;
                if (m.Debit >= 0 && m.Credit >= 0) m.Amount = -1; else { m.Debit = -1; m.Credit = -1; }
                m.Balance = Find(h, "balance", "running balance", "available balance", "saldo", "solde");
                // 1.5: a category column (the CSV export writes names) and the export's Split column (lines with the same id are one transaction)
                var cc = Find(h, "category", "kategorie", "categorie"); if (cc >= 0 && cc != m.Description && cc != m.Memo) m.Category = cc;
                var sc = Find(h, "split", "split id"); if (sc >= 0 && sc != m.Description && sc != m.Memo && sc != cc) m.Split = sc;
            }
            var data = m.HasHeader ? rows.Skip(1).ToList() : rows;
            if (m.Date < 0) m.Date = FirstColumn(data, s => DetectDateFormat(new[] { s }) != null);
            if (m.Amount < 0 && m.Debit < 0)
            {
                for (int c = (data.Count > 0 ? data[0].Count : 0) - 1; c >= 0; c--)
                    if (c != m.Date && data.Take(20).All(r => c < r.Count && (r[c].Length == 0 || LooksNumber(r[c])))) { if (m.Balance == c) continue; m.Amount = c; break; }
            }
            if (m.Description < 0)
            {
                int best = -1, len = 0;
                for (int c = 0; c < (data.Count > 0 ? data[0].Count : 0); c++)
                {
                    if (c == m.Date || c == m.Amount || c == m.Balance || c == m.Debit || c == m.Credit) continue;
                    int l = data.Take(20).Sum(r => c < r.Count ? r[c].Length : 0); if (l > len) { len = l; best = c; }
                }
                m.Description = best;
            }
            var amountSamples = data.Take(50).SelectMany(r => new[] { m.Amount, m.Debit, m.Credit, m.Balance }.Where(c => c >= 0 && c < r.Count).Select(c => r[c])).ToList();
            m.DecimalComma = amountSamples.Count(s => Regex.IsMatch(s, @",\d{2}\s*(-|\))?$")) > amountSamples.Count(s => Regex.IsMatch(s, @"\.\d{2}\s*(-|\))?$"));
            if (m.Date >= 0) m.DateFormat = DetectDateFormat(data.Where(r => m.Date < r.Count).Select(r => r[m.Date])) ?? "";
            return m;
        }
        static bool LooksNumber(string s) { return Regex.IsMatch(s.Trim(), @"^[(+\-]?[$\u20AC\u00A3]?\s*-?[\d.,]+\)?(\s*(CR|DR|-))?$", RegexOptions.IgnoreCase) && s.Any(char.IsDigit); }
        static int FirstColumn(List<List<string>> data, Func<string, bool> test)
        {
            if (data.Count == 0) return -1;
            for (int c = 0; c < data[0].Count; c++) if (data.Take(10).All(r => c < r.Count && test(r[c]))) return c;
            return -1;
        }

        public static readonly string[] DateFormats = { "yyyy-MM-dd", "MM/dd/yyyy", "dd/MM/yyyy", "M/d/yyyy", "d/M/yyyy", "dd.MM.yyyy", "d.M.yyyy", "yyyyMMdd", "dd-MM-yyyy", "MM-dd-yyyy",
            "dd MMM yyyy", "d MMM yyyy", "dd-MMM-yyyy", "d-MMM-yyyy", "MMM d, yyyy", "MMM dd, yyyy", "yyyy/MM/dd", "MM/dd/yy", "dd/MM/yy", "M/d/yy", "d/M/yy" };
        // the first format that reads EVERY non-empty sample (so 03/04 vs 04/03 is settled by a day over 12 somewhere in the file);
        // MM/dd comes before dd/MM when both fit - the wizard shows it and you can change it
        public static string DetectDateFormat(IEnumerable<string> samples)
        {
            var list = samples.Select(s => (s ?? "").Trim()).Where(s => s.Length > 0).Take(400).ToList(); if (list.Count == 0) return null;
            foreach (var f in DateFormats) { DateTime d; if (list.All(s => DateTime.TryParseExact(Clip(s), f, CultureInfo.InvariantCulture, DateTimeStyles.AllowWhiteSpaces, out d))) return f; }
            return null;
        }
        static string Clip(string s) { var i = s.IndexOf(' '); return i > 0 && Regex.IsMatch(s, @"^\d{4}-\d{2}-\d{2}[ T]") ? s.Substring(0, i) : (s.Contains("T") && Regex.IsMatch(s, @"^\d{4}-\d{2}-\d{2}T") ? s.Substring(0, 10) : s); }
        public static string ParseDate(string s, string format)
        {
            DateTime d; s = Clip((s ?? "").Trim());
            if (!string.IsNullOrEmpty(format) && DateTime.TryParseExact(s, format, CultureInfo.InvariantCulture, DateTimeStyles.AllowWhiteSpaces, out d)) return Dates.Str(d);
            var f = DetectDateFormat(new[] { s }); if (f != null && DateTime.TryParseExact(s, f, CultureInfo.InvariantCulture, DateTimeStyles.AllowWhiteSpaces, out d)) return Dates.Str(d);
            return null;
        }

        // rows -> incoming transactions with this mapping
        public static List<Incoming> Read(List<List<string>> rows, CsvMapping m)
        {
            var list = new List<Incoming>(); var groups = new Dictionary<string, Incoming>();
            foreach (var r in m.HasHeader ? rows.Skip(1) : rows)
            {
                Func<int, string> F = c => c >= 0 && c < r.Count ? r[c] : "";
                var x = new Incoming();
                if (r.All(v => v.Trim().Length == 0)) continue;
                x.Date = ParseDate(F(m.Date), m.DateFormat);
                x.Description = F(m.Description).Trim(); x.Memo = F(m.Memo).Trim();
                decimal a = 0, deb, cred; bool ok;
                if (m.Debit >= 0 || m.Credit >= 0)
                {
                    bool hd = Money.TryParse(F(m.Debit), m.DecimalComma, out deb), hc = Money.TryParse(F(m.Credit), m.DecimalComma, out cred);
                    ok = hd || hc; a = (hc ? Math.Abs(cred) : 0) - (hd ? Math.Abs(deb) : 0);
                }
                else ok = Money.TryParse(F(m.Amount), m.DecimalComma, out a);
                if (m.Flip) a = -a;
                x.Amount = a;
                decimal bal; if (m.Balance >= 0 && Money.TryParse(F(m.Balance), m.DecimalComma, out bal)) x.Balance = bal;
                if (x.Date == null) { x.Date = ""; x.Problem = "the date \"" + F(m.Date) + "\" couldn't be read"; }
                else if (!ok) x.Problem = "no amount";
                x.Category = m.Category.HasValue ? F(m.Category.Value).Trim() : "";
                // 1.5: the export's split lines: the first one stands for the transaction, the others are added to it as parts
                var sid = m.Split.HasValue ? F(m.Split.Value).Trim() : "";
                if (sid.Length > 0)
                {
                    Incoming head;
                    if (groups.TryGetValue(sid, out head))
                    {
                        head.Parts.Add(new SplitPart { Category = x.Category, Amount = x.Amount }); head.Amount += x.Amount;
                        if (head.Problem == null && x.Problem != null) head.Problem = x.Problem;
                        continue;
                    }
                    x.Parts = new List<SplitPart> { new SplitPart { Category = x.Category, Amount = x.Amount } }; groups[sid] = x;
                }
                list.Add(x);
            }
            foreach (var x in list) if (x.Parts != null && x.Parts.Count < 2) { x.Category = x.Parts[0].Category; x.Parts = null; }
            return list;
        }
        public static CsvMapping Remembered(FinData d, List<string> header)
        {
            var sig = Signature(header); return d.Mappings.FirstOrDefault(m => m.Signature == sig && m.HasHeader);
        }
    }

    // ================= OFX / QFX
    public static class Ofx
    {
        public class Node
        {
            public string Name; public string Value; public List<Node> Kids = new List<Node>();
            public Node Child(string n) { return Kids.FirstOrDefault(k => k.Name == n); }
            public string Val(string n) { var c = Child(n); return c == null ? null : c.Value; }
            public IEnumerable<Node> All(string n) { foreach (var k in Kids) { if (k.Name == n) yield return k; foreach (var x in k.All(n)) yield return x; } }
        }
        public static bool Looks(string text) { return text != null && Regex.IsMatch(text, "<OFX>", RegexOptions.IgnoreCase); }

        // both flavours: SGML (OFX 1.x - leaf tags are often never closed) and XML (OFX 2.x). Tag names are case-insensitive.
        public static Node Parse(string text)
        {
            int start = text.IndexOf("<OFX>", StringComparison.OrdinalIgnoreCase);
            if (start < 0) throw new FormatException("This isn't an OFX / QFX file (no <OFX> in it).");
            var body = text.Substring(start);
            body = Regex.Replace(body, @"<!--.*?-->", "", RegexOptions.Singleline);
            var root = new Node { Name = "#root" }; var stack = new List<Node> { root };
            var tokens = Regex.Matches(body, @"<(/?)([A-Za-z0-9._]+)\s*>([^<]*)");
            for (int i = 0; i < tokens.Count; i++)
            {
                var t = tokens[i]; bool close = t.Groups[1].Value == "/"; var name = t.Groups[2].Value.ToUpperInvariant(); var val = Decode(t.Groups[3].Value.Trim());
                if (close)
                {
                    int at = stack.FindLastIndex(n => n.Name == name);
                    if (at > 0) stack.RemoveRange(at, stack.Count - at);   // closing an aggregate (and anything left open inside it)
                    continue;                                              // a leaf's own closing tag (XML / tidy SGML): nothing to do
                }
                var node = new Node { Name = name };
                stack[stack.Count - 1].Kids.Add(node);
                if (val.Length > 0) node.Value = val;   // a leaf: <TRNAMT>-12.50 (closed or not)
                else
                {
                    // empty text: an aggregate - unless the very next token closes this same tag (an empty leaf like <MEMO></MEMO>)
                    if (i + 1 < tokens.Count && tokens[i + 1].Groups[1].Value == "/" && tokens[i + 1].Groups[2].Value.ToUpperInvariant() == name) { node.Value = ""; i++; continue; }
                    stack.Add(node);
                }
            }
            var ofx = root.Child("OFX"); if (ofx == null) throw new FormatException("The OFX file has no <OFX> section.");
            return ofx;
        }
        static string Decode(string s) { return s.Replace("&lt;", "<").Replace("&gt;", ">").Replace("&quot;", "\"").Replace("&apos;", "'").Replace("&nbsp;", " ").Replace("&amp;", "&"); }

        // "20251103120000.000[-5:EST]" -> 2025-11-03
        public static string Date(string s)
        {
            if (string.IsNullOrEmpty(s) || s.Length < 8) return null; DateTime d;
            return DateTime.TryParseExact(s.Substring(0, 8), "yyyyMMdd", CultureInfo.InvariantCulture, DateTimeStyles.None, out d) ? Dates.Str(d) : null;
        }
        static decimal? Amount(string s)
        {
            if (string.IsNullOrEmpty(s)) return null; decimal v; var t = s.Trim();
            bool comma = Regex.IsMatch(t, @",\d{1,2}$") && !t.Contains(".");
            return Money.TryParse(t, comma, out v) ? v : (decimal?)null;
        }
        public static string MaskOf(string acct) { var a = new string((acct ?? "").Where(char.IsLetterOrDigit).ToArray()); return a.Length <= 4 ? a : a.Substring(a.Length - 4); }

        public static List<Statement> Statements(string text)
        {
            var ofx = Parse(text); var list = new List<Statement>();
            var org = ofx.All("FI").Select(f => f.Val("ORG")).FirstOrDefault(o => !string.IsNullOrEmpty(o)) ?? "";
            foreach (var rs in ofx.All("STMTRS").Concat(ofx.All("CCSTMTRS")))
            {
                var st = new Statement { Org = org, Currency = rs.Val("CURDEF") ?? "" };
                var from = rs.Child("BANKACCTFROM") ?? rs.Child("CCACCTFROM");
                if (from != null) { st.AccountId = MaskOf(from.Val("ACCTID")); st.AccountType = rs.Name == "CCSTMTRS" ? "credit" : (from.Val("ACCTTYPE") ?? "").ToLowerInvariant(); st.BankId = from.Val("BANKID") ?? ""; }
                else st.AccountType = rs.Name == "CCSTMTRS" ? "credit" : "";
                var lb = rs.Child("LEDGERBAL"); if (lb != null) { st.LedgerBalance = Amount(lb.Val("BALAMT")); st.LedgerDate = Date(lb.Val("DTASOF")) ?? ""; }
                var tl = rs.Child("BANKTRANLIST");
                if (tl != null)
                    foreach (var t in tl.Kids.Where(k => k.Name == "STMTTRN"))
                    {
                        var x = new Incoming { Type = t.Val("TRNTYPE") ?? "", FitId = t.Val("FITID") ?? "" };
                        x.Date = Date(t.Val("DTPOSTED")) ?? Date(t.Val("DTUSER")) ?? "";
                        var a = Amount(t.Val("TRNAMT"));
                        var name = t.Val("NAME") ?? ""; var payee = t.Child("PAYEE"); if (name.Length == 0 && payee != null) name = payee.Val("NAME") ?? "";
                        var memo = t.Val("MEMO") ?? "";
                        x.Description = name.Length > 0 ? name : memo; x.Memo = name.Length > 0 && memo != name ? memo : "";
                        if (x.Date.Length == 0) x.Problem = "no date";
                        else if (a == null) x.Problem = "no amount";
                        else x.Amount = a.Value;
                        st.Rows.Add(x);
                    }
                list.Add(st);
            }
            if (list.Count == 0) throw new FormatException("No bank or credit card statement in this OFX file (investment statements aren't read - add an Investment account and type its balance).");
            return list;
        }
    }

    // ================= duplicates
    public static class Dedup
    {
        // marks rows already in the account: the same FITID, or the same amount within 3 days with a similar description. Each
        // existing transaction can only match one incoming row, so two real coffees on one day both come in.
        public static int Mark(FinData d, string accountId, List<Incoming> rows)
        {
            foreach (var r in rows) { r.Duplicate = false; r.DuplicateOf = null; }
            var existing = d.Txns.Where(t => t.AccountId == accountId).ToList();
            var used = new HashSet<string>(); int n = 0;
            var byFit = existing.Where(t => t.FitId.Length > 0).GroupBy(t => t.FitId).ToDictionary(g => g.Key, g => g.First());
            foreach (var r in rows.Where(r => r.Problem == null))
            {
                Txn hit = null;
                if (r.FitId.Length > 0 && byFit.TryGetValue(r.FitId, out hit) && used.Contains(hit.Id)) hit = null;
                if (hit == null)
                {
                    var rd = Dates.Parse(r.Date);
                    // 1.3: an expense added on the phone matches on account + amount + 3 days alone (what you typed rarely reads like the bank's text)
                    hit = existing.Where(t => !used.Contains(t.Id) && t.Amount == r.Amount && Math.Abs((t.When - rd).TotalDays) <= 3
                                            && !Distinct(t.FitId, r.FitId) && (PhoneExpenses.IsPhone(t) || Similar(t.Description, r.Description) >= 0.5))
                        .OrderBy(t => Math.Abs((t.When - rd).TotalDays)).ThenByDescending(t => Similar(t.Description, r.Description)).FirstOrDefault();
                }
                if (hit != null) { r.Duplicate = true; r.DuplicateOf = hit.Id; used.Add(hit.Id); n++; }
            }
            return n;
        }
        // two different ids from the same source (both from the bank's files, or both from SimpleFIN) = two different transactions;
        // ids from different sources say nothing, so date + amount + description decide
        public static bool Distinct(string a, string b)
        {
            if (string.IsNullOrEmpty(a) || string.IsNullOrEmpty(b) || a == b) return false;
            if (a.StartsWith(PhoneExpenses.FitPrefix) || b.StartsWith(PhoneExpenses.FitPrefix)) return false;   // 1.3: a phone expense's id says nothing about the bank's
            return a.StartsWith("sfin:") == b.StartsWith("sfin:");
        }
        // 0..1: how alike two bank descriptions are (the merchant names, then their words)
        public static double Similar(string a, string b)
        {
            var ka = Categorizer.MerchantKey(a); var kb = Categorizer.MerchantKey(b);
            if (ka.Length > 0 && ka == kb) return 1;
            var na = Norm(a); var nb = Norm(b);
            if (na.Length == 0 && nb.Length == 0) return 1;
            if (na.Length > 0 && nb.Length > 0 && (na.Contains(nb) || nb.Contains(na))) return 0.9;
            var wa = new HashSet<string>(na.Split(' ').Where(w => w.Length > 1)); var wb = new HashSet<string>(nb.Split(' ').Where(w => w.Length > 1));
            if (wa.Count == 0 || wb.Count == 0) return 0;
            double j = (double)wa.Intersect(wb).Count() / wa.Union(wb).Count();
            double lev = 1.0 - (double)Lev(na, nb) / Math.Max(na.Length, nb.Length);
            return Math.Max(j, lev);
        }
        static string Norm(string s) { return Regex.Replace(Regex.Replace((s ?? "").ToLowerInvariant(), "[^a-z0-9 ]", " "), @"\s+", " ").Trim(); }
        static int Lev(string a, string b)
        {
            if (a.Length > 80) a = a.Substring(0, 80); if (b.Length > 80) b = b.Substring(0, 80);
            var p = new int[b.Length + 1]; var c = new int[b.Length + 1];
            for (int j = 0; j <= b.Length; j++) p[j] = j;
            for (int i = 1; i <= a.Length; i++)
            {
                c[0] = i;
                for (int j = 1; j <= b.Length; j++) c[j] = Math.Min(Math.Min(c[j - 1] + 1, p[j] + 1), p[j - 1] + (a[i - 1] == b[j - 1] ? 0 : 1));
                var t = p; p = c; c = t;
            }
            return p[b.Length];
        }
    }

    // ================= putting it in the vault
    public static class Importer
    {
        public class Result { public int Added, Duplicates, Problems, Transfers; public string ImportId; }
        // adds the rows that aren't duplicates or problems to the account, sorts them with your rules, finds transfers, keeps a record
        public static Result Commit(FinData d, string accountId, List<Incoming> rows, string kind, decimal? ledger, string ledgerDate)
        {
            var res = new Result(); var rec = new ImportRecord { When = DateTime.Now.ToString("s"), Kind = kind, AccountId = accountId };
            res.ImportId = rec.Id;
            var added = new List<Txn>();
            foreach (var r in rows)
            {
                if (r.Problem != null) { res.Problems++; continue; }
                if (r.Duplicate) { res.Duplicates++; continue; }
                var t = new Txn { AccountId = accountId, Date = r.Date, Amount = r.Amount, Description = r.Description ?? "", Memo = r.Memo ?? "", FitId = r.FitId ?? "", ImportId = rec.Id };
                // 1.5: a category from the file (a known name) and the export's splits come back as they were
                var cat = Splits.CategoryId(d, r.Category);
                if (cat.Length > 0 && cat != "transfers") { t.Category = cat; t.CatSource = "import"; }
                if (r.Parts != null && r.Parts.Count > 1)
                {
                    var parts = r.Parts.Select(p => new SplitPart { Category = Splits.CategoryId(d, p.Category), Amount = p.Amount }).ToList();
                    if (Splits.Check(t.Amount, parts) == null) { t.Splits = parts; t.Category = Splits.Biggest(parts); t.CatSource = Splits.Source; }
                }
                d.Txns.Add(t); added.Add(t);
            }
            Categorizer.Apply(d, added);
            res.Transfers = Transfers.Detect(d);
            var acct = d.AccountById(accountId);
            if (acct != null)
            {
                // a known balance: the file's ledger balance, or the balance column of the newest CSV row
                if (ledger == null) { var withBal = rows.Where(r => r.Problem == null && r.Balance.HasValue && r.Date.Length > 0).OrderBy(r => r.Date).LastOrDefault(); if (withBal != null) { ledger = withBal.Balance; ledgerDate = withBal.Date; } }
                if (ledger.HasValue && !string.IsNullOrEmpty(ledgerDate)) SetCheckpoint(acct, ledgerDate, ledger.Value, kind);
            }
            rec.Added = res.Added = added.Count; rec.Duplicates = res.Duplicates;
            d.Imports.Add(rec); if (d.Imports.Count > 500) d.Imports.RemoveAt(0);
            return res;
        }
        public static void SetCheckpoint(Account a, string date, decimal balance, string source)
        {
            a.Checkpoints.RemoveAll(c => c.Date == date);
            a.Checkpoints.Add(new Checkpoint { Date = date, Balance = balance, Source = source });
            a.Checkpoints = a.Checkpoints.OrderBy(c => c.Date).ToList();
            if (a.Checkpoints.Count > 400) a.Checkpoints.RemoveAt(0);
        }
        // removes everything one import brought in
        public static int Undo(FinData d, string importId)
        {
            var gone = d.Txns.Where(t => t.ImportId == importId).ToList();
            foreach (var t in gone) if (t.TransferId != null) Transfers.Unpair(d, t);
            d.Txns.RemoveAll(t => t.ImportId == importId);
            d.Imports.RemoveAll(i => i.Id == importId);
            return gone.Count;
        }
    }
}
