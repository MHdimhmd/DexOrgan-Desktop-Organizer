using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;

namespace DexOrgan
{
    /// <summary>Persists the selected folder and rollback boundaries for all organization modules.</summary>
    internal sealed class WorkflowStore
    {
        private readonly string scopeFile;
        private readonly string pointFile;
        public string SelectedFolder { get; private set; }
        public int FileCheckpointId { get; private set; }
        public int AppsCheckpointId { get; private set; }
        public int GamesCheckpointId { get; private set; }
        public string CheckpointTime { get; private set; }
        public string CheckpointFolder { get; private set; }

        public WorkflowStore(string dataDir, string defaultFolder)
        {
            scopeFile = Path.Combine(dataDir, "organization-folder.txt");
            pointFile = Path.Combine(dataDir, "restore-point.txt");
            SelectedFolder = defaultFolder;
            Load();
        }

        private void Load()
        {
            try
            {
                if (File.Exists(scopeFile))
                {
                    string p = File.ReadAllText(scopeFile, Encoding.UTF8).Trim();
                    if (p.Length > 0 && Directory.Exists(p)) SelectedFolder = Path.GetFullPath(p);
                }
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
            try
            {
                if (!File.Exists(pointFile)) return;
                string[] f = File.ReadAllLines(pointFile, Encoding.UTF8);
                if (f.Length >= 5)
                {
                    int fileId, appsId, gamesId;
                    int.TryParse(f[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out fileId);
                    int.TryParse(f[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out appsId);
                    int.TryParse(f[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out gamesId);
                    FileCheckpointId = fileId;
                    AppsCheckpointId = appsId;
                    GamesCheckpointId = gamesId;
                    CheckpointTime = f[3];
                    CheckpointFolder = f[4];
                }
                else if (f.Length >= 3) // older checkpoint format
                {
                    int fileId;
                    int.TryParse(f[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out fileId);
                    FileCheckpointId = fileId;
                    CheckpointTime = f[1];
                    CheckpointFolder = f[2];
                }
            }
            catch (IOException) { }
        }

        public void SetFolder(string folder)
        {
            if (string.IsNullOrWhiteSpace(folder) || !Directory.Exists(folder))
                throw new DirectoryNotFoundException("The selected organization folder does not exist.");
            SelectedFolder = Path.GetFullPath(folder);
            File.WriteAllText(scopeFile, SelectedFolder, new UTF8Encoding(false));
        }

        private static int LastId(HistoryStore h)
        {
            return h == null || h.Entries.Count == 0 ? 0 : h.Entries.Max(e => e.Id);
        }

        public void CreateRestorePoint(HistoryStore files, HistoryStore apps, HistoryStore games, string folder)
        {
            if (files == null || apps == null || games == null)
                throw new InvalidOperationException("One or more history stores are unavailable; a complete restore point cannot be created.");
            FileCheckpointId = LastId(files);
            AppsCheckpointId = LastId(apps);
            GamesCheckpointId = LastId(games);
            CheckpointTime = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture);
            CheckpointFolder = folder;
            string tmp = pointFile + ".tmp";
            File.WriteAllLines(tmp, new string[] {
                FileCheckpointId.ToString(CultureInfo.InvariantCulture),
                AppsCheckpointId.ToString(CultureInfo.InvariantCulture),
                GamesCheckpointId.ToString(CultureInfo.InvariantCulture),
                CheckpointTime,
                (folder ?? "").Replace("\r", " ").Replace("\n", " ")
            }, new UTF8Encoding(false));
            if (File.Exists(pointFile)) File.Replace(tmp, pointFile, null);
            else File.Move(tmp, pointFile);
        }

        private static bool HasLater(HistoryStore h, int marker)
        {
            return h != null && h.Entries.Any(e => e.Id > marker && e.CanRestore);
        }

        public bool CanRestore(HistoryStore files, HistoryStore apps, HistoryStore games)
        {
            return CheckpointTime != null && (HasLater(files, FileCheckpointId)
                || HasLater(apps, AppsCheckpointId) || HasLater(games, GamesCheckpointId));
        }

        private static void RestoreAfter(Organizer organizer, HistoryStore history, int marker, Report total)
        {
            if (organizer == null || history == null) return;
            List<string> txns = history.Entries.Where(e => e.Id > marker)
                .Select(e => e.Txn).Distinct().Reverse().ToList();
            foreach (string txn in txns)
            {
                Report r = organizer.Undo(txn);
                total.Moved += r.Moved;
                total.Failed += r.Failed;
                total.Skipped += r.Skipped;
                total.Missing += r.Missing;
                total.Messages.AddRange(r.Messages);
            }
        }

        public Report Restore(Organizer fileOrganizer, HistoryStore files,
            CatalogModule apps, CatalogModule games, string desktop)
        {
            Report total = new Report();
            RestoreAfter(fileOrganizer, files, FileCheckpointId, total);
            RestoreCatalogAfter(apps, AppsCheckpointId, desktop, total);
            RestoreCatalogAfter(games, GamesCheckpointId, desktop, total);
            return total;
        }

        private static void RestoreCatalogAfter(CatalogModule module, int marker, string desktop, Report total)
        {
            if (module == null || module.History == null) return;
            List<string> txns = module.History.Entries.Where(e => e.Id > marker)
                .Select(e => e.Txn).Distinct().Reverse().ToList();
            foreach (string txn in txns)
            {
                Report r = ShortcutOrganizer.Rollback(desktop, module, txn);
                total.Moved += r.Moved;
                total.Failed += r.Failed;
                total.Skipped += r.Skipped;
                total.Missing += r.Missing;
                total.Messages.AddRange(r.Messages);
            }
        }
    }
}
