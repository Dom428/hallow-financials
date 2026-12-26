// Hallow Financials - the encrypted vault, built the way Hallow Keys builds its own (same primitives, same layout ideas, its own
// file and its own domain strings - it never opens or links to a Keys vault):
//  - a random 256-bit data key encrypts everything (AES-256-GCM, Windows CNG, a fresh random nonce on every save, the whole header as AAD)
//  - the data key is wrapped by a key-encryption key: KEK = HKDF-SHA256(Argon2id(master password, salt) || Secret Key, salt = vault id,
//    info = "HallowFinancials 2SKD v1"); the wrap's AAD binds the vault id, the KDF and its parameters, the flags and the Secret Key id
//  - the Secret Key (128 random bits, "HF-XXXXXX-...") is kept on this PC with DPAPI and shown once as the Emergency Kit, so a copy of
//    the vault file alone can't be attacked by guessing master passwords
//  - saves are atomic (temp file, write-through, then replace) and keep the previous good file as vault.hfvault.bak, plus one
//    encrypted copy a day in backups\ (the newest 14)
// File format 1 (little-endian):
//   "HFVAULT\0" | u16 version=1 | u8 kdf (1 = PBKDF2-HMAC-SHA256: u32 iterations | 2 = Argon2id: u32 memory KiB, u32 passes, u32 lanes)
//   | u8 saltLen | salt | u8 flags (1 = Secret Key mixed in) | vault id (16) | Secret Key id (8, zeros without one)
//   | master wrap: nonce(12) ct(32) tag(16) | data nonce(12) | u32 cipherLength = header | ciphertext | tag(16)
// An encrypted backup (Export) is the same format with its own data key and vault id and no Secret Key: only the password you pick opens it.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.Serialization.Json;
using System.Security.Cryptography;
using System.Text;
using System.Threading;

namespace HallowFinancials
{
    public class VaultException : Exception { public VaultException(string m) : base(m) { } }
    public class SecretKeyNeededException : VaultException { public SecretKeyNeededException(string m) : base(m) { } }

    public class Vault : IDisposable
    {
        static readonly byte[] Magic = Encoding.ASCII.GetBytes("HFVAULT\0");
        public const ushort Version = 1;
        public const byte KdfPbkdf2 = 1, KdfArgon2id = 2;
        const byte FlagSecretKey = 1;
        // Argon2id: 256 MiB, 4 passes, 4 lanes (Hallow Keys' tuning, about half a second). Tests lower these.
        public static int ArgonMemoryKiB = 262144, ArgonPasses = 4, ArgonLanes = 4;
        public const int MaxArgonMemoryKiB = 1048576, MaxArgonPasses = 64, MaxArgonLanes = 16;
        public const long MaxFileBytes = 256L * 1024 * 1024;
        public string Path;
        public FinData Data = new FinData();
        byte[] dataKey;
        byte kdf = KdfArgon2id; int iterations, argM, argT, argP; byte[] salt; byte[] masterWrap;
        byte flags; byte[] vaultId = new byte[16]; byte[] skId = new byte[8];
        public byte[] LastNonce;                       // tests: the data nonce of the last save
        public bool KeepBackups = true;                // the main vault keeps one encrypted copy a day in backups\
        public bool UsesSecretKey { get { return (flags & FlagSecretKey) != 0; } }
        public byte[] VaultId { get { return (byte[])vaultId.Clone(); } }
        internal byte[] SkId { get { return (byte[])skId.Clone(); } }
        public string KdfDescription { get { return kdf == KdfArgon2id ? "Argon2id (" + (argM / 1024) + " MiB, " + argT + " passes, " + argP + " lanes)" : "PBKDF2-SHA256 (" + iterations.ToString("N0") + " rounds)"; } }
        const string Damaged = "The vault file is damaged or was changed - it can't be opened. Your last good copy is the .bak file next to it (or one in the backups folder).";

        byte[] KdfParamBytes() { var m = new MemoryStream(); m.WriteByte(kdf); if (kdf == KdfArgon2id) { W(m, argM); W(m, argT); W(m, argP); } else W(m, iterations); return m.ToArray(); }
        static void W(Stream s, int v) { var b = BitConverter.GetBytes(v); s.Write(b, 0, 4); }
        byte[] AadMaster()
        {
            var m = new MemoryStream(); var t = Encoding.ASCII.GetBytes("HFWRAP1M"); m.Write(t, 0, t.Length); m.Write(vaultId, 0, 16);
            var k = KdfParamBytes(); m.Write(k, 0, k.Length); m.WriteByte((byte)(flags & FlagSecretKey)); m.Write(skId, 0, 8); return m.ToArray();
        }

        // ---- a new vault: random data key and vault id, a new Secret Key (handed back once for the Emergency Kit; the caller wipes it)
        public static Vault Create(string path, byte[] password, out byte[] secretKey)
        {
            var v = new Vault { Path = path, dataKey = Rng.Bytes(32), vaultId = Rng.Bytes(16) };
            secretKey = SecretKey.New();
            v.SetMaster(password, secretKey, KdfArgon2id);
            SecretKey.Store(v.vaultId, secretKey);
            v.Data = FinData.NewDefault();
            return v;
        }
        byte[] MasterKek(byte[] password, byte[] sk)
        {
            byte[] k;
            if (kdf == KdfArgon2id)
            {
                if (argM < 8 * argP || argM > MaxArgonMemoryKiB || argT < 1 || argT > MaxArgonPasses || argP < 1 || argP > MaxArgonLanes || salt == null || salt.Length < Kdf.SaltSize) throw new VaultException(Damaged);
                k = Argon2.Id(password, salt, argM, argT, argP, 32);
            }
            else
            {
                if (iterations < Kdf.MinIterations || iterations > 50000000 || salt == null || salt.Length < Kdf.SaltSize) throw new VaultException(Damaged);
                k = Kdf.Derive(password, salt, iterations);
            }
            if ((flags & FlagSecretKey) == 0) return k;
            if (sk == null || sk.Length != SecretKey.Size) throw new SecretKeyNeededException("This vault needs its Secret Key, and this PC doesn't have it - type it from your Emergency Kit.");
            var ikm = new byte[32 + SecretKey.Size]; Buffer.BlockCopy(k, 0, ikm, 0, 32); Buffer.BlockCopy(sk, 0, ikm, 32, SecretKey.Size);
            try { return Hkdf.Derive(ikm, vaultId, Encoding.ASCII.GetBytes("HallowFinancials 2SKD v1"), 32); }
            finally { Gcm.Wipe(ikm); Gcm.Wipe(k); }
        }
        void SetMaster(byte[] password, byte[] sk, byte kdfType)
        {
            kdf = kdfType; salt = Rng.Bytes(Kdf.SaltSize);
            if (kdf == KdfArgon2id) { argM = ArgonMemoryKiB; argT = ArgonPasses; argP = ArgonLanes; } else iterations = Kdf.MinIterations;
            flags = (byte)(flags & ~FlagSecretKey);
            if (sk != null) { flags |= FlagSecretKey; skId = SecretKey.Id(sk); } else skId = new byte[8];
            var kek = MasterKek(password, sk);
            try { masterWrap = Gcm.Seal(kek, dataKey, AadMaster()); } finally { Gcm.Wipe(kek); }
        }
        // the same data key, wrapped again with the new password (and the Secret Key this PC keeps)
        public void ChangePassword(byte[] newPassword)
        {
            var sk = CurrentSecretKey();
            if (UsesSecretKey && sk == null) throw new SecretKeyNeededException("This PC doesn't have this vault's Secret Key.");
            try { SetMaster(newPassword, sk, KdfArgon2id); } finally { Gcm.Wipe(sk); }
            Save();
        }
        public byte[] CurrentSecretKey() { return UsesSecretKey ? SecretKey.Load(vaultId, skId) : null; }

        // ---- open
        public static Vault Open(string path, byte[] password) { return OpenBytes(path, ReadFile(path), password, null, null); }
        public static Vault Open(string path, byte[] password, byte[] typedSecretKey) { return OpenBytes(path, ReadFile(path), password, null, typedSecretKey); }
        public static Vault OpenWithDataKey(string path, byte[] dataKey) { return OpenBytes(path, ReadFile(path), null, dataKey, null); }
        public static byte[] ReadFile(string path)
        {
            if (!File.Exists(path)) throw new VaultException("There's no vault file yet.");
            for (int i = 0; ; i++)
            {
                try
                {
                    using (var f = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                    {
                        if (f.Length > MaxFileBytes) throw new VaultException("The file is too big to be a Hallow Financials vault.");
                        var b = new byte[f.Length]; int got = 0; while (got < b.Length) { int n = f.Read(b, got, b.Length - got); if (n <= 0) break; got += n; }
                        if (got != b.Length) Array.Resize(ref b, got);
                        return b;
                    }
                }
                catch (IOException) { if (i >= 4) throw; Thread.Sleep(150 * (i + 1)); }
            }
        }
        public static Vault PeekHeader(byte[] file) { try { int he; byte[] dn; int cl; return ParseHeader(null, file, out he, out dn, out cl); } catch { return null; } }
        static Vault ParseHeader(string path, byte[] file, out int headerEnd, out byte[] dataNonce, out int clen)
        {
            var v = new Vault { Path = path }; int p = 0;
            try
            {
                Func<int, byte[]> take = n => { if (n < 0 || p + n > file.Length) throw new VaultException("bad"); var r = new byte[n]; Buffer.BlockCopy(file, p, r, 0, n); p += n; return r; };
                if (file.Length < 8 || !take(8).SequenceEqual(Magic)) throw new VaultException("This isn't a Hallow Financials vault or backup.");
                var ver = BitConverter.ToUInt16(take(2), 0); if (ver == Receipts.BackupVersion) throw new VaultException("That's an encrypted backup with its own password - it opens with Restore from backup under Export and backup (in Settings)."); if (ver < 1 || ver > Version) throw new VaultException("This vault was made by a newer Hallow Financials (format " + ver + ") - update Hallow Financials to open it.");
                v.kdf = take(1)[0];
                if (v.kdf == KdfPbkdf2) v.iterations = BitConverter.ToInt32(take(4), 0);
                else if (v.kdf == KdfArgon2id) { v.argM = BitConverter.ToInt32(take(4), 0); v.argT = BitConverter.ToInt32(take(4), 0); v.argP = BitConverter.ToInt32(take(4), 0); }
                else throw new VaultException("bad");
                int sl = take(1)[0]; v.salt = take(sl);
                v.flags = take(1)[0]; if ((v.flags & ~FlagSecretKey) != 0) throw new VaultException("bad");
                v.vaultId = take(16); v.skId = take(8);
                v.masterWrap = take(Gcm.NonceSize + 32 + Gcm.TagSize);
                dataNonce = take(Gcm.NonceSize); clen = BitConverter.ToInt32(take(4), 0); headerEnd = p;
                if (clen < 0 || (long)headerEnd + clen + Gcm.TagSize != file.Length) throw new VaultException("bad");
            }
            catch (VaultException e) { if (e.Message == "bad") throw new VaultException(Damaged); throw; }
            return v;
        }
        public static Vault OpenBytes(string path, byte[] file, byte[] password, byte[] givenKey, byte[] typedSecretKey)
        {
            int headerEnd; byte[] dataNonce; int clen;
            var v = ParseHeader(path, file, out headerEnd, out dataNonce, out clen);
            if (givenKey != null) v.dataKey = (byte[])givenKey.Clone();
            else
            {
                byte[] sk = null; bool typed = typedSecretKey != null;
                if (v.UsesSecretKey)
                {
                    sk = typed ? (byte[])typedSecretKey.Clone() : SecretKey.Load(v.vaultId, v.skId);
                    if (sk == null) throw new SecretKeyNeededException("This vault needs its Secret Key, and this PC doesn't have it - type it from your Emergency Kit.");
                    if (!SecretKey.Id(sk).SequenceEqual(v.skId)) { Gcm.Wipe(sk); throw new SecretKeyNeededException("That Secret Key isn't the one for this vault - check your Emergency Kit."); }
                }
                try
                {
                    var k = v.MasterKek(password, sk);
                    try { v.dataKey = Gcm.Open(k, v.masterWrap, v.AadMaster()); }
                    catch (AuthFailedException) { throw new VaultException("Wrong master password (or the vault file was changed)."); }
                    finally { Gcm.Wipe(k); }
                    if (typed) SecretKey.Store(v.vaultId, sk);   // it worked: keep it on this PC from now on
                }
                finally { Gcm.Wipe(sk); }
            }
            var header = new byte[headerEnd]; Buffer.BlockCopy(file, 0, header, 0, headerEnd);
            var ct = new byte[clen]; Buffer.BlockCopy(file, headerEnd, ct, 0, clen);
            var tag = new byte[Gcm.TagSize]; Buffer.BlockCopy(file, headerEnd + clen, tag, 0, Gcm.TagSize);
            byte[] plain;
            try { plain = Gcm.DecryptRaw(v.dataKey, dataNonce, ct, tag, header); }
            catch (AuthFailedException) { v.Dispose(); throw new VaultException(givenKey != null ? "The saved Windows Hello key doesn't open this vault - unlock with your master password." : Damaged); }
            try { using (var ms = new MemoryStream(plain)) v.Data = (FinData)new DataContractJsonSerializer(typeof(FinData)).ReadObject(ms); }
            catch { v.Dispose(); throw new VaultException("The vault opened but its contents couldn't be read."); }
            finally { Gcm.Wipe(plain); }
            if (v.Data == null) v.Data = FinData.NewDefault();
            v.Data.Fix();
            v.LastNonce = dataNonce;
            return v;
        }

        // ---- save
        public byte[] Serialize()
        {
            if (dataKey == null) throw new VaultException("The vault is locked.");
            byte[] plain;
            using (var ms = new MemoryStream()) { new DataContractJsonSerializer(typeof(FinData)).WriteObject(ms, Data); plain = ms.ToArray(); }
            try
            {
                var nonce = Rng.Bytes(Gcm.NonceSize);
                var h = new MemoryStream(); Action<byte[]> put = b => h.Write(b, 0, b.Length);
                put(Magic); put(BitConverter.GetBytes(Version)); put(KdfParamBytes()); put(new[] { (byte)salt.Length }); put(salt);
                put(new[] { flags }); put(vaultId); put(skId); put(masterWrap); put(nonce); put(BitConverter.GetBytes(plain.Length));
                var header = h.ToArray();
                byte[] c, t; Gcm.EncryptRaw(dataKey, nonce, plain, header, out c, out t);
                var file = new byte[header.Length + c.Length + t.Length];
                Buffer.BlockCopy(header, 0, file, 0, header.Length); Buffer.BlockCopy(c, 0, file, header.Length, c.Length); Buffer.BlockCopy(t, 0, file, header.Length + c.Length, t.Length);
                LastNonce = nonce; return file;
            }
            finally { Gcm.Wipe(plain); }
        }
        static readonly object saveGate = new object();
        public void Save()
        {
            var bytes = Serialize();
            lock (saveGate)
            {
                WriteAtomic(Path, bytes, true);
                if (KeepBackups) DailyBackup(Path, bytes);
            }
        }
        // one encrypted copy a day: backups\vault-yyyy-MM-dd.hfvault (the same encryption - it's the vault file itself), the newest 14
        public static void DailyBackup(string path, byte[] bytes)
        {
            try
            {
                var dir = System.IO.Path.Combine(System.IO.Path.GetDirectoryName(path), "backups"); Directory.CreateDirectory(dir);
                var f = System.IO.Path.Combine(dir, "vault-" + DateTime.Now.ToString("yyyy-MM-dd") + ".hfvault");
                WriteAtomic(f, bytes, false);
                foreach (var old in Directory.GetFiles(dir, "vault-*.hfvault").OrderByDescending(x => x).Skip(14)) try { File.Delete(old); } catch { }
            }
            catch { }
        }
        public static void WriteAtomic(string path, byte[] bytes, bool keepBak)
        {
            Directory.CreateDirectory(System.IO.Path.GetDirectoryName(path));
            var tmp = path + ".tmp";
            using (var f = new FileStream(tmp, FileMode.Create, FileAccess.Write, FileShare.None, 4096, FileOptions.WriteThrough)) { f.Write(bytes, 0, bytes.Length); f.Flush(true); }
            for (int i = 0; ; i++)
            {
                try { if (File.Exists(path)) File.Replace(tmp, path, keepBak ? path + ".bak" : null, true); else File.Move(tmp, path); break; }
                catch (IOException) { if (i >= 4) { try { File.Delete(tmp); } catch { } throw; } Thread.Sleep(100 * (i + 1)); }
            }
        }

        // ---- an encrypted backup with its own password (Argon2id, no Secret Key) - Restore opens it with that password alone
        public static void WriteExport(string path, byte[] password, FinData data)
        {
            var v = NewExport(path, password, data);
            try { WriteAtomic(path, v.Serialize(), false); } finally { v.Forget(); }
        }
        // 1.6: a backup being made (Receipts.WriteBackup adds the receipts to it) - call Forget when done
        internal static Vault NewExport(string path, byte[] password, FinData data)
        {
            var v = new Vault { Path = path, dataKey = Rng.Bytes(32), vaultId = Rng.Bytes(16), KeepBackups = false }; v.Data = data;
            try { v.SetMaster(password, null, KdfArgon2id); return v; } catch { v.Forget(); throw; }
        }
        // wipes the key; the data stays with whoever has it
        internal void Forget() { Gcm.Wipe(dataKey); dataKey = null; Data = null; }
        public static FinData ReadExport(string path, byte[] password)
        {
            var v = OpenBytes(path, ReadFile(path), password, null, null);
            try { return v.Data; } finally { Gcm.Wipe(v.dataKey); v.dataKey = null; }
        }

        // ---- 1.2: the key part of the header for the phone copy (PhoneCopy.cs), byte for byte as in the vault file: the KDF and its
        // parameters, the salt, the flags, the vault id, the Secret Key id and the master wrap. The phone unwraps the data key from it with
        // the master password and the Secret Key - exactly what a new PC needs. Nothing about the key header changes here.
        public byte[] KeyHeader()
        {
            if (dataKey == null || masterWrap == null || salt == null) throw new VaultException("The vault is locked.");
            var h = new MemoryStream(); Action<byte[]> put = b => h.Write(b, 0, b.Length);
            put(KdfParamBytes()); put(new[] { (byte)salt.Length }); put(salt); put(new[] { flags }); put(vaultId); put(skId); put(masterWrap);
            return h.ToArray();
        }
        // the length of a key header starting at `start` (-1 if it isn't one)
        public static int KeyHeaderLength(byte[] file, int start)
        {
            int dummy; var v = ParseKeyHeader(file, start, out dummy); return v == null ? -1 : dummy - start;
        }
        static Vault ParseKeyHeader(byte[] file, int start, out int end)
        {
            end = -1; var v = new Vault(); int p = start;
            Func<int, byte[]> take = n => { if (n < 0 || p + n > file.Length) return null; var r = new byte[n]; Buffer.BlockCopy(file, p, r, 0, n); p += n; return r; };
            var k = take(1); if (k == null) return null; v.kdf = k[0];
            if (v.kdf == KdfPbkdf2) { var b = take(4); if (b == null) return null; v.iterations = BitConverter.ToInt32(b, 0); }
            else if (v.kdf == KdfArgon2id) { var b = take(12); if (b == null) return null; v.argM = BitConverter.ToInt32(b, 0); v.argT = BitConverter.ToInt32(b, 4); v.argP = BitConverter.ToInt32(b, 8); }
            else return null;
            var sl = take(1); if (sl == null) return null; v.salt = take(sl[0]); if (v.salt == null) return null;
            var fl = take(1); if (fl == null || (fl[0] & ~FlagSecretKey) != 0) return null; v.flags = fl[0];
            v.vaultId = take(16); v.skId = take(8); v.masterWrap = take(Gcm.NonceSize + 32 + Gcm.TagSize);
            if (v.vaultId == null || v.skId == null || v.masterWrap == null) return null;
            end = p; return v;
        }
        // master password (+ the Secret Key typed, or the one this PC keeps) -> the data key of a key header
        public static byte[] UnwrapKeyHeader(byte[] keyHeader, byte[] password, byte[] secretKey)
        {
            int end; var v = ParseKeyHeader(keyHeader, 0, out end);
            if (v == null || end != keyHeader.Length) throw new VaultException(Damaged);
            byte[] sk = null;
            if (v.UsesSecretKey)
            {
                sk = secretKey != null ? (byte[])secretKey.Clone() : SecretKey.Load(v.vaultId, v.skId);
                if (sk == null) throw new SecretKeyNeededException("This needs the vault's Secret Key.");
                if (!SecretKey.Id(sk).SequenceEqual(v.skId)) { Gcm.Wipe(sk); throw new SecretKeyNeededException("That Secret Key isn't the one for this vault - check your Emergency Kit."); }
            }
            try
            {
                var kek = v.MasterKek(password, sk);
                try { return Gcm.Open(kek, v.masterWrap, v.AadMaster()); }
                catch (AuthFailedException) { throw new VaultException("Wrong master password (or the file was changed)."); }
                finally { Gcm.Wipe(kek); }
            }
            finally { Gcm.Wipe(sk); }
        }

        // --snap pictures only: a vault with made-up data and no key
        public static Vault Pretend(FinData d) { var v = new Vault { Data = d, kdf = KdfArgon2id, argM = ArgonMemoryKiB, argT = ArgonPasses, argP = ArgonLanes, flags = FlagSecretKey }; return v; }

        public byte[] DataKeyCopy() { return dataKey == null ? null : (byte[])dataKey.Clone(); }
        public bool Unlocked { get { return dataKey != null; } }
        public void Dispose() { Gcm.Wipe(dataKey); dataKey = null; Data = new FinData(); }
    }

    // ---- the Secret Key (Hallow Keys' scheme with its own prefix and domain strings): "HF-" + 30 characters in five groups of six,
    // 26 carry the 128-bit key (base32, no 0/O/1/I) and the last 4 are a checksum, so a typo is caught before anything is tried.
    public static class SecretKey
    {
        public const int Size = 16;
        const string Alphabet = "ABCDEFGHJKLMNPQRSTUVWXYZ23456789";
        public static byte[] New() { return Rng.Bytes(Size); }
        public static byte[] Id(byte[] key)
        {
            using (var sha = SHA256.Create()) { var h = sha.ComputeHash(Encoding.ASCII.GetBytes("HallowFinancials-SecretKey-Id").Concat(key).ToArray()); var o = new byte[8]; Buffer.BlockCopy(h, 0, o, 0, 8); Array.Clear(h, 0, h.Length); return o; }
        }
        static int[] Checksum(byte[] key)
        {
            using (var sha = SHA256.Create())
            {
                var h = sha.ComputeHash(Encoding.ASCII.GetBytes("HallowFinancials-SecretKey-Check").Concat(key).ToArray());
                int v = (h[0] << 12) | (h[1] << 4) | (h[2] >> 4);
                return new[] { (v >> 15) & 31, (v >> 10) & 31, (v >> 5) & 31, v & 31 };
            }
        }
        public static string Format(byte[] key)
        {
            if (key == null || key.Length != Size) throw new ArgumentException("key");
            var sb = new StringBuilder(); int buf = 0, bits = 0;
            foreach (var x in key) { buf = (buf << 8) | x; bits += 8; while (bits >= 5) { sb.Append(Alphabet[(buf >> (bits - 5)) & 31]); bits -= 5; } buf &= (1 << bits) - 1; }
            sb.Append(Alphabet[(buf << (5 - bits)) & 31]);
            foreach (var c in Checksum(key)) sb.Append(Alphabet[c]);
            var s = sb.ToString();
            return "HF-" + string.Join("-", Enumerable.Range(0, 5).Select(i => s.Substring(i * 6, 6)));
        }
        public static byte[] Parse(string text, out string error)
        {
            error = null;
            var s = new string((text ?? "").ToUpperInvariant().Where(char.IsLetterOrDigit).ToArray());
            if (s.Length == 32 && s.StartsWith("HF")) s = s.Substring(2);
            if (s.Length == 0) { error = "Type or paste your Secret Key (it starts with HF-)."; return null; }
            foreach (var c in s) if (Alphabet.IndexOf(c) < 0) { error = "\"" + c + "\" isn't in a Secret Key (they never use 0, O, 1 or I) - check that character."; return null; }
            if (s.Length != 30) { error = "A Secret Key has 30 characters after HF- (this has " + s.Length + ")."; return null; }
            var key = new byte[Size]; int buf = 0, bits = 0, p = 0;
            for (int i = 0; i < 26; i++)
            {
                buf = (buf << 5) | Alphabet.IndexOf(s[i]); bits += 5;
                if (bits >= 8) { if (p < Size) key[p++] = (byte)(buf >> (bits - 8)); bits -= 8; buf &= (1 << bits) - 1; }
            }
            if (buf != 0) { error = "That isn't a valid Secret Key - check it for typos."; return null; }
            var chk = Checksum(key);
            for (int i = 0; i < 4; i++) if (Alphabet[chk[i]] != s[26 + i]) { Array.Clear(key, 0, Size); error = "That Secret Key has a typo somewhere (its check letters don't match) - compare it with your Emergency Kit."; return null; }
            return key;
        }
        static readonly byte[] Entropy = Encoding.ASCII.GetBytes("HallowFinancials-SecretKey-v1");
        static string FileFor(byte[] vaultId) { return System.IO.Path.Combine(FinSettings.Dir, "secret-key-" + BitConverter.ToString(vaultId, 0, 8).Replace("-", "").ToLowerInvariant() + ".bin"); }
        public static void Store(byte[] vaultId, byte[] key)
        {
            if (Snap.On) return;
            Directory.CreateDirectory(FinSettings.Dir);
            var blob = new byte[Size + 16]; Buffer.BlockCopy(vaultId, 0, blob, 0, 16); Buffer.BlockCopy(key, 0, blob, 16, Size);
            try { Vault.WriteAtomic(FileFor(vaultId), ProtectedData.Protect(blob, Entropy, DataProtectionScope.CurrentUser), false); }
            finally { Array.Clear(blob, 0, blob.Length); }
        }
        public static byte[] Load(byte[] vaultId, byte[] wantedId)
        {
            try
            {
                var f = FileFor(vaultId); if (!File.Exists(f)) return null;
                var blob = ProtectedData.Unprotect(File.ReadAllBytes(f), Entropy, DataProtectionScope.CurrentUser);
                try
                {
                    if (blob.Length != Size + 16 || !blob.Take(16).SequenceEqual(vaultId)) return null;
                    var key = blob.Skip(16).Take(Size).ToArray();
                    if (wantedId != null && !Id(key).SequenceEqual(wantedId)) { Array.Clear(key, 0, key.Length); return null; }
                    return key;
                }
                finally { Array.Clear(blob, 0, blob.Length); }
            }
            catch { return null; }
        }
        // does this PC keep the Secret Key the vault file asks for?
        public static bool HasFor(byte[] file)
        {
            var v = Vault.PeekHeader(file); if (v == null) return false; if (!v.UsesSecretKey) return true;
            var k = Load(v.VaultId, v.SkId); if (k == null) return false; Array.Clear(k, 0, k.Length); return true;
        }
    }

    // ---- Windows Hello unlock (Hallow Keys' way): the data key kept by DPAPI for this Windows user, released after Windows Hello says
    // it's you. Convenience, not extra security - the master password always works.
    public static class Hello
    {
        static string FilePath { get { return System.IO.Path.Combine(FinSettings.Dir, "hello.bin"); } }
        static readonly byte[] Entropy = Encoding.ASCII.GetBytes("HallowFinancials-Hello-v1");
        public static bool Enabled { get { return File.Exists(FilePath); } }
        public static void Enable(byte[] dataKey) { Directory.CreateDirectory(FinSettings.Dir); File.WriteAllBytes(FilePath, ProtectedData.Protect(dataKey, Entropy, DataProtectionScope.CurrentUser)); }
        public static void Disable() { try { if (File.Exists(FilePath)) { File.WriteAllBytes(FilePath, new byte[256]); File.Delete(FilePath); } } catch { } }
        // developer tests only (a test folder): HALLOW_FIN_HELLO_STUB = ok | cancel
        static string Stub { get { return FinSettings.TestDir != null ? Environment.GetEnvironmentVariable("HALLOW_FIN_HELLO_STUB") : null; } }
        public static bool Available()
        {
            if (Stub != null) return true;
            try { var op = Windows.Security.Credentials.UI.UserConsentVerifier.CheckAvailabilityAsync(); return Wait(op, 5000) == Windows.Security.Credentials.UI.UserConsentVerifierAvailability.Available; }
            catch { return false; }
        }
        public static byte[] Unlock(out string error)
        {
            error = null;
            if (!Enabled) { error = "Windows Hello isn't set up for Hallow Financials."; return null; }
            bool ok;
            if (Stub != null) ok = Stub == "ok";
            else
            {
                try { var op = Windows.Security.Credentials.UI.UserConsentVerifier.RequestVerificationAsync("Unlock Hallow Financials"); ok = Wait(op, 120000) == Windows.Security.Credentials.UI.UserConsentVerificationResult.Verified; }
                catch (Exception e) { error = "Windows Hello didn't work: " + e.Message; return null; }
            }
            if (!ok) { error = "Windows Hello didn't confirm it's you."; return null; }
            try { return ProtectedData.Unprotect(File.ReadAllBytes(FilePath), Entropy, DataProtectionScope.CurrentUser); }
            catch { error = "The saved Windows Hello key can't be read - unlock with your master password and turn Windows Hello on again."; return null; }
        }
        static T Wait<T>(Windows.Foundation.IAsyncOperation<T> op, int ms)
        {
            var t0 = Environment.TickCount;
            while (op.Status == Windows.Foundation.AsyncStatus.Started && Environment.TickCount - t0 < ms) Thread.Sleep(20);
            return op.Status == Windows.Foundation.AsyncStatus.Completed ? op.GetResults() : default(T);
        }
    }
}
