#if !SWITCH
// PC platform layer: the folders of this computer in one of Lustre's own menus (PcMenuScreen): to a game's copy. NOT shipped code.
using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using static PcPlatform.PcMenuKit;
using static PcPlatform.PcStartMenuWords;

namespace PcPlatform
{
    public abstract partial class PcMenuScreen
    {
        /// <summary>A folder's entries in the window, two beside each other.</summary>
        protected sealed class Folders
        {
            public string Dir;                              // null: the drives
            public string Problem;
            public bool Read;
            public Func<string, bool> Accepts = _ => false; // which files show
            public readonly List<string> Entries = new List<string>();
            public readonly Lines Lines = new Lines { Prefix = "f ", Columns = 2, Rows = WindowRows, Area = Window, Bar = new Rect(1234f, 128f, 7f, 376f) };
            /// <summary>Where looking begins; a phone lets an app see only its own folder.</summary>
            public static string Home => PcTarget.Phone ? PcPaths.UserDir : Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);

            // (what Lustre makes in that folder itself: no copy of a game lies there)
            static readonly string[] Own = { "cache", "config", "data", "logs", "saves" };

            public string Name
            {
                get
                {
                    if (Dir == null) return W("Drives");
                    string name = Path.GetFileName(Dir.TrimEnd('/', '\\'));
                    return string.IsNullOrEmpty(name) ? Dir : name;
                }
            }

            public void Open(string folder)
            {
                Entries.Clear();
                Problem = null;
                Dir = folder;
                Read = true;
                Lines.First = 0;
                try
                {
                    if (folder == null) Entries.AddRange(PcPaths.BrowseDrives());
                    else
                        foreach (string entry in Directory.EnumerateFileSystemEntries(folder))
                        {
                            string name = Path.GetFileName(entry);
                            if (name.StartsWith(".", StringComparison.Ordinal) || PcTarget.Phone && folder == Home && Array.IndexOf(Own, name) >= 0) continue;
                            if (Directory.Exists(entry) || Accepts(entry)) Entries.Add(entry);
                        }
                    Entries.Sort(StringComparer.OrdinalIgnoreCase);
                }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Problem = e.Message; }
            }

            /// <summary>The folder above; which entry the cursor goes to (the one it came from).</summary>
            public int Up()
            {
                string from = Dir;
                Open(Path.GetDirectoryName(Dir));
                int at = Mathf.Max(0, Entries.IndexOf(from));
                Lines.First = Mathf.Max(0, at / 2 - 4);
                return at;
            }
        }

        protected static Rect FilePlace(int i) => new Rect(Bar.x + i % 2 * 378f, 126f + i / 2 * WindowRow, 364f, WindowRow - 3f);

        protected void DrawFolders(Folders f, Action<string> choose)
        {
            f.Lines.Count = f.Entries.Count;
            f.Lines.Clamp();
            foreach (int i in f.Lines.Shown())
            {
                string item = f.Entries[i], name = Path.GetFileName(item);
                bool folder = Directory.Exists(item);
                var r = FilePlace(i - f.Lines.First * 2);
                d.Pic(new Rect(r.x, r.yMax + 1f, r.width, 1.5f), null, LineGrey);
                d.Icon(f.Dir == null ? "disk" : folder ? "folder" : "file", r.x + 10f, r.center.y - 11.5f, 23f, folder ? Hex(0xE0A93A) : Look.Tile);
                d.Say(new Rect(r.x + 44f, r.y, r.width - 54f, r.height), string.IsNullOrEmpty(name) ? item : name, 16.5f, Ink, TMPro.TextAlignmentOptions.MidlineLeft, false, 0.95f);
                Add(new Spot { Key = f.Lines.Prefix + i, At = r, Group = 1, A = () => choose(item) });
            }
            Listed(f.Lines);
        }
    }
}
#endif
