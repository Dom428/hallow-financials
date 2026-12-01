// Hallow Financials settings: %APPDATA%\HallowFinancials\settings.json. NOTHING financial is kept here - no amounts, merchants,
// account names or bill names. Only how the app looks and behaves, plus the few facts the family status needs while the vault is
// locked: the date of the last import and the due dates of upcoming bills (dates only, refreshed each time the vault is unlocked).
using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Threading;

namespace HallowFinancials
{
    [DataContract]
    public class FinSettings
    {
        // developer tests: HALLOW_FIN_TESTDIR = data folder (and a separate pipe); HALLOW_FIN_HEADLESS=1 = no windows or tray.
        public static readonly string TestDir = Env("HALLOW_FIN_TESTDIR");
        public static readonly bool Headless = TestDir != null && Env("HALLOW_FIN_HEADLESS") == "1";
        public static bool Frozen;   // --snap: never saved
        static string Env(string n) { var v = Environment.GetEnvironmentVariable(n); return string.IsNullOrWhiteSpace(v) ? null : v; }
        public static string Dir { get { return TestDir ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "HallowFinancials"); } }
        static string FilePath { get { return Path.Combine(Dir, "settings.json"); } }
        public static string VaultPath { get { return Path.Combine(Dir, "vault.hfvault"); } }

        [DataMember] public bool UseHallowIcon = true;
        [DataMember] public bool UseHallowAccent = true;
        [DataMember] public string Look = "hallow";        // "hallow" (follow theme.json's mode), "light", "dark"
        [DataMember] public int AutoLockMinutes = 5;        // lock after this long without using the window (and when Windows locks / sleeps)
        [DataMember] public bool UseHello;                  // Windows Hello unlock (the data key kept by DPAPI for this Windows user)
        [DataMember] public bool Reminders = true;          // bill reminders through Hallow Hub's notify (dates only, never amounts)
        [DataMember] public string LastUpdateCheck;
        [DataMember] public string LastCrashShown;
        [DataMember] public bool TrayHintShown;
        // the family status while locked (no amounts, no names)
        [DataMember] public string LastImport;              // yyyy-MM-dd of the newest import or sync
        [DataMember] public List<Reminder> Upcoming;        // the next due date of each bill (+ how many days before to remind)
        [DataMember] public List<string> Notified;          // "billId|yyyy-MM-dd" reminders already sent
        // 1.2: the phone copy (PhoneCopy.cs) - off (null) until you pick a folder; where it goes, when it was last written, the last problem
        [DataMember] public string PhoneCopyFolder;
        [DataMember] public string PhoneCopyWritten;        // ISO time
        [DataMember] public string PhoneCopyProblem;
        // 1.4: Change sync folder - the folder before the last change (its outboxes are still read, never written, until PhoneCopyOldUntil)
        [DataMember] public string PhoneCopyOld;
        [DataMember] public string PhoneCopyOldUntil;      // ISO time
        [DataMember] public string PhoneCopyMoved;         // ISO time of the change (Settings shows what to do on the phone)
        // 1.4: off-PC backup (Offsite.cs) - off until you pick a place. kind: "usb" (OffsiteVolume = the drive's volume ID, OffsitePath = the
        // folder inside the drive), "nas" or "folder" (OffsitePath = the folder); null = not set up. Times are ISO local times.
        [DataMember] public bool OffsiteOn;
        [DataMember] public string OffsiteKind;
        [DataMember] public string OffsitePath;
        [DataMember] public string OffsiteVolume;
        [DataMember] public int OffsiteKeep = Offsite.DefaultKeep;   // the newest this many copies are kept
        [DataMember] public string OffsiteSince;           // when it was set up / turned on (the 30-day "due" counts from here until a first backup)
        [DataMember] public string OffsiteLast;            // the last successful (checked) backup
        [DataMember] public string OffsiteLastTry;
        [DataMember] public string OffsiteProblem;         // the last attempt's problem (shown in Settings, never in status)
        [DataMember] public bool OffsiteFailed;            // the last attempt with the place reachable failed
        [DataMember] public string OffsiteReminded;        // the last "off-PC backup is due" note

        [DataContract] public class Reminder
        {
            [DataMember] public string Id;     // the bill's random id (not its name)
            [DataMember] public string Due;    // yyyy-MM-dd
            [DataMember] public int Days;      // remind this many days before
        }

        [OnDeserializing] void Defaults(StreamingContext c) { UseHallowIcon = true; UseHallowAccent = true; Look = "hallow"; AutoLockMinutes = 5; Reminders = true; OffsiteKeep = Offsite.DefaultKeep; }

        public static FinSettings Load()
        {
            try
            {
                if (File.Exists(FilePath))
                    using (var f = File.OpenRead(FilePath))
                    {
                        var s = (FinSettings)new DataContractJsonSerializer(typeof(FinSettings)).ReadObject(f);
                        if (s != null) { s.Fix(); return s; }
                    }
            }
            catch { }
            var d = new FinSettings(); d.Fix(); return d;
        }
        void Fix()
        {
            if (Look != "light" && Look != "dark") Look = "hallow";
            if (string.IsNullOrWhiteSpace(PhoneCopyFolder)) PhoneCopyFolder = null;
            if (string.IsNullOrWhiteSpace(PhoneCopyOld)) PhoneCopyOld = null;
            if (OffsiteKind != "usb" && OffsiteKind != "nas" && OffsiteKind != "folder") OffsiteKind = null;
            if (OffsiteKind == "usb" && string.IsNullOrWhiteSpace(OffsiteVolume) || OffsiteKind != null && OffsiteKind != "usb" && string.IsNullOrWhiteSpace(OffsitePath)) OffsiteKind = null;
            if (OffsiteKind == null) OffsiteOn = false;
            if (OffsiteKeep <= 0) OffsiteKeep = Offsite.DefaultKeep; OffsiteKeep = Math.Min(100, OffsiteKeep);
            AutoLockMinutes = Math.Max(1, Math.Min(240, AutoLockMinutes));
            if (Upcoming == null) Upcoming = new List<Reminder>();
            if (Notified == null) Notified = new List<string>();
            if (Notified.Count > 200) Notified.RemoveRange(0, Notified.Count - 200);
        }

        static readonly object saveLock = new object();
        public void Save()
        {
            if (Frozen) return;
            lock (saveLock)
            {
                try
                {
                    Directory.CreateDirectory(Dir);
                    var tmp = FilePath + ".tmp";
                    using (var f = File.Create(tmp)) new DataContractJsonSerializer(typeof(FinSettings)).WriteObject(f, this);
                    for (int i = 0; ; i++) { try { if (File.Exists(FilePath)) File.Replace(tmp, FilePath, null); else File.Move(tmp, FilePath); break; } catch { if (i >= 5) throw; Thread.Sleep(50); } }
                }
                catch { }
            }
        }
    }
}
