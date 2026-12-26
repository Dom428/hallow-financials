// Hallow Financials 1.4 - off-PC backup: copies of the encrypted vault, byte for byte the file as it's stored (never a plaintext export),
// kept somewhere other than this PC - a USB drive (recognised by its volume ID, whatever drive letter it gets), a NAS or network folder,
// or any folder you pick. Made by themselves whenever the place can be reached (a USB drive moments after it's plugged in; otherwise at
// most once an hour), and by Back up now. Every copy is read back and compared before it counts; the newest N are kept (only this vault's
// own "vault-<id>-<time>.hfvault" files in the "Hallow Financials backups" folder are ever removed). A copy opens only with the master
// password and the Secret Key, exactly like the vault - the vault file format is unchanged, so Hallow Financials 1.0-1.3 open it too.
// No vault key is needed to make one, so backups run while the vault is locked.
//
// status.json "offsite" (the family contract shared with Hallow Keys 2.26): on, kind (usb / nas / folder / null), last (local time),
// state (ok / due / failed / waiting / off) and syncOnly - numbers, times and fixed words only, never a path, share, label or file name.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Windows.Interop;
using System.Windows.Threading;

namespace HallowFinancials
{
    public static class Offsite
    {
        public const string FolderName = "Hallow Financials backups";
        public const int DueDays = 30, DefaultKeep = 10, RemindEveryDays = 7;
        public static readonly int[] KeepChoices = { 5, 10, 20, 30 };
        static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

        // ---- drives: root + volume ID. Developer tests swap in temp folders standing in for USB drives (never the real devices).
        public class Drive { public string Root, Id; }
        public static List<Drive> TestDrives = new List<Drive>();
        public static Func<List<Drive>> Drives = () => { if (FinSettings.TestDir != null || Snap.On) lock (TestDrives) return new List<Drive>(TestDrives); return RealDrives(); };
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        static extern bool GetVolumeInformation(string root, StringBuilder name, int nameSize, out uint serial, out uint maxLen, out uint flags, StringBuilder fs, int fsSize);
        static List<Drive> RealDrives()
        {
            var l = new List<Drive>();
            try
            {
                foreach (var d in DriveInfo.GetDrives())
                {
                    try
                    {
                        if (d.DriveType != DriveType.Removable && d.DriveType != DriveType.Fixed) continue;
                        if (!d.IsReady) continue;
                        var id = VolumeId(d.RootDirectory.FullName); if (id != null) l.Add(new Drive { Root = d.RootDirectory.FullName, Id = id });
                    }
                    catch { }
                }
            }
            catch { }
            return l;
        }
        // the volume serial number ("1A2B-3C4D"): set when the drive was formatted, the same whatever letter Windows gives it
        public static string VolumeId(string root)
        {
            uint serial, max, fl;
            if (!GetVolumeInformation(root, null, 0, out serial, out max, out fl, null, 0)) return null;
            return (serial >> 16).ToString("X4") + "-" + (serial & 0xFFFF).ToString("X4");
        }
        static string SystemRoot { get { try { return Path.GetPathRoot(Environment.SystemDirectory); } catch { return @"C:\"; } } }

        // ---- picking a place
        // "nas" for a network path (\\server\share or a mapped network drive), otherwise "folder"
        public static string KindOf(string path)
        {
            if (string.IsNullOrEmpty(path)) return null;
            if (path.StartsWith(@"\\")) return "nas";
            try { var r = Path.GetPathRoot(path); if (!string.IsNullOrEmpty(r) && new DriveInfo(r).DriveType == DriveType.Network) return "nas"; } catch { }
            return "folder";
        }
        // a folder on a USB drive -> that drive's volume ID and the folder inside it ("" = the drive itself); null + why when it isn't one
        public static string UsbFor(string path, out string relative, out string error)
        {
            relative = null; error = null;
            if (string.IsNullOrEmpty(path)) { error = "Pick the USB drive."; return null; }
            if (KindOf(path) == "nas") { error = "That's a network folder - use \"A NAS, network or other folder\" for it."; return null; }
            var full = Path.GetFullPath(path);
            var drive = Drives().Where(d => full.StartsWith(d.Root, StringComparison.OrdinalIgnoreCase)).OrderByDescending(d => d.Root.Length).FirstOrDefault();
            if (drive == null) { error = "Hallow Financials can't tell which drive that is - plug the USB drive in and pick it again."; return null; }
            if (FinSettings.TestDir == null && string.Equals(drive.Root, SystemRoot, StringComparison.OrdinalIgnoreCase)) { error = "That's this PC's own drive - pick the USB drive."; return null; }
            relative = full.Substring(drive.Root.Length).Trim('\\');
            return drive.Id;
        }
        // where the backups go now - null while it can't be reached (the USB drive isn't plugged in, the NAS is offline)
        public static string Resolve(string kind, string path, string volume)
        {
            try
            {
                if (kind == "usb")
                {
                    var d = Drives().FirstOrDefault(x => string.Equals(x.Id, volume, StringComparison.OrdinalIgnoreCase)); if (d == null) return null;
                    var b = string.IsNullOrEmpty(path) ? d.Root : Path.Combine(d.Root, path);
                    return Directory.Exists(b) ? Path.Combine(b, FolderName) : null;
                }
                if ((kind == "nas" || kind == "folder") && !string.IsNullOrEmpty(path)) return Directory.Exists(path) ? Path.Combine(path, FolderName) : null;
            }
            catch { }
            return null;
        }
        public static string Describe(string kind)
        {
            return kind == "usb" ? "USB drive" : kind == "nas" ? "NAS or network folder" : kind == "folder" ? "Folder" : "Not set up";
        }

        // ---- one backup: the vault file as stored, written next to its final name, read back and compared, then the oldest beyond `keep` go
        public class Result { public bool Ok, Wrote; public string Error, File; public int Kept, Removed, Receipts; }
        public static Action<string> TestAfterWrite;   // developer tests only: damages a copy to prove the check catches it
        // 1.6: and the receipt files beside the vault (Receipts.cs), as they are, into "receipts-<id>" there - new ones only, each read back. They're
        // never removed from the backup folder: which older copy still needs one can't be told without opening it.
        public static Result BackUp(string vaultPath, string dir, int keep, DateTime now)
        {
            var r = BackUpVault(vaultPath, dir, keep, now); if (!r.Ok) return r;
            try
            {
                var id = Vault.PeekHeader(Vault.ReadFile(vaultPath)).VaultId;
                var c = Receipts.CopyFiles(Receipts.Dir(vaultPath, id), Receipts.BackupDir(dir, id)); r.Receipts = c.New;
                if (c.Failed > 0) { r.Ok = false; r.Error = "The vault was backed up, but " + c.Failed + " receipt" + (c.Failed == 1 ? "" : "s") + " couldn't be copied: " + c.Error; }
            }
            catch (Exception e) { r.Ok = false; r.Error = "The vault was backed up, but its receipts couldn't be copied (" + e.GetType().Name + ")."; }
            return r;
        }
        static Result BackUpVault(string vaultPath, string dir, int keep, DateTime now)
        {
            var r = new Result();
            try
            {
                var bytes = Vault.ReadFile(vaultPath); var head = Vault.PeekHeader(bytes);
                if (head == null) { r.Error = "The vault file couldn't be read, so nothing was copied - your earlier backups are untouched."; return r; }
                var prefix = "vault-" + PhoneOutbox.Hex(head.VaultId).Substring(0, 16) + "-";
                Directory.CreateDirectory(dir);
                var mine = Mine(dir, prefix);
                var hash = Sha(bytes);
                // unchanged since the newest copy: check that copy still reads back the same, and that counts as a backup
                var newest = mine.FirstOrDefault();
                if (newest != null) { try { if (Sha(System.IO.File.ReadAllBytes(newest)).SequenceEqual(hash)) { r.Ok = true; r.File = Path.GetFileName(newest); r.Kept = mine.Count; r.Removed = Prune(mine, keep); r.Kept -= r.Removed; return r; } } catch { } }
                var name = prefix + now.ToString("yyyy-MM-dd-HHmmss", Inv);
                var path = Path.Combine(dir, name + ".hfvault");
                for (int n = 2; System.IO.File.Exists(path); n++) path = Path.Combine(dir, name + "-" + n + ".hfvault");
                var tmp = Path.Combine(dir, "~" + Path.GetFileName(path) + ".tmp");
                try
                {
                    using (var f = new FileStream(tmp, FileMode.Create, FileAccess.Write, FileShare.None, 4096, FileOptions.WriteThrough)) { f.Write(bytes, 0, bytes.Length); f.Flush(true); }
                    System.IO.File.Move(tmp, path);
                }
                finally { try { if (System.IO.File.Exists(tmp)) System.IO.File.Delete(tmp); } catch { } }
                if (TestAfterWrite != null) TestAfterWrite(path);
                byte[] back = null; try { back = System.IO.File.ReadAllBytes(path); } catch { }
                if (back == null || !Sha(back).SequenceEqual(hash) || Vault.PeekHeader(back) == null)
                {
                    try { System.IO.File.Delete(path); } catch { }   // the copy this run just wrote, never an older one
                    r.Error = "The copy didn't read back the same, so it was removed - your earlier backups are untouched. Check the drive or folder."; return r;
                }
                r.Ok = true; r.Wrote = true; r.File = Path.GetFileName(path);
                mine = Mine(dir, prefix); r.Removed = Prune(mine, keep); r.Kept = mine.Count - r.Removed;
                return r;
            }
            catch (VaultException e) { r.Error = e.Message; return r; }
            catch (IOException e) { r.Error = "Couldn't write the backup: " + e.Message; return r; }
            catch (UnauthorizedAccessException e) { r.Error = "Couldn't write the backup: " + e.Message; return r; }
            catch (Exception e) { r.Error = "Couldn't make the backup (" + e.GetType().Name + ")."; return r; }
        }
        // this vault's copies in the folder, newest first (the time is in the name)
        static List<string> Mine(string dir, string prefix)
        {
            return Directory.GetFiles(dir, prefix + "*.hfvault").Where(f => Path.GetFileName(f).StartsWith(prefix, StringComparison.OrdinalIgnoreCase) && f.EndsWith(".hfvault", StringComparison.OrdinalIgnoreCase))
                .OrderByDescending(f => Path.GetFileName(f), StringComparer.OrdinalIgnoreCase).ToList();
        }
        static int Prune(List<string> mine, int keep)
        {
            int n = 0;
            foreach (var old in mine.Skip(Math.Max(1, keep))) { try { System.IO.File.Delete(old); n++; } catch { } }
            return n;
        }
        static byte[] Sha(byte[] b) { using (var s = SHA256.Create()) return s.ComputeHash(b); }

        // ---- restoring: a copy of THIS vault opens with the data key that's unlocked now (a password change re-wraps the same key)
        public static FinData ReadCopy(byte[] file, byte[] dataKey, byte[] vaultId)
        {
            var head = Vault.PeekHeader(file);
            if (head == null) throw new VaultException("That isn't a Hallow Financials vault backup.");
            if (!head.VaultId.SequenceEqual(vaultId)) throw new VaultException("That isn't a copy of this vault, so it can't replace it. (An encrypted backup you saved with its own password opens with Restore from backup under Export and backup.)");
            Vault v;
            try { v = Vault.OpenBytes(null, file, null, dataKey, null); } catch (VaultException) { throw new VaultException("That backup is damaged or was changed - it can't be used."); }
            var d = v.Data; v.Dispose(); return d;
        }
        // the time a copy was made, from its name ("vault-<id>-yyyy-MM-dd-HHmmss"), else the file's own time
        public static DateTime MadeAt(string file)
        {
            var n = Path.GetFileNameWithoutExtension(file) ?? ""; DateTime t;
            var m = System.Text.RegularExpressions.Regex.Match(n, @"(\d{4}-\d{2}-\d{2}-\d{6})");
            if (m.Success && DateTime.TryParseExact(m.Groups[1].Value, "yyyy-MM-dd-HHmmss", Inv, DateTimeStyles.None, out t)) return t;
            m = System.Text.RegularExpressions.Regex.Match(n, @"(\d{4}-\d{2}-\d{2})");
            if (m.Success && DateTime.TryParseExact(m.Groups[1].Value, "yyyy-MM-dd", Inv, DateTimeStyles.None, out t)) return t;
            try { return System.IO.File.GetLastWriteTime(file); } catch { return DateTime.MinValue; }
        }

        // ---- the state for status.json and Settings
        public static DateTime? When(string iso) { DateTime t; return DateTime.TryParse(iso, Inv, DateTimeStyles.None, out t) ? t : (DateTime?)null; }
        public static bool IsOn(FinSettings s) { return s.OffsiteOn && s.OffsiteKind != null; }
        public static bool IsDue(FinSettings s, DateTime now)
        {
            if (!IsOn(s)) return false;
            var since = When(s.OffsiteLast) ?? When(s.OffsiteSince); if (since == null) return false;
            return (now - since.Value).TotalDays >= DueDays;
        }
        // reachable: what the last look found (null = not looked yet)
        public static string State(FinSettings s, bool? reachable, DateTime now)
        {
            if (!IsOn(s)) return "off";
            if (s.OffsiteFailed) return "failed";
            if (IsDue(s, now)) return "due";
            if (reachable == false || When(s.OffsiteLast) == null) return "waiting";
            return "ok";
        }
        public static Dictionary<string, object> Status(FinSettings s, bool? reachable, bool phoneCopyOn, DateTime now)
        {
            var last = When(s.OffsiteLast); bool on = IsOn(s);
            return new Dictionary<string, object> {
                { "on", on }, { "kind", s.OffsiteKind }, { "last", last == null ? null : Family.Time(last.Value) }, { "state", State(s, reachable, now) },
                { "syncOnly", phoneCopyOn && (!on || last == null) } };
        }
    }

    // ---- a hidden window that hears "a drive was plugged in" (top-level, never shown, so Windows' broadcast reaches it)
    public sealed class DeviceWatch : IDisposable
    {
        HwndSource src; readonly Action arrived;
        public DeviceWatch(Action arrived)
        {
            this.arrived = arrived;
            src = new HwndSource(new HwndSourceParameters("Hallow Financials drives") { Width = 0, Height = 0, WindowStyle = 0 });
            src.AddHook(Hook);
        }
        IntPtr Hook(IntPtr h, int msg, IntPtr w, IntPtr l, ref bool handled)
        {
            if (msg == 0x0219 && w.ToInt64() == 0x8000) arrived();   // WM_DEVICECHANGE, DBT_DEVICEARRIVAL
            return IntPtr.Zero;
        }
        public void Dispose() { if (src != null) { src.Dispose(); src = null; } }
    }

    public partial class Controller
    {
        // ---------------- 1.4: off-PC backup (Offsite.cs). Looked at every minute and when a drive arrives; backs up when the place can be
        // reached - right away when it has just become reachable, otherwise at most once an hour (an unchanged vault only re-checks the newest copy).
        DispatcherTimer offsiteTimer, arriveTimer; DeviceWatch devices;
        public bool OffsiteBusy; public bool? OffsiteReachable;
        void StartOffsite()
        {
            offsiteTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(60) }; offsiteTimer.Tick += (s, e) => OffsiteTick(false, null); offsiteTimer.Start();
            ui.BeginInvoke(new Action(() => OffsiteTick(false, null)), DispatcherPriority.ApplicationIdle);
            if (!FinSettings.Headless) try { devices = new DeviceWatch(DeviceArrived); } catch { }
        }
        // a drive was plugged in: give Windows a few seconds to mount it, then look
        public void DeviceArrived()
        {
            if (arriveTimer == null) { arriveTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(3) }; arriveTimer.Tick += (s, e) => { arriveTimer.Stop(); OffsiteTick(true, null); }; }
            arriveTimer.Stop(); arriveTimer.Start();
        }
        public void BackUpNow(Action<string> done) { OffsiteTick(true, done ?? (m => { })); }
        void OffsiteTick(bool arrived, Action<string> done)
        {
            bool manual = done != null;
            if (SnapMode) return;
            if (S.OffsiteKind == null || (!S.OffsiteOn && !manual)) { if (done != null) done("Pick where the backups go first."); return; }
            if (OffsiteBusy) { if (done != null) done("A backup is being made right now."); return; }
            if (!HasVault) { if (done != null) done("There's no vault to back up yet."); return; }
            string kind = S.OffsiteKind, path = S.OffsitePath, vol = S.OffsiteVolume; int keep = S.OffsiteKeep; var lastTry = Offsite.When(S.OffsiteLastTry);
            bool wasReachable = OffsiteReachable == true; OffsiteBusy = true;
            new Thread(() =>
            {
                var dir = Offsite.Resolve(kind, path, vol); bool reachable = dir != null; Offsite.Result r = null;
                if (reachable && (manual || arrived || !wasReachable || lastTry == null || (DateTime.Now - lastTry.Value).TotalMinutes >= 60))
                    r = Offsite.BackUp(FinSettings.VaultPath, dir, keep, DateTime.Now);
                ui.BeginInvoke(new Action(() =>
                {
                    OffsiteBusy = false; bool changed = OffsiteReachable != reachable || r != null; OffsiteReachable = reachable;
                    string msg = null;
                    if (S.OffsiteKind == kind && S.OffsitePath == path && S.OffsiteVolume == vol)
                    {
                        if (r != null)
                        {
                            S.OffsiteLastTry = DateTime.Now.ToString("s");
                            if (r.Ok) { S.OffsiteLast = DateTime.Now.ToString("s"); S.OffsiteProblem = null; S.OffsiteFailed = false; }
                            else { S.OffsiteProblem = r.Error; S.OffsiteFailed = true; }
                            S.Save(); Log(r.Ok ? (r.Wrote ? "off-PC backup made (" + r.Kept + " kept)" : "off-PC backup checked") : "off-PC backup failed");
                            msg = r.Ok ? (r.Wrote || r.Receipts > 0 ? "Backed up off this PC and checked." : "Nothing changed since the last backup - it was checked and still reads back the same.") : r.Error;
                        }
                        else if (!reachable) msg = kind == "usb" ? "The backup drive isn't plugged in - plug it in and it backs up by itself." : "The backup folder can't be reached right now - it backs up by itself when it can.";
                        RemindOffsite(DateTime.Now);
                    }
                    if (changed) { WriteStatus(); if (main != null && done == null) main.Refresh(); }
                    if (done != null) done(msg);
                }));
            }) { IsBackground = true, Name = "off-PC backup" }.Start();
        }
        // the 30-day reminder (then once a week while it stays due) - no path, no drive name
        void RemindOffsite(DateTime now)
        {
            if (!Offsite.IsDue(S, now)) return;
            var r = Offsite.When(S.OffsiteReminded); if (r != null && (now - r.Value).TotalDays < Offsite.RemindEveryDays) return;
            S.OffsiteReminded = now.ToString("s"); S.Save();
            Notify("Off-PC backup is due", "Hallow Financials hasn't been backed up off this PC for over " + Offsite.DueDays + " days. " + (S.OffsiteKind == "usb" ? "Plug in your backup drive" : "Check that the backup folder can be reached") + " - it backs up by itself.");
        }
        // Settings: a new place (kind null = forget the place; the copies already made stay where they are)
        public void SetOffsite(string kind, string path, string volume)
        {
            S.OffsiteKind = kind; S.OffsitePath = kind == null ? null : path; S.OffsiteVolume = kind == "usb" ? volume : null;
            S.OffsiteOn = kind != null; S.OffsiteSince = kind == null ? null : DateTime.Now.ToString("s");
            S.OffsiteLast = null; S.OffsiteLastTry = null; S.OffsiteProblem = null; S.OffsiteFailed = false; S.OffsiteReminded = null; OffsiteReachable = null;
            S.Save(); Log(kind == null ? "off-PC backup: no place" : "off-PC backup: " + kind); WriteStatus();
        }
        public void SetOffsiteOn(bool on)
        {
            S.OffsiteOn = on && S.OffsiteKind != null; if (on) { S.OffsiteSince = DateTime.Now.ToString("s"); S.OffsiteReminded = null; }
            S.Save(); Log("off-PC backup " + (S.OffsiteOn ? "on" : "off")); WriteStatus();
        }
        public string OffsiteDir() { return Offsite.Resolve(S.OffsiteKind, S.OffsitePath, S.OffsiteVolume); }

        // ---------------- 1.4: Restore from a backup (an off-PC copy, a daily copy, or a before-restore copy - the vault file as it was stored).
        // What you have now is kept first as backups\before-restore-<time>.hfvault, so a restore can itself be undone the same way.
        public void RestoreCopy(string file, Action<string> done)
        {
            if (V == null) { done("Unlock first."); return; }
            var dk = V.DataKeyCopy(); var vid = V.VaultId; RestoreNote = null; int missing = 0;
            var store = SnapMode ? null : new Receipts.Store(V);
            Run(() =>
            {
                try
                {
                    var x = Offsite.ReadCopy(Vault.ReadFile(file), dk, vid);
                    if (store != null) missing = Receipts.BringBack(x, store, Path.GetDirectoryName(file));   // 1.6: receipts that aren't here any more
                    return x;
                }
                finally { Gcm.Wipe(dk); if (store != null) store.Dispose(); }
            }, (data, err) =>
            {
                if (err != null) { done(err); return; }
                if (V == null || !V.VaultId.SequenceEqual(vid)) { done("The vault locked before the backup was opened - try again."); return; }
                done(Replace(data, missing));
            }, "Opening the backup...");
        }
        public string RestoreNote;   // 1.6: after a restore, what to add to "Restored": receipts that couldn't be brought back (null = none)
        // 1.6 (both kinds of restore): keeps what's here now first, then puts the backup's data in its place; null = done
        public string Replace(FinData data, int missingReceipts)
        {
            RestoreNote = missingReceipts == 0 ? null : missingReceipts + " receipt file" + (missingReceipts == 1 ? " isn't" : "s aren't") + " in the backup or on this PC - everything else is back.";
            if (!SnapMode)
            {
                try { Vault.WriteAtomic(Path.Combine(FinSettings.Dir, "backups", "before-restore-" + DateTime.Now.ToString("yyyy-MM-dd-HHmmss", CultureInfo.InvariantCulture) + ".hfvault"), Vault.ReadFile(FinSettings.VaultPath), false); }
                catch (Exception e) { return "Nothing was restored: what you have now couldn't be kept first (" + e.Message + ")."; }
            }
            data.Fix(); data.ReceiptsGone.Clear();   // the 15 days for receipts only the replaced data had start now
            V.Data = data; Log("restored from a backup");
            return Save();
        }
        // the lock screen with no vault yet (a new or rebuilt PC): put a backup in place as the vault, then unlock it as usual
        public string PlaceBackup(string file)
        {
            if (SnapMode) return null;
            if (HasVault) return "There's a vault on this PC already - unlock it and use Settings > Restore from a backup.";
            try
            {
                var b = Vault.ReadFile(file);
                if (Vault.PeekHeader(b) == null) return "That isn't a Hallow Financials vault backup.";
                // 1.6: its receipts first (they lie next to the copy, encrypted as they are)
                var id = Vault.PeekHeader(b).VaultId;
                var cr = Receipts.CopyFiles(Receipts.BackupDir(Path.GetDirectoryName(file), id), Receipts.Dir(FinSettings.VaultPath, id));
                if (cr.Failed > 0) return "Couldn't bring back " + cr.Failed + " of the backup's receipts (" + cr.Error + "), so nothing was changed - try again.";
                Vault.WriteAtomic(FinSettings.VaultPath, b, false);
            }
            catch (VaultException e) { return e.Message; }
            catch (Exception e) { return "Couldn't use that backup: " + e.Message; }
            Log("vault placed from a backup"); Fire(); return null;
        }

        // ---------------- 1.4: Change sync folder - the phone copy and its outboxes are copied to the new folder and checked, then the app
        // switches to it and writes a fresh phone copy there. The old folder is left exactly as it was; for 30 days its outboxes are still read
        // (never written), in case the phone sends expenses there before you re-pick its files.
        public void MovePhoneCopy(string to, Action<string> done)
        {
            if (V == null || !PhoneCopyOn) { done(V == null ? "Unlock first." : "The phone copy is off."); return; }
            var from = S.PhoneCopyFolder; var hex = PhoneOutbox.Hex(V.VaultId);
            Run(() => PhoneCopy.CopyFolder(from, to, hex), (r, err) =>
            {
                if (err == null && r.Error != null) err = r.Error;
                if (err != null) { done(err); return; }
                S.PhoneCopyFolder = to; S.PhoneCopyProblem = null; S.PhoneCopyOld = from; S.PhoneCopyOldUntil = DateTime.Now.AddDays(30).ToString("s"); S.PhoneCopyMoved = DateTime.Now.ToString("s");
                S.Save(); Log("phone copy folder changed (" + r.Copied.Count + " files copied)");
                WritePhoneCopy(e => done(e));
            }, "Copying the phone copy...");
        }
        public void ForgetOldPhoneFolder() { S.PhoneCopyOld = null; S.PhoneCopyOldUntil = null; S.Save(); }
        // the old folder, while its outboxes are still read
        public string OldPhoneFolder()
        {
            var until = Offsite.When(S.PhoneCopyOldUntil);
            if (S.PhoneCopyOld == null || until == null || DateTime.Now > until.Value || S.PhoneCopyOld == S.PhoneCopyFolder) return null;
            return S.PhoneCopyOld;
        }
    }
}
