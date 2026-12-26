// Hallow Financials 1.6 - receipts: pictures (JPG, PNG, WebP if Windows can read it) and PDFs kept with a transaction. The vault only holds a
// short note about each one (its name, size and fingerprint); the receipt itself is a separate encrypted file beside the vault, so the vault
// stays small and quick to save:
//   receipts\<first 16 hex of the vault id>\<32 random hex>.hfr
//   = "HFRCPT\0\0" | u16 version = 1 | file id (16) | nonce(12) | AES-256-GCM ciphertext | tag(16)
//   key = HKDF-SHA256(the vault's data key, salt = vault id, info = "HallowFinancials receipts v1"), AAD = "HFRCPT1" | vault id | file id
// The data key never changes with the master password, so a password change keeps every receipt readable. Opening the vault never reads a
// receipt file: a missing or damaged one only shows as that.
//
// Adding: the file is written, read back and checked first, then the vault is saved with the note. A crash in between leaves a file nothing
// refers to. Removing (a receipt, its transaction, an account, an import): the note goes, the file stays - encrypted - for 15 days, so Undo,
// the daily backups and "before-restore" still have it; Sweep then deletes it. Sweep only ever touches this vault's own folder.
//
// Pictures are always saved again before they're kept: turned upright, at most 2400 pixels on the long side, and without any of the
// details a phone hides in them (place, camera, time). PDFs are kept byte for byte.
//
// An encrypted backup (.hfbackup) of a vault with receipts is "HFVAULT\0" | u16 2 | i64 length | a complete format 1 backup | receipts, each 1 |
// file id (16) | u32 length | sealed bytes (the backup's own key) | ... | 0. Without receipts it's the same format 1 file as before.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.Serialization;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace HallowFinancials
{
    // what the vault keeps about a receipt (Txn.Receipts)
    [DataContract] public class ReceiptRef : IExtensibleDataObject
    {
        public ExtensionDataObject ExtensionData { get; set; }
        [DataMember] public string Id = "";       // 32 hex: the file's name
        [DataMember] public string Name = "";     // what the file was called ("coffee machine.jpg")
        [DataMember] public string Kind = "";     // jpg, png, pdf
        [DataMember] public long Size;            // bytes as kept (before encryption)
        [DataMember] public string Sha = "";      // SHA-256 of those bytes
        [DataMember] public string Added = "";    // yyyy-MM-dd
        [OnDeserialized] void Fix(StreamingContext c) { if (Id == null) Id = ""; if (Name == null) Name = ""; if (Kind == null) Kind = ""; if (Sha == null) Sha = ""; if (Added == null) Added = ""; }
    }
    // a receipt file nothing refers to any more, and since when (FinData.ReceiptsGone)
    [DataContract] public class ReceiptGone : IExtensibleDataObject
    {
        public ExtensionDataObject ExtensionData { get; set; }
        [DataMember] public string Id = "";
        [DataMember] public string Since = "";
    }
    public class ReceiptException : VaultException { public ReceiptException(string m) : base(m) { } }

    public static class Receipts
    {
        public const int MaxFile = 10 * 1024 * 1024, MaxPictureFile = 60 * 1024 * 1024;   // kept, and a picture before it's scaled down
        public const long MaxTotal = 500L * 1024 * 1024;
        public const int MaxPerTxn = 20, MaxSide = 2400, KeepDays = 15, Overhead = 8 + 2 + 16 + 12 + 16;
        const long MaxPixels = 80L * 1000 * 1000; const int MaxPng = 2 * 1024 * 1024;
        public const ushort BackupVersion = 2;
        public const string FolderName = "receipts";
        static readonly byte[] Magic = Encoding.ASCII.GetBytes("HFRCPT\0\0"), VaultMagic = Encoding.ASCII.GetBytes("HFVAULT\0");
        static readonly Regex FileRx = new Regex("^[0-9a-f]{32}\\.hfr$"), TmpRx = new Regex("^[0-9a-f]{32}\\.hfr\\.tmp$");
        public static Action<string> TestCrash;   // developer tests only: called with "before write" / "written" / "swept", throws to stand in for a crash

        static string Hex(byte[] b) { return BitConverter.ToString(b).Replace("-", "").ToLowerInvariant(); }
        static byte[] Bytes(string hex) { return Enumerable.Range(0, hex.Length / 2).Select(i => System.Convert.ToByte(hex.Substring(i * 2, 2), 16)).ToArray(); }
        public static string Sha(byte[] b) { using (var s = SHA256.Create()) return Hex(s.ComputeHash(b)); }
        static string Tag(byte[] vaultId) { return Hex(vaultId).Substring(0, 16); }
        public static string Dir(string vaultPath, byte[] vaultId) { return Path.Combine(Path.GetDirectoryName(vaultPath), FolderName, Tag(vaultId)); }
        // where a backup folder keeps them: "receipts-<id>" next to the vault copies
        public static string BackupDir(string folder, byte[] vaultId) { return Path.Combine(folder, "receipts-" + Tag(vaultId)); }
        static bool ValidId(string id) { return id != null && FileRx.IsMatch(id + ".hfr"); }

        // ================= the files: one vault's folder with its key (a copy - made on the UI thread, usable from a background one)
        public sealed class Store : IDisposable
        {
            public readonly string Folder; readonly byte[] key, vaultId;
            public Store(Vault v) : this(v, string.IsNullOrEmpty(v.Path) ? null : Dir(v.Path, v.VaultId)) { }
            public Store(Vault v, string folder)
            {
                var dk = v.DataKeyCopy(); if (dk == null) throw new VaultException("The vault is locked.");
                vaultId = v.VaultId; Folder = folder;
                try { key = Hkdf.Derive(dk, vaultId, Encoding.ASCII.GetBytes("HallowFinancials receipts v1"), 32); } finally { Gcm.Wipe(dk); }
            }
            byte[] Aad(string id) { return Encoding.ASCII.GetBytes("HFRCPT1").Concat(vaultId).Concat(Bytes(id)).ToArray(); }
            public byte[] Seal(string id, byte[] plain) { return Gcm.Seal(key, plain, Aad(id)); }
            public byte[] Unseal(string id, byte[] box) { return Gcm.Open(key, box, Aad(id)); }
            public string FileOf(string id) { if (!ValidId(id)) throw new ReceiptException("This receipt's entry is damaged."); return Path.Combine(Folder, id + ".hfr"); }
            // the whole file for these bytes
            byte[] Pack(string id, byte[] plain) { return Magic.Concat(BitConverter.GetBytes((ushort)1)).Concat(Bytes(id)).Concat(Seal(id, plain)).ToArray(); }
            // file bytes -> the receipt, checked against the vault's note; throws ReceiptException
            public byte[] Unpack(ReceiptRef r, byte[] file)
            {
                if (file.Length < Overhead || !file.Take(8).SequenceEqual(Magic) || BitConverter.ToUInt16(file, 8) != 1 || !ValidId(r.Id) || Hex(file.Skip(10).Take(16).ToArray()) != r.Id) throw new ReceiptException("This receipt's file is damaged.");
                var box = new byte[file.Length - 26]; Buffer.BlockCopy(file, 26, box, 0, box.Length);
                byte[] plain; try { plain = Unseal(r.Id, box); } catch (Exception) { throw new ReceiptException("This receipt's file is damaged."); }
                if (Sha(plain) != r.Sha) throw new ReceiptException("This receipt's file isn't the one that was added.");
                return plain;
            }
            public void Write(ReceiptRef r, byte[] plain)
            {
                var path = FileOf(r.Id); var bytes = Pack(r.Id, plain);
                if (TestCrash != null) TestCrash("before write");
                Vault.WriteAtomic(path, bytes, false);
                byte[] back = null; try { back = ReadPatiently(path); } catch { }
                if (back == null || !back.SequenceEqual(bytes)) throw new ReceiptException("The receipt didn't read back the same after it was written, so it wasn't added. Check the drive.");
                if (TestCrash != null) TestCrash("written");
            }
            public byte[] Read(ReceiptRef r)
            {
                var path = FileOf(r.Id); byte[] b;
                if (!File.Exists(path)) throw new ReceiptException("This receipt's file is missing.");
                try { if (new FileInfo(path).Length > MaxFile + Overhead) throw new ReceiptException("This receipt's file is damaged."); b = ReadPatiently(path); }
                catch (IOException e) { throw new ReceiptException("This receipt's file can't be read: " + e.Message); }
                catch (UnauthorizedAccessException e) { throw new ReceiptException("This receipt's file can't be read: " + e.Message); }
                return Unpack(r, b);
            }
            // a virus scanner or backup program can hold a file for a moment: that doesn't make it missing
            static byte[] ReadPatiently(string path)
            {
                for (int i = 0; ; i++) try { return File.ReadAllBytes(path); } catch (IOException) { if (i >= 4 || !File.Exists(path)) throw; System.Threading.Thread.Sleep(50 * (i + 1)); }
            }
            public bool Good(ReceiptRef r) { try { Read(r); return true; } catch (VaultException) { return false; } }
            public void Dispose() { Gcm.Wipe(key); }
        }

        // ================= a file you picked -> what is kept
        public class Prepared { public byte[] Bytes; public string Kind, Name, What; }
        static bool Starts(byte[] b, params byte[] m) { return b.Length >= m.Length && m.Select((x, i) => b[i] == x).All(x => x); }
        // by its first bytes, never by its name
        public static string KindOf(byte[] b)
        {
            if (Starts(b, 0xFF, 0xD8, 0xFF)) return "jpg";
            if (Starts(b, 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A)) return "png";
            if (b.Length > 12 && Encoding.ASCII.GetString(b, 0, 4) == "RIFF" && Encoding.ASCII.GetString(b, 8, 4) == "WEBP") return "webp";
            if (b.Length > 8 && Encoding.ASCII.GetString(b, 0, Math.Min(1024, b.Length)).Contains("%PDF-")) return "pdf";
            return null;
        }
        public static Prepared Prepare(byte[] file, string fileName)
        {
            var kind = KindOf(file ?? new byte[0]); var stem = "receipt";
            try { stem = Path.GetFileNameWithoutExtension(fileName ?? ""); } catch (ArgumentException) { }
            stem = new string((stem ?? "").Where(ch => !char.IsControl(ch) && Array.IndexOf(Path.GetInvalidFileNameChars(), ch) < 0).ToArray()).Trim(' ', '.'); if (stem.Length == 0) stem = "receipt"; if (stem.Length > 100) stem = stem.Substring(0, 100).Trim();
            if (kind == null) throw new ReceiptException("isn't a picture (JPG, PNG, WebP) or a PDF.");
            if (kind == "pdf")
            {
                if (file.Length > MaxFile) throw new ReceiptException("is " + Bytes2(file.Length) + " - a PDF can be at most " + Bytes2(MaxFile) + ".");
                return new Prepared { Bytes = file, Kind = "pdf", Name = stem + ".pdf", What = "kept exactly as it is" };
            }
            if (file.Length > MaxPictureFile) throw new ReceiptException("is " + Bytes2(file.Length) + " - a picture can be at most " + Bytes2(MaxPictureFile) + ".");
            bool scaled; string k; var b = Picture(file, kind, out k, out scaled);
            if (b.Length > MaxFile) throw new ReceiptException("is still over " + Bytes2(MaxFile) + " after scaling it down.");
            return new Prepared { Bytes = b, Kind = k, Name = stem + "." + k, What = (scaled ? "scaled down to " + MaxSide + " pixels, " : "") + "location and camera details removed" };
        }
        static byte[] Picture(byte[] file, string kind, out string outKind, out bool scaled)
        {
            try
            {
                using (var ms = new MemoryStream(file, false))
                {
                    var frame = BitmapDecoder.Create(ms, BitmapCreateOptions.DelayCreation | BitmapCreateOptions.IgnoreColorProfile, BitmapCacheOption.None).Frames[0];
                    long w = frame.PixelWidth, h = frame.PixelHeight;
                    if (w < 1 || h < 1 || w * h > MaxPixels) throw new ReceiptException("has too many pixels (" + w + " x " + h + ") to be a receipt.");
                    int turn = Orientation(frame);
                    BitmapSource s = new FormatConvertedBitmap(frame, PixelFormats.Bgra32, null, 0);
                    scaled = Math.Max(w, h) > MaxSide;
                    if (scaled) { var f = (double)MaxSide / Math.Max(w, h); s = new TransformedBitmap(s, new ScaleTransform(f, f)); }
                    s = Upright(s, turn);
                    // pixels only from here on: nothing else of the file can come along
                    int pw = s.PixelWidth, ph = s.PixelHeight, stride = pw * 4; var px = new byte[stride * ph]; s.CopyPixels(px, stride, 0);
                    if (kind == "png")
                    {
                        var p = Encode(new PngBitmapEncoder(), BitmapSource.Create(pw, ph, 96, 96, PixelFormats.Bgra32, null, px, stride));
                        if (p.Length <= MaxPng) { outKind = "png"; return p; }
                    }
                    for (int i = 0; i < px.Length; i += 4)   // see-through parts on white (a JPEG has none)
                    {
                        int a = px[i + 3]; if (a == 255) continue;
                        for (int c = 0; c < 3; c++) px[i + c] = (byte)((px[i + c] * a + 255 * (255 - a) + 127) / 255);
                        px[i + 3] = 255;
                    }
                    outKind = "jpg"; return Encode(new JpegBitmapEncoder { QualityLevel = 88 }, BitmapSource.Create(pw, ph, 96, 96, PixelFormats.Bgr32, null, px, stride));
                }
            }
            catch (ReceiptException) { throw; }
            catch (OutOfMemoryException) { throw new ReceiptException("is too big to open."); }
            catch (Exception) { throw new ReceiptException(kind == "webp" ? "is a WebP picture and Windows can't read it here - save it as JPG or PNG first." : "looks damaged - Windows can't read it."); }
        }
        static byte[] Encode(BitmapEncoder e, BitmapSource s) { e.Frames.Add(BitmapFrame.Create(s)); using (var o = new MemoryStream()) { e.Save(o); return o.ToArray(); } }
        // how a phone says the picture is turned (EXIF tag 274), 1 = upright
        static int Orientation(BitmapFrame f)
        {
            try
            {
                var m = f.Metadata as BitmapMetadata; if (m == null) return 1;
                foreach (var q in new[] { "/app1/ifd/{ushort=274}", "/ifd/{ushort=274}", "/eXIf/ifd/{ushort=274}" })
                { object o = null; try { o = m.GetQuery(q); } catch { } if (o != null) { var n = System.Convert.ToInt32(o, CultureInfo.InvariantCulture); if (n >= 1 && n <= 8) return n; } }
            }
            catch { }
            return 1;
        }
        static BitmapSource Upright(BitmapSource s, int o)
        {
            if (o == 1) return s;
            var g = new TransformGroup();
            if (o == 2 || o == 5 || o == 7) g.Children.Add(new ScaleTransform(-1, 1));
            if (o == 4) g.Children.Add(new ScaleTransform(1, -1));
            int deg = o == 3 ? 180 : o == 6 || o == 7 ? 90 : o == 8 || o == 5 ? 270 : 0;
            if (deg != 0) g.Children.Add(new RotateTransform(deg));
            return new TransformedBitmap(s, g);
        }
        // a kept picture, ready to show (frozen)
        public static BitmapSource Show(byte[] b)
        {
            using (var ms = new MemoryStream(b, false)) { var f = BitmapDecoder.Create(ms, BitmapCreateOptions.None, BitmapCacheOption.OnLoad).Frames[0]; var s = new FormatConvertedBitmap(f, PixelFormats.Bgra32, null, 0); var c = new CachedBitmap(s, BitmapCreateOptions.None, BitmapCacheOption.OnLoad); c.Freeze(); return c; }
        }
        public static string Bytes2(long n) { return n >= 1024 * 1024 ? (n / 1048576m).ToString("0.#", CultureInfo.InvariantCulture) + " MB" : Math.Max(1, n / 1024) + " KB"; }

        // ================= the notes in the vault
        public static int Count(Txn t) { return t.Receipts == null ? 0 : t.Receipts.Count; }
        public static IEnumerable<ReceiptRef> All(FinData d) { return d.Txns.Where(t => t.Receipts != null).SelectMany(t => t.Receipts); }
        public static long Total(FinData d) { return All(d).GroupBy(r => r.Id).Sum(g => g.First().Size); }
        // null = there's room
        public static string NoRoom(long total, int onTxn, long size)
        {
            if (onTxn >= MaxPerTxn) return "a transaction can have at most " + MaxPerTxn + " receipts.";
            if (total + size > MaxTotal) return "your receipts would come to more than " + Bytes2(MaxTotal) + " - remove some first.";
            return null;
        }
        public static ReceiptRef NewRef(Prepared p, DateTime today) { return new ReceiptRef { Id = Hex(Rng.Bytes(16)), Name = p.Name, Kind = p.Kind, Size = p.Bytes.Length, Sha = Sha(p.Bytes), Added = Dates.Str(today) }; }
        public static void Attach(Txn t, ReceiptRef r) { if (t.Receipts == null) t.Receipts = new List<ReceiptRef>(); t.Receipts.Add(r); }
        public class Undo { public Txn Txn; public ReceiptRef Ref; public int At; }
        public static Undo Remove(Txn t, ReceiptRef r)
        {
            int i = t.Receipts == null ? -1 : t.Receipts.IndexOf(r); if (i < 0) return null;
            t.Receipts.RemoveAt(i); if (t.Receipts.Count == 0) t.Receipts = null;
            return new Undo { Txn = t, Ref = r, At = i };
        }
        // false when the transaction has gone since
        public static bool Restore(FinData d, Undo u)
        {
            if (u == null || !d.Txns.Contains(u.Txn)) return false;
            if (u.Txn.Receipts == null) u.Txn.Receipts = new List<ReceiptRef>();
            u.Txn.Receipts.Insert(Math.Min(u.At, u.Txn.Receipts.Count), u.Ref); return true;
        }

        // ================= cleaning up: files nothing refers to are noted, and deleted 15 days later. Returns whether the vault's notes changed
        // (so it should be saved). `folder` is this vault's own; other vaults' folders and files with other names are never touched.
        public static bool Sweep(FinData d, string folder, DateTime today, bool now = false)
        {
            if (!Directory.Exists(folder)) { bool had = d.ReceiptsGone.Count > 0; d.ReceiptsGone.Clear(); return had; }
            var used = new HashSet<string>(All(d).Select(r => r.Id)); bool changed = false;
            var names = Directory.GetFiles(folder).Select(Path.GetFileName).ToList();
            foreach (var t in names.Where(n => TmpRx.IsMatch(n))) { var p = Path.Combine(folder, t); try { if ((DateTime.UtcNow - File.GetLastWriteTimeUtc(p)).TotalHours > 24) File.Delete(p); } catch { } }   // cut off while writing
            var ids = new HashSet<string>(names.Where(n => FileRx.IsMatch(n)).Select(n => n.Substring(0, 32)));
            changed |= d.ReceiptsGone.RemoveAll(g => g == null || used.Contains(g.Id) || !ids.Contains(g.Id)) > 0;
            foreach (var id in ids.Where(x => !used.Contains(x)).ToList())
            {
                var g = d.ReceiptsGone.FirstOrDefault(x => x.Id == id);
                if (g == null) { d.ReceiptsGone.Add(g = new ReceiptGone { Id = id, Since = Dates.Str(today) }); changed = true; }
                var since = Dates.Parse(g.Since); if (since == DateTime.MinValue || since > today.Date) { g.Since = Dates.Str(today); since = today.Date; changed = true; }
                if (!now && (today.Date - since).TotalDays < KeepDays) continue;
                try { File.Delete(Path.Combine(folder, id + ".hfr")); d.ReceiptsGone.Remove(g); changed = true; } catch { }   // in use: next time
            }
            return changed;
        }

        // ================= off-PC backup and restoring from a vault copy: the files go along as they are (already encrypted, no key needed)
        public class Copied { public int New, There, Failed; public string Error; }
        public static Copied CopyFiles(string from, string to)
        {
            var r = new Copied(); if (!Directory.Exists(from)) return r;
            var files = Directory.GetFiles(from).Where(f => FileRx.IsMatch(Path.GetFileName(f))).ToList(); if (files.Count == 0) return r;
            try { Directory.CreateDirectory(to); } catch (Exception e) { r.Failed = files.Count; r.Error = e.Message; return r; }
            foreach (var f in files)
            {
                var dst = Path.Combine(to, Path.GetFileName(f)); var tmp = Path.Combine(to, "~" + Path.GetFileName(f) + ".tmp");
                try
                {
                    if (File.Exists(dst) && new FileInfo(dst).Length == new FileInfo(f).Length) { r.There++; continue; }
                    var b = File.ReadAllBytes(f);
                    using (var o = new FileStream(tmp, FileMode.Create, FileAccess.Write, FileShare.None, 4096, FileOptions.WriteThrough)) { o.Write(b, 0, b.Length); o.Flush(true); }
                    if (!File.ReadAllBytes(tmp).SequenceEqual(b)) throw new IOException("a copy didn't read back the same");
                    if (File.Exists(dst)) File.Replace(tmp, dst, null, true); else File.Move(tmp, dst);
                    r.New++;
                }
                catch (Exception e) { r.Failed++; r.Error = e.Message; try { if (File.Exists(tmp)) File.Delete(tmp); } catch { } }
            }
            return r;
        }
        // after picking a vault copy to go back to: receipts it needs that aren't here (or are damaged) come from the copies next to it. Returns
        // how many are still missing.
        public static int BringBack(FinData d, Store here, string backupFolder)
        {
            int missing = 0;
            foreach (var r in All(d).GroupBy(x => x.Id).Select(g => g.First()).ToList())
            {
                if (here.Good(r)) continue;
                try
                {
                    var src = Path.Combine(Path.Combine(backupFolder, "receipts-" + Path.GetFileName(here.Folder)), Path.GetFileName(here.FileOf(r.Id)));
                    if (!File.Exists(src) || new FileInfo(src).Length > MaxFile + Overhead) { missing++; continue; }
                    here.Write(r, here.Unpack(r, File.ReadAllBytes(src)));
                }
                catch (ReceiptException) { missing++; }
            }
            return missing;
        }

        // ================= the encrypted backup with its own password. leftOut: receipts whose files are missing or damaged here
        public static void WriteBackup(string path, byte[] password, FinData data, Store here, out int leftOut)
        {
            leftOut = 0; var refs = All(data).GroupBy(r => r.Id).Select(g => g.First()).ToList();
            if (refs.Count == 0) { Vault.WriteExport(path, password, data); return; }   // as before 1.6: older versions can restore it
            var tmp = path + ".tmp"; var v = Vault.NewExport(path, password, data);
            try
            {
                using (var there = new Store(v, null))
                using (var f = new FileStream(tmp, FileMode.Create, FileAccess.Write, FileShare.None, 65536))
                {
                    var main = v.Serialize(); Action<byte[]> put = b => f.Write(b, 0, b.Length);
                    put(VaultMagic); put(BitConverter.GetBytes(BackupVersion)); put(BitConverter.GetBytes((long)main.Length)); put(main);
                    foreach (var r in refs)
                    {
                        byte[] plain; try { plain = here.Read(r); } catch (ReceiptException) { leftOut++; continue; }
                        var box = there.Seal(r.Id, plain); f.WriteByte(1); put(Bytes(r.Id)); put(BitConverter.GetBytes(box.Length)); put(box);
                    }
                    f.WriteByte(0); f.Flush(true);
                }
                if (File.Exists(path)) File.Replace(tmp, path, null, true); else File.Move(tmp, path);
            }
            catch { try { File.Delete(tmp); } catch { } throw; }
            finally { v.Forget(); }
        }
        // -> the backup's data, its receipts written into this vault's folder first (under this vault's key). missing: receipts it lists that
        // couldn't be brought back - the rest is restored all the same.
        public static FinData ReadBackup(string path, byte[] password, Store here, out int missing)
        {
            FinData data; var got = new HashSet<string>();
            using (var f = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
            {
                var h = Take(f, 18);
                if (h == null || !h.Take(8).SequenceEqual(VaultMagic) || BitConverter.ToUInt16(h, 8) != BackupVersion) { f.Dispose(); data = Vault.ReadExport(path, password); }   // a backup from before 1.6, or one without receipts
                else
                {
                    long n = BitConverter.ToInt64(h, 10); if (n < 0 || n > Vault.MaxFileBytes || n > f.Length - f.Position) throw new VaultException("The backup is damaged or cut short - it can't be opened.");
                    var v = Vault.OpenBytes(null, Take(f, (int)n), password, null, null);
                    try
                    {
                        data = v.Data; var refs = All(data).GroupBy(r => r.Id).ToDictionary(g => g.Key, g => g.First());
                        using (var there = new Store(v, null))
                            while (f.ReadByte() == 1)
                            {
                                var id = Take(f, 16); var len = Take(f, 4); if (id == null || len == null) break;
                                int size = BitConverter.ToInt32(len, 0); if (size < 28 || size > MaxFile + 28) break;
                                var box = Take(f, size); if (box == null) break;
                                ReceiptRef r; if (!refs.TryGetValue(Hex(id), out r)) continue;
                                byte[] plain; try { plain = there.Unseal(r.Id, box); } catch (Exception) { continue; }
                                if (Sha(plain) != r.Sha) continue;
                                if (!here.Good(r)) here.Write(r, plain);
                                got.Add(r.Id);
                            }
                    }
                    finally { v.Forget(); }
                }
            }
            missing = All(data).GroupBy(r => r.Id).Count(g => !got.Contains(g.Key) && !here.Good(g.First()));
            return data;
        }
        static byte[] Take(Stream s, int n) { var b = new byte[n]; int got = 0; while (got < n) { int x = s.Read(b, got, n - got); if (x <= 0) return null; got += x; } return b; }
    }
}
