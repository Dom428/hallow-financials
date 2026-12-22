// Hallow Financials - export: your transactions as a CSV file (plain text - you choose where it goes), and the encrypted backup
// (Vault.WriteExport: the whole vault under a password you pick, Argon2id + AES-256-GCM). Nothing is sent anywhere.
using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;

namespace HallowFinancials
{
    public static class Export
    {
        static string Q(string s) { s = s ?? ""; return s.IndexOfAny(new[] { ',', '"', '\n', '\r' }) >= 0 ? "\"" + s.Replace("\"", "\"\"") + "\"" : s; }
        // a leading = + - @ would be run as a formula by spreadsheet apps: those cells get a ' in front
        static string Cell(string s) { s = s ?? ""; return s.Length > 0 && "=+-@\t".IndexOf(s[0]) >= 0 ? "'" + s : s; }
        public static string Csv(FinData d)
        {
            var sb = new StringBuilder();
            // 1.5: a split is one line per part (its amount and category), the parts sharing the transaction's id in the Split column; a
            // transaction that isn't split leaves it empty. Importing the file back joins lines with the same Split id into one transaction.
            sb.Append("Date,Account,Description,Memo,Amount,Currency,Category,Transfer,Note,Split\r\n");
            foreach (var t in d.Txns.OrderBy(t => t.Date))
            {
                var a = d.AccountById(t.AccountId);
                foreach (var p in Splits.Parts(t))
                    sb.Append(string.Join(",", new[] { t.Date, Q(Cell(a == null ? "" : a.Name)), Q(Cell(t.Description)), Q(Cell(t.Memo)), p.Amount.ToString("0.00", CultureInfo.InvariantCulture),
                        a == null ? "" : a.Currency, Q(Cell(d.CatName(p.Category))), p.IsTransfer ? "yes" : "", Q(Cell(p.Note)), t.IsSplit ? t.Id : "" })).Append("\r\n");
            }
            return sb.ToString();
        }
        public static void WriteCsv(FinData d, string path) { File.WriteAllText(path, Csv(d), new UTF8Encoding(true)); }
    }
}
