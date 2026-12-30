using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;

namespace DexOrgan
{
    internal sealed class HistoryEntry
    {
        public const string Pending = "Pending";     // about to move Source -> Dest
        public const string Completed = "Completed";
        public const string Failed = "Failed";
        public const string Restoring = "Restoring"; // about to move Dest -> RestoreTo
        public const string Restored = "Restored";
        public const string Missing = "Missing";

        public int Id;
        public string Txn = "";
        public string TimeUtc = "";
        public string Type = "Move";
        public string Status = Pending;
        public string Source = "";
        public string Dest = "";
        public long Size;
        public long Mtime;
        public string RestoreTo = "";
        public string Error = "";

        public bool CanRestore { get { return Status == Completed || Status == Missing; } }
    }

    /// <summary>History kept in one text file that is replaced atomically on every change.</summary>
    internal sealed class HistoryStore
    {
        private const string Header = "DEXORGAN-HISTORY\t1";
        private readonly string file;
        public readonly List<HistoryEntry> Entries = new List<HistoryEntry>();

        public HistoryStore(string dataDir)
        {
            Directory.CreateDirectory(dataDir);
            file = Path.Combine(dataDir, "history.dat");
            Load();
        }

        private void Load()
        {
            if (!File.Exists(file)) return;
            string[] lines = File.ReadAllLines(file, Encoding.UTF8);
            if (lines.Length == 0 || lines[0] != Header) throw new InvalidDataException("The history file is damaged: " + file);
            for (int i = 1; i < lines.Length; i++)
            {
                string[] f = lines[i].Split('\t');
                if (f.Length != 11) throw new InvalidDataException("The history file is damaged at line " + (i + 1) + ": " + file);
                HistoryEntry e = new HistoryEntry();
                e.Id = int.Parse(f[0], CultureInfo.InvariantCulture);
                e.Txn = f[1];
                e.TimeUtc = f[2];
                e.Type = f[3];
                e.Status = f[4];
                e.Source = f[5];
                e.Dest = f[6];
                e.Size = long.Parse(f[7], CultureInfo.InvariantCulture);
                e.Mtime = long.Parse(f[8], CultureInfo.InvariantCulture);
                e.RestoreTo = f[9];
                e.Error = f[10];
                Entries.Add(e);
            }
        }

        private static string Clean(string s)
        {
            return (s ?? "").Replace('\t', ' ').Replace('\r', ' ').Replace('\n', ' ');
        }

        public void Save()
        {
            string tmp = file + ".tmp";
            using (FileStream stream = new FileStream(tmp, FileMode.Create, FileAccess.Write, FileShare.None))
            {
                StreamWriter w = new StreamWriter(stream, new UTF8Encoding(false));
                w.WriteLine(Header);
                foreach (HistoryEntry e in Entries)
                {
                    string[] cells = new string[] { e.Id.ToString(CultureInfo.InvariantCulture), e.Txn, e.TimeUtc, e.Type, e.Status,
                        Clean(e.Source), Clean(e.Dest), e.Size.ToString(CultureInfo.InvariantCulture),
                        e.Mtime.ToString(CultureInfo.InvariantCulture), Clean(e.RestoreTo), Clean(e.Error) };
                    w.WriteLine(string.Join("\t", cells));
                }
                w.Flush();
                stream.Flush(true); // on disk before it replaces the old file
            }
            if (File.Exists(file)) File.Replace(tmp, file, null);
            else File.Move(tmp, file);
        }

        public HistoryEntry Add(string txn, string source, string dest, long size, long mtime)
        {
            HistoryEntry e = new HistoryEntry();
            e.Id = Entries.Count == 0 ? 1 : Entries[Entries.Count - 1].Id + 1;
            e.Txn = txn;
            e.TimeUtc = DateTime.UtcNow.ToString("o", CultureInfo.InvariantCulture);
            e.Source = source;
            e.Dest = dest;
            e.Size = size;
            e.Mtime = mtime;
            Entries.Add(e);
            return e;
        }

        /// <summary>Transaction IDs, newest first.</summary>
        public List<string> Transactions()
        {
            return Entries.AsEnumerable().Reverse().Select(e => e.Txn).Distinct().ToList();
        }

        public List<HistoryEntry> Of(string txn)
        {
            return Entries.Where(e => e.Txn == txn).ToList();
        }
    }
}
