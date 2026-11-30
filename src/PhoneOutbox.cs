// Hallow Financials 1.3 - the phone outbox: ONE file per phone in the phone copy folder, for cloud apps that only let Android apps open
// single files (OneDrive's and Google Drive's Android apps can't hand out a folder - Hallow Keys 2.21 / Hallow Keys for Android 1.4 learned
// that, and this is the same design). When the phone copy is on, this PC makes an empty outbox next to it ("waiting for a phone"); Hallow
// Financials for Android 1.2 picks that one file once (read + write) and from then on rewrites the whole file with every expense it hasn't
// seen this PC handle yet - sealed records (PhoneExpenses.cs), one after the other. This PC reads every outbox while the vault is unlocked
// and merges the records (PhoneExpenses.Merge); it NEVER rewrites, renames or deletes an outbox a phone has claimed - the phone owns it and
// drops records once a phone copy says this PC handled them.
//
// The file (UTF-8):   HFOUTBOX 1 <body length in bytes> <SHA-256 of the body, hex>\n<body>
//   body  {"kind":"hallow-financials-phone-outbox","v":1,"vault":<vault id hex>,"dev":<the phone's id, or "" = waiting for a phone>,
//          "at":<ms UTC>,"records":["<a sealed record, its JSON as text>", ...]}
// The header's length and hash let a reader tell a half-synced file (too short / wrong hash: "still syncing", tried again next round) from a
// good one, and let a phone whose cloud app doesn't truncate on write leave old bytes after the body (they're ignored). Cloud conflict copies
// of an outbox ("... (1).hfoutbox", "...-DESKTOP-ABC.hfoutbox") are read too: records are grouped by the phone that wrote them and the same
// number is only used once. Nothing in the header is secret: the records are sealed and hold the phone's id, number and time in their AAD,
// so a file can't move records to another phone or vault. (Hallow Financials for Android's OutboxFile.kt makes the same bytes.)
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Web.Script.Serialization;

namespace HallowFinancials
{
    public static class PhoneOutbox
    {
        public const string Ext = ".hfoutbox", BaseName = "Hallow Financials phone outbox", Kind = "hallow-financials-phone-outbox", Magic = "HFOUTBOX";
        public const int MaxBytes = 4 * 1024 * 1024, MaxRecords = 500, MaxFiles = 20;
        static readonly JavaScriptSerializer js = new JavaScriptSerializer { MaxJsonLength = MaxBytes * 2, RecursionLimit = 10 };

        public class Parsed { public string Vault = "", Dev = ""; public long At; public List<byte[]> Records = new List<byte[]>(); }
        public class Bad : Exception { public bool Incomplete; public Bad(string m, bool incomplete) : base(m) { Incomplete = incomplete; } }

        // ---- the format
        public static byte[] Build(string vaultHex, string dev, long atMs, IEnumerable<byte[]> records)
        {
            var body = new Dictionary<string, object> { { "kind", Kind }, { "v", 1 }, { "vault", vaultHex }, { "dev", dev ?? "" }, { "at", atMs },
                { "records", (records ?? new byte[0][]).Select(r => (object)Encoding.UTF8.GetString(r)).ToList() } };
            var b = Encoding.UTF8.GetBytes(js.Serialize(body));
            var head = Encoding.ASCII.GetBytes(Magic + " 1 " + b.Length + " " + Hex(Sha(b)) + "\n");
            return head.Concat(b).ToArray();
        }
        public static Parsed Parse(byte[] bytes)
        {
            if (bytes == null || bytes.Length == 0) throw new Bad("empty", true);
            int nl = Array.IndexOf(bytes, (byte)'\n', 0, Math.Min(bytes.Length, 120));
            if (nl < 0)
            {
                var start = Encoding.ASCII.GetString(bytes, 0, Math.Min(bytes.Length, Magic.Length));
                bool partial = bytes.Length < 120 && Magic.StartsWith(start, StringComparison.Ordinal);
                throw new Bad(partial ? "still syncing" : "not an outbox", partial);
            }
            var head = Encoding.ASCII.GetString(bytes, 0, nl).Split(' ');
            if (head.Length != 4 || head[0] != Magic) throw new Bad("not an outbox", false);
            if (head[1] != "1") throw new Bad("from a newer Hallow Financials for Android", false);
            int len; if (!int.TryParse(head[2], out len) || len < 2 || len > MaxBytes || head[3].Length != 64) throw new Bad("damaged", false);
            if (bytes.Length - nl - 1 < len) throw new Bad("still syncing", true);   // shorter than its header says: half-synced
            var body = new byte[len]; Buffer.BlockCopy(bytes, nl + 1, body, 0, len);   // anything after the body is ignored
            if (Hex(Sha(body)) != head[3]) throw new Bad("still syncing or damaged", true);
            Dictionary<string, object> o;
            try { o = js.Deserialize<Dictionary<string, object>>(Encoding.UTF8.GetString(body)); } catch { throw new Bad("damaged", false); }
            if (o == null || Str(o, "kind") != Kind) throw new Bad("not an outbox", false);
            object v; if (!o.TryGetValue("v", out v) || !(v is int) || (int)v != 1) throw new Bad("from a newer Hallow Financials for Android", false);
            var p = new Parsed { Vault = Str(o, "vault"), Dev = Str(o, "dev") };
            object at; if (o.TryGetValue("at", out at)) { if (at is int) p.At = (int)at; else if (at is long) p.At = (long)at; else if (at is decimal) p.At = (long)(decimal)at; }
            if (p.Dev.Length > 0 && !IsHex32(p.Dev)) throw new Bad("damaged", false);
            object rs; var list = o.TryGetValue("records", out rs) ? rs as System.Collections.ArrayList : null;
            if (list == null || list.Count > MaxRecords) throw new Bad("damaged", false);
            foreach (var r in list) { var s = r as string; if (s == null) throw new Bad("damaged", false); p.Records.Add(Encoding.UTF8.GetBytes(s)); }
            return p;
        }

        // ---- what this PC found in the folder in its last round (Settings > Phone copy shows it)
        public class Status { public string File = "", Dev = "", State = ""; public int Records; public long At; public List<long> Seqs = new List<long>(); }

        // every outbox in the folder (the main names and cloud conflict copies alike), parsed; State = ok / waiting / incomplete / bad / other vault
        public static List<Tuple<Status, Parsed>> Read(string folder, string vaultHex)
        {
            var res = new List<Tuple<Status, Parsed>>();
            if (string.IsNullOrEmpty(folder) || !Directory.Exists(folder)) return res;
            string[] files; try { files = Directory.GetFiles(folder, "*" + Ext); } catch { return res; }
            foreach (var f in files.Where(x => x.EndsWith(Ext, StringComparison.OrdinalIgnoreCase)).OrderBy(x => x, StringComparer.OrdinalIgnoreCase).Take(MaxFiles))
            {
                var st = new Status { File = Path.GetFileName(f) };
                Parsed p = null;
                try
                {
                    if (new FileInfo(f).Length > MaxBytes + 200) { st.State = "bad"; res.Add(Tuple.Create(st, (Parsed)null)); continue; }
                    byte[] b; try { b = File.ReadAllBytes(f); } catch (IOException) { st.State = "incomplete"; res.Add(Tuple.Create(st, (Parsed)null)); continue; }   // the cloud client is still writing it
                    p = Parse(b);
                    st.Dev = p.Dev; st.At = p.At; st.Records = p.Records.Count;
                    foreach (var r in p.Records) { string dv; long sq; if (PhoneExpenses.Peek(r, out dv, out sq)) st.Seqs.Add(sq); }   // unchecked: only for "N waiting"
                    st.State = p.Vault != vaultHex ? "other vault" : p.Dev.Length == 0 ? "waiting" : "ok";
                    if (st.State != "ok") p = null;
                }
                catch (Bad e) { st.State = e.Incomplete ? "incomplete" : "bad"; p = null; }
                catch (Exception) { st.State = "incomplete"; p = null; }
                res.Add(Tuple.Create(st, p));
            }
            return res;
        }

        // ---- an empty outbox waiting for a phone: the one already there, or a new one (never over an existing file).
        // onlyIfNone: the automatic one next to the phone copy is made only when there's no outbox of this vault at all yet.
        public static string NameFor(int n) { return BaseName + (n <= 1 ? "" : " " + n) + Ext; }
        public static string EnsureFree(string folder, byte[] vaultId, bool onlyIfNone)
        {
            if (string.IsNullOrEmpty(folder) || !Directory.Exists(folder) || vaultId == null) return null;
            var hex = Hex(vaultId); var found = Read(folder, hex);
            foreach (var t in found) if (t.Item1.State == "waiting" && IsOurName(t.Item1.File)) return t.Item1.File;
            if (onlyIfNone && found.Any(t => t.Item1.State == "ok" || t.Item1.State == "incomplete")) return null;
            for (int n = 1; n <= MaxFiles; n++)
            {
                var path = Path.Combine(folder, NameFor(n));
                if (File.Exists(path)) continue;
                try
                {
                    using (var fs = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                    { var b = Build(hex, "", NowMs(), null); fs.Write(b, 0, b.Length); }
                    return Path.GetFileName(path);
                }
                catch (IOException) { continue; }   // made by someone else in between: try the next name
                catch (Exception) { return null; }
            }
            return null;
        }
        // "Hallow Financials phone outbox.hfoutbox" / "... 2.hfoutbox" (not a cloud conflict copy of one)
        public static bool IsOurName(string n)
        {
            if (!n.StartsWith(BaseName, StringComparison.OrdinalIgnoreCase) || !n.EndsWith(Ext, StringComparison.OrdinalIgnoreCase)) return false;
            var mid = n.Substring(BaseName.Length, n.Length - BaseName.Length - Ext.Length).Trim();
            int k; return mid.Length == 0 || (int.TryParse(mid, out k) && k > 1);
        }

        static string Str(Dictionary<string, object> m, string k) { object o; return m.TryGetValue(k, out o) && o is string ? (string)o : ""; }
        static byte[] Sha(byte[] b) { using (var s = SHA256.Create()) return s.ComputeHash(b); }
        public static string Hex(byte[] b) { return BitConverter.ToString(b).Replace("-", "").ToLowerInvariant(); }
        public static bool IsHex32(string s) { return s != null && s.Length == 32 && s.All(c => (c >= '0' && c <= '9') || (c >= 'a' && c <= 'f')); }
        public static long NowMs() { return (long)(DateTime.UtcNow - new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc)).TotalMilliseconds; }
    }
}
