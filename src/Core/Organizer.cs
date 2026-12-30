using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Security.Cryptography;

namespace DexOrgan
{
    internal sealed class Report
    {
        public int Moved;
        public int Failed;
        public int Skipped;
        public int Missing;
        public List<string> Messages = new List<string>();

        public string Summary(string verb)
        {
            return string.Format("{0} {1}, failed {2}, skipped {3}, missing {4}.", verb, Moved, Failed, Skipped, Missing);
        }
    }

    internal sealed class Organizer
    {
        private readonly HistoryStore history;

        public Organizer(HistoryStore history)
        {
            this.history = history;
        }

        /// <summary>Creates the missing folders below the Desktop. A file or link in the way is an error.</summary>
        public static void EnsureFolder(string desktop, string dir)
        {
            string root = Path.GetFullPath(desktop).TrimEnd('\\');
            string full = Path.GetFullPath(dir);
            if (!full.StartsWith(root + "\\", StringComparison.OrdinalIgnoreCase)) throw new IOException("The destination is outside the Desktop.");
            string current = root;
            foreach (string part in full.Substring(root.Length + 1).Split('\\'))
            {
                current = current + "\\" + part;
                if (File.Exists(current)) throw new IOException("A file has the name of a needed folder: " + current);
                if (!Directory.Exists(current)) Directory.CreateDirectory(current);
                if (Validator.IsLink(current)) throw new IOException("This folder is a link: " + current);
            }
        }

        private static string Numbered(string name, int n)
        {
            if (n < 2) return name;
            return Path.GetFileNameWithoutExtension(name) + " (" + n + ")" + Path.GetExtension(name);
        }

        private static string Hash(string path)
        {
            using (SHA256 sha = SHA256.Create())
            using (FileStream s = File.OpenRead(path))
                return Convert.ToBase64String(sha.ComputeHash(s));
        }

        /// <summary>Move between drives: copy, verify, and only then remove the source.</summary>
        public static void CopyVerifyDelete(string source, string target)
        {
            string temp = Path.Combine(Path.GetDirectoryName(target), "dexorgan-" + Guid.NewGuid().ToString("N") + ".tmp");
            try
            {
                File.Copy(source, temp, false);
                if (new FileInfo(source).Length != new FileInfo(temp).Length || Hash(source) != Hash(temp))
                    throw new IOException("Verification of the copy failed; the original was kept.");
                if (!Native.MoveFileExW(temp, target, 8)) throw new Win32Exception(Marshal.GetLastWin32Error());
                try { File.Delete(source); }
                catch (Exception)
                {
                    File.Delete(target); // our own copy
                    throw;
                }
            }
            finally
            {
                if (File.Exists(temp)) File.Delete(temp);
            }
        }

        /// <summary>
        /// Moves a file into a folder under a free name and never overwrites.
        /// intent is called with the exact target before each attempt, so history knows where the file may be.
        /// </summary>
        public static string MoveUnique(string source, string dir, string name, Action<string> intent)
        {
            if (Validator.IsLocked(source)) throw new IOException("The file is open in another program.");
            for (int n = 1; n < 10000; n++)
            {
                string target = Path.Combine(dir, Numbered(name, n));
                if (target.Length > Validator.MaxPath) throw new PathTooLongException("The destination path is too long.");
                if (File.Exists(target) || Directory.Exists(target)) continue;
                intent(target);
                // No "replace existing" and no "copy allowed": atomic on one drive.
                if (Native.MoveFileExW(source, target, 8)) return target;
                int error = Marshal.GetLastWin32Error();
                if (error == 80 || error == 183) continue;            // someone created it meanwhile
                if (error == 17) { CopyVerifyDelete(source, target); return target; }
                throw new IOException(new Win32Exception(error).Message);
            }
            throw new IOException("No free file name.");
        }

        public Report Apply(ScanResult plan, Config config, bool approved, Func<bool> cancel, Action<int, int> progress)
        {
            if (!approved) throw new InvalidOperationException("The plan is not approved.");
            Report report = new Report();
            string txn = Guid.NewGuid().ToString("N");
            int done = 0;
            foreach (PlanEntry planned in plan.Moves)
            {
                if (cancel != null && cancel()) { report.Messages.Add("Stopped before finishing."); break; }
                if (progress != null) progress(++done, plan.Moves.Count);

                // Check again right before moving: the file must be exactly what was shown.
                string reason;
                PlanEntry now = Scanner.Inspect(plan.Desktop, planned.Source, config, out reason);
                if (now == null || now.Size != planned.Size || now.Mtime != planned.Mtime ||
                    !string.Equals(now.DestDir, planned.DestDir, StringComparison.OrdinalIgnoreCase))
                {
                    report.Skipped++;
                    report.Messages.Add("Skipped (changed since the scan): " + Path.GetFileName(planned.Source));
                    continue;
                }

                HistoryEntry entry = null;
                try
                {
                    EnsureFolder(plan.Desktop, planned.DestDir);
                    MoveUnique(planned.Source, planned.DestDir, Path.GetFileName(planned.Source), delegate(string target)
                    {
                        if (entry == null) entry = history.Add(txn, planned.Source, target, planned.Size, planned.Mtime);
                        entry.Dest = target;
                        history.Save();
                    });
                    entry.Status = HistoryEntry.Completed;
                    report.Moved++;
                }
                catch (Exception ex)
                {
                    report.Failed++;
                    report.Messages.Add(Path.GetFileName(planned.Source) + ": " + ex.Message);
                    if (entry != null)
                    {
                        entry.Status = HistoryEntry.Failed;
                        entry.Error = ex.Message;
                    }
                }
                // Outside the try: if history cannot be written, the whole run stops.
                if (entry != null) history.Save();
            }
            return report;
        }

        private void RestoreEntry(HistoryEntry e, Report report)
        {
            bool folder = Directory.Exists(e.Dest);
            if (!folder && !File.Exists(e.Dest))
            {
                report.Missing++;
                report.Messages.Add("Missing, cannot restore: " + e.Dest);
                e.Status = HistoryEntry.Missing;
                history.Save();
                return;
            }
            try
            {
                FileInfo info = new FileInfo(e.Dest);
                long size = folder ? 0 : info.Length;
                long mtime = folder ? Directory.GetLastWriteTimeUtc(e.Dest).Ticks : info.LastWriteTimeUtc.Ticks;
                string dir = Path.GetDirectoryName(e.Source);
                Directory.CreateDirectory(dir);
                string final = MoveUnique(e.Dest, dir, Path.GetFileName(e.Source), delegate(string target)
                {
                    e.Status = HistoryEntry.Restoring;
                    e.RestoreTo = target;
                    e.Size = size;
                    e.Mtime = mtime;
                    history.Save();
                });
                e.Status = HistoryEntry.Restored;
                report.Moved++;
                if (!string.Equals(final, e.Source, StringComparison.OrdinalIgnoreCase))
                    report.Messages.Add("The old name was taken; restored as " + Path.GetFileName(final));
            }
            catch (Exception ex)
            {
                e.Status = HistoryEntry.Completed;
                e.Error = ex.Message;
                report.Failed++;
                report.Messages.Add(Path.GetFileName(e.Dest) + ": " + ex.Message);
            }
            history.Save();
        }

        public Report Restore(int id)
        {
            Report report = new Report();
            HistoryEntry e = history.Entries.FirstOrDefault(x => x.Id == id);
            if (e != null && e.CanRestore) RestoreEntry(e, report);
            return report;
        }

        /// <summary>Restores every file of one run, newest move first.</summary>
        public Report Undo(string txn)
        {
            Report report = new Report();
            List<HistoryEntry> list = history.Of(txn);
            list.Reverse();
            foreach (HistoryEntry e in list)
                if (e.CanRestore) RestoreEntry(e, report);
            return report;
        }

        /// <summary>Settles moves that a crash left unfinished. Only corrects history; touches no file.</summary>
        public Report Recover()
        {
            Report report = new Report();
            bool changed = false;
            foreach (HistoryEntry e in history.Entries)
            {
                if (e.Status == HistoryEntry.Pending)
                {
                    if (!File.Exists(e.Source) && !Directory.Exists(e.Source) && (File.Exists(e.Dest) || Directory.Exists(e.Dest)) && Validator.SameFile(e.Dest, e.Size, e.Mtime)) { e.Status = HistoryEntry.Completed; report.Moved++; }
                    else
                    {
                        e.Status = HistoryEntry.Failed;
                        e.Error = "Interrupted.";
                        report.Failed++;
                        if (File.Exists(e.Source) && File.Exists(e.Dest))
                            report.Messages.Add("Interrupted move, please check both: " + e.Source + " and " + e.Dest);
                    }
                    changed = true;
                }
                else if (e.Status == HistoryEntry.Restoring)
                {
                    bool finished = !File.Exists(e.Dest) && !Directory.Exists(e.Dest) && Validator.SameFile(e.RestoreTo, e.Size, e.Mtime);
                    e.Status = finished ? HistoryEntry.Restored : HistoryEntry.Completed;
                    report.Messages.Add("An interrupted restore was checked: " + Path.GetFileName(e.Source));
                    changed = true;
                }
            }
            if (changed) history.Save();
            return report;
        }
    }
}
