#if !SWITCH
// PC platform layer: a phone's saves and wonder cards in the start menu. NOT shipped code. Android: the system's file chooser brings a file in, and an
// exported save goes out through Android's own menu (PcShare). An iPhone has neither here: files come and go with its Files app, in Lustre's folder, and
// Import save lists what lies there.
using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using static PcPlatform.PcMenuKit;
using static PcPlatform.PcStartMenuWords;

namespace PcPlatform
{
    public sealed partial class PcStartScreen
    {
        static bool NoPicker => PcTarget.Phone && Application.platform != RuntimePlatform.Android && string.IsNullOrEmpty(PcEnvironment.Get("PICK_FILE"));

        // ------------------------------------------------------------------ out

        // the exported folder as one file to the system's menu; what to say
        string SendSave(string folder)
        {
            string zip = null;
            try
            {
                zip = PcShare.Pack(folder);
                return PcShare.Send(zip, out string problem) ? W("{0} is in Downloads. Choose where else to send it.", Path.GetFileName(zip)) : problem;
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return e.Message; }
            finally { Used(zip); }
        }

        // Android's chooser copies a file into the app's folder first: that copy is done with
        static void Used(string copy)
        {
            if (Application.platform != RuntimePlatform.Android || copy == null || !copy.StartsWith(PcPaths.UserDir, StringComparison.Ordinal)) return;
            try { File.Delete(copy); } catch (Exception e) { UnityEngine.Debug.LogWarning("[PcStartMenu] " + e.Message); }
        }

        // ------------------------------------------------------------------ in: the saves in Lustre's folder

        readonly Lines fileLines = new Lines { Prefix = "w ", Rows = WindowRows, Area = Window, Bar = new Rect(1234f, 128f, 7f, 376f) };
        List<string> files = new List<string>();

        void ReadFiles() { files = PcSaveFiles.Lying(); fileLines.First = 0; }

        void FilesPage()
        {
            Heading("disk", W("Import save"), TitleOf(Game), 0f);
            fileLines.Count = files.Count;
            fileLines.Clamp();
            foreach (int i in fileLines.Shown())
            {
                string file = files[i];
                var r = new Rect(Bar.x, 124f + (i - fileLines.First) * WindowRow, Bar.width, WindowRow - 1f);
                d.Pic(new Rect(r.x, r.yMax, r.width, 1.5f), null, LineGrey);
                d.Tile("disk", r.x + 8f, r.center.y - 13f, 26f, Look.Tile);
                d.Say(new Rect(r.x + 46f, r.y, r.width - 230f, r.height), file.Substring(PcPaths.UserDir.Length).Trim('/', '\\'), 18f, Ink, TMPro.TextAlignmentOptions.MidlineLeft, false, 0.6f);
                d.Say(new Rect(r.xMax - 176f, r.y, 168f, r.height), File.GetLastWriteTime(file).ToString("yyyy-MM-dd HH:mm"), 16f, Soft, TMPro.TextAlignmentOptions.MidlineRight);
                Add(new Spot { Key = "w " + i, At = r, Group = 1, A = () =>
                {
                    note = PcSaveFiles.Import(Game.Id, file) ?? W("Save imported. The save it replaced is kept in the game's \"earlier saves\" folder.");
                    view = View.Save;
                    Go("import");
                } });
            }
            Listed(fileLines);
            if (files.Count == 0) Paragraph(W("There is no save here yet. Put it into Lustre's folder with your Files app: SaveData.bin, or an exported save as a .zip."));
            Strip(W("Import save"), 24f);
            BoxWords(W("Choose a file to make it the save. The save now in use is kept in the game's \"earlier saves\" folder."));
            BoxButtons((W("Back"), "files back", MenuLayer.Tone.Light, () => { view = View.Save; Go("import"); }), (W("Look again"), "files again", MenuLayer.Tone.Light, ReadFiles));
        }

        // ------------------------------------------------------------------ wonder cards (PcGiftFiles)

        bool cardPick;                                      // savePick is for a card

        void AddCard()
        {
            if (NoPicker) { note = W("Put the gift file (.wb8) into Lustre's folder \"gifts\" with your Files app. Then in the game: Mystery Gift, Get via Internet."); return; }
            cardPick = true;
            savePick = PcFilePicker.PickCard(W("Mystery Gift"));
            note = W("Choose a gift file (.wb8) in the file picker.");
        }

        void CardPicked(PcFilePicker.Request r)
        {
            bool added = false;
            if (r.Path == null) note = r.Problem;
            else
            {
                string problem = PcGiftFiles.Add(r.Path);
                added = problem == null;
                note = added ? W("The gift is here. In the game: Mystery Gift, Get via Internet.") : W(problem);
                Used(r.Path);
            }
            Se(added ? AK.EVENTS.UI_COMMON_DECIDE : AK.EVENTS.UI_COMMON_CANCEL);
            Draw();
        }
    }
}
#endif
