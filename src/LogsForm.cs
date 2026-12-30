using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;

namespace DexOrgan
{
    /// <summary>The history view (inside the main window).</summary>
    internal sealed partial class MainForm
    {
        private List<List<HistoryEntry>> logGroups;   // loaded when the view is opened
        private readonly HashSet<string> openLogs = new HashSet<string>();

        private static string LocalTime(string utc)
        {
            DateTime t;
            return DateTime.TryParse(utc, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out t)
                ? t.ToLocalTime().ToString("yyyy-MM-dd HH:mm") : utc;
        }

        private void RestoreInBackground(Func<Report> action)
        {
            scan = null;
            detailRows = new List<Row>();
            RunInBackground("Restoring...", delegate
            {
                Report report = action();
                foreach (string m in report.Messages) app.Log(m);
                return Summarize(report, "Restored");
            });
        }

        private float DrawLogs(float x, float y, float width)
        {
            if (busy) return Note(busyText, x, y, width);
            if (app.History == null) return Note("The history file cannot be read. See the error log.", x, y, width);
            if (logGroups == null)
                logGroups = app.History.Entries.GroupBy(e => e.Txn).Select(g => g.ToList()).Reverse().ToList();
            if (logGroups.Count == 0) return Note("No operations yet.", x, y, width);

            foreach (List<HistoryEntry> group in logGroups)
            {
                string txn = group[0].Txn;
                bool open = openLogs.Contains(txn);
                bool undoable = group.Any(e => e.CanRestore);
                if (ui.Visible(y, 34))
                {
                    ui.Card(new RectangleF(x, y, width, 34), 17, open ? 18 : 9);
                    int done = group.Count(e => e.Status == HistoryEntry.Completed);
                    string title = string.Format("{0}  {1}  \u00B7  {2} file(s), {3} organized", open ? "\u25BE" : "\u25B8", LocalTime(group[0].TimeUtc), group.Count, done);
                    ui.Text(title, ui.Normal, Palette.Text, x + 12, y, width - 80, 34, StringAlignment.Near);
                    ui.AddHit("log:" + txn, new RectangleF(x, y, width - 66, 34), delegate
                    {
                        if (!openLogs.Remove(txn)) openLogs.Add(txn);
                    });
                    if (undoable)
                    {
                        ui.Chip("undo:" + txn, x + width - 58, y + 6, "Undo", false, delegate
                        {
                            Ask("Put the files of this operation back on the Desktop?", delegate
                            {
                                RestoreInBackground(delegate { return app.Organizer.Undo(txn); });
                            });
                        });
                    }
                }
                y += 40;
                if (!open) continue;
                foreach (HistoryEntry entry in group)
                {
                    HistoryEntry e = entry;
                    if (ui.Visible(y, 24))
                    {
                        ui.Text(Path.GetFileName(e.Source), ui.Normal, Palette.Text, x + 14, y, width - 176, 24, StringAlignment.Near);
                        ui.Text(e.Status, ui.Small, e.Status == HistoryEntry.Failed ? Palette.Warn : Palette.Dim, x + width - 156, y, 80, 24, StringAlignment.Far);
                        if (e.CanRestore)
                            ui.Chip("restore:" + e.Id, x + width - 66, y + 1, "Restore", false, delegate
                            {
                                RestoreInBackground(delegate { return app.Organizer.Restore(e.Id); });
                            });
                    }
                    y += 25;
                }
                y += 6;
            }
            return y;
        }
    }
}
