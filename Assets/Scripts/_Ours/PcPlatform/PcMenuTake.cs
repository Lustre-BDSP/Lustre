#if !SWITCH
// PC platform layer: a phone in one of Lustre's own menus (PcMenuScreen): the two ways to a mod, the National Dex or music (PcPhoneWays), and the page that takes the files a computer made
// (PcPhoneTaking). NOT shipped code.
using System;
using System.Collections.Generic;
using UnityEngine;
using static PcPlatform.PcMenuKit;
using static PcPlatform.PcStartMenuWords;

namespace PcPlatform
{
    public abstract partial class PcMenuScreen
    {
        PcPhoneTaking take;
        List<string> takeHere, takeMissing;
        bool takeAgain;                                     // something waits for the next start
        string takeLittle;                                  // too little memory to convert here: said once, then "Try anyway"
        float takeDrawn;

        /// <summary>The page is open; and a file is on its way, or chosen and waiting for its turn.</summary>
        protected bool Taking => take != null;
        protected bool TakeBusy => take != null && take.Busy;

        static bool CanPick => Application.platform == RuntimePlatform.Android || !string.IsNullOrEmpty(PcEnvironment.Get("PICK_FILE"));

        /// <summary>A reason from the player, in the game's language where its words are known (PcSaid, or without a name or number in them).</summary>
        protected static string Told(string why) => why == null ? null : PcSaid.Find(why, out string words, out var with) ? W(words, Array.ConvertAll(with, x => x is string s ? In(Lang, s) : x)) : In(Lang, why);

        protected void OpenTake()
        {
            take = new PcPhoneTaking(true) { Before = job => { if (job.IsMusic) PcMusicPlayer.Drop(); } };
            takeLittle = null;
            takeAgain = false;
            CountTake();
            Go(CanPick ? "pick" : "done");
        }

        void CountTake()
        {
            takeHere = PcPreparedFile.Here();
            takeMissing = PcPreparedFile.Missing();
        }

        protected void CloseTake() { if (!TakeBusy) take = null; }

        /// <summary>A file is in its place: the page behind reads its lists again.</summary>
        protected virtual void Took(PcPreparedFile file) { }
        /// <summary>A mod was taken on another screen than the start menu's own (the music's): it still has to look.</summary>
        internal static bool CameElsewhere;
        /// <summary>The page was left: where the cursor goes.</summary>
        protected virtual void TakeLeft() { }

        // B: true when it meant something here
        protected bool TakeBack()
        {
            if (take == null) return false;
            if (TakeBusy) return true;
            take = null;
            TakeLeft();
            return true;
        }

        // every frame while it is open. True: it was drawn anew
        protected bool TakeFrame()
        {
            if (take == null) return false;
            var done = take.Look();
            if (done != null)
            {
                if (done.IsMusic) PcMusicPlayer.Reload();
                if (done.Problem == null)                      // (another one that was chosen with it can have one)
                {
                    takeAgain |= done.Later || done.IsGame;
                    CountTake();
                    Took(done);
                }
                Go(CanPick ? "pick" : "done");
                Draw();
                return true;
            }
            if (Time.unscaledTime - takeDrawn > 0.25f) Draw();
            return false;
        }

        protected void TakePage()
        {
            takeDrawn = Time.unscaledTime;
            Heading("phone", W("Files from a computer"), "", 0f);
            if (take.Moving != null)
            {
                float f = Mathf.Clamp01(take.Moving.Progress);
                d.Tile("phone", Window.center.x - 50f, 176f, 100f, Look.Tile);
                d.Gauge(new Rect(Window.center.x - 240f, 320f, 480f, 20f), f, Look.Top, Look.Tile);
                d.Say(new Rect(Window.center.x - 240f, 346f, 480f, 34f), Mathf.FloorToInt(f * 100f) + " %", 22f, Ink, TMPro.TextAlignmentOptions.Center);
                d.Say(new Rect(Window.center.x - 330f, 384f, 660f, 28f), W("Putting {0} into its place", take.Moving.Title), 17.5f, Soft, TMPro.TextAlignmentOptions.Center, false, 0.6f);
                Strip(W("Files from a computer"), 24f);
                BoxWords(W("This can take a few minutes. Please leave Lustre open."));
                return;
            }
            d.Say(new Rect(Bar.x + 14f, 124f, Bar.width - 28f, 196f), W("Lustre on your computer makes them: Options, Prepare for a phone. One file for each mod, the National Dex and each game's music. Copy them to this phone; they can come in any order.") + "\n\n" +
                W(Application.platform == RuntimePlatform.Android ? "Copy them to the phone with a cable, for example into Download. Then press Choose a file and take one after the other."
                    : "In the Files app: On My iPhone (or iPad), Lustre. Or on a computer, with the cable: your iPhone, Files, Lustre. Lustre finds them there by itself."), 18f, Ink, TMPro.TextAlignmentOptions.TopLeft, true, 0.6f);
            float y = 338f;
            if (takeHere.Count > 0) { d.Say(new Rect(Bar.x + 14f, y, Bar.width - 28f, 66f), W("In Lustre:") + " " + string.Join(", ", takeHere), 16.5f, Soft, TMPro.TextAlignmentOptions.TopLeft, true, 0.6f); y += 72f; }
            if (takeMissing.Count > 0) { d.Say(new Rect(Bar.x + 14f, y, Bar.width - 28f, 60f), string.Join("\n", takeMissing.ConvertAll(Told)), 16.5f, RedInk, TMPro.TextAlignmentOptions.TopLeft, true, 0.6f); y += 66f; }
            Strip(W("Files from a computer"), 24f);
            string now = take.Problem != null ? Told(take.Problem)
                : take.Picking != null ? take.Picking.Copied == 0 ? W("Choose the file...") : W("Copying the file into Lustre: {0} MB", take.Picking.Copied >> 20)
                : take.Coming != null ? W("{0} is coming in: {1} MB so far", take.Coming, take.Size >> 20) + (take.Waits ? ". " + W("It has not grown for a while. If it is still being copied, just leave Lustre open; else please copy it again.") : "")
                : takeAgain ? W("Close Lustre and open it again: then the new files are used.")
                : take.Taken.Count > 0 ? W("{0} is in its place.", take.Taken[take.Taken.Count - 1]) : W("Waiting for the files...");
            d.Say(new Rect(Box.x + 24f, Box.y + 38f, Box.width - 48f, 50f), now, 17.5f, take.Problem != null ? RedInk : Ink, TMPro.TextAlignmentOptions.MidlineLeft, true, 0.6f);
            Action leave = take.Busy ? null : () => TakeBack();
            if (CanPick) Two((W("Choose a file"), "pick", MenuLayer.Tone.Blue, take.Busy ? null : take.Pick), (W("Done"), "done", MenuLayer.Tone.Light, leave));
            else Two((W("Done"), "done", MenuLayer.Tone.Blue, leave), default);
        }

        // two buttons of the same size, over the whole box
        void Two((string words, string key, MenuLayer.Tone tone, Action act) a, (string words, string key, MenuLayer.Tone tone, Action act) b)
        {
            float wide = (Box.width - 44f - 14f) / 2f;
            Button(new Rect(Box.x + 22f, Box.y + 91f, wide, 34f), a.words, a.key, a.tone, a.act, null, 17f);
            if (b.key != null) Button(new Rect(Box.x + 22f + wide + 14f, Box.y + 91f, wide, 34f), b.words, b.key, b.tone, b.act, null, 17f);
        }

        /// <summary>A phone's two ways, in the box: convert here (null: this phone cannot), or take a computer's files. always: converting this needs little memory.</summary>
        protected void Ways(string words, Action here, bool always = false)
        {
            var fromComputer = (W(PcPhoneWays.FromComputer), "take", MenuLayer.Tone.Blue, (Action)OpenTake);
            if (takeLittle != null)
            {
                BoxWords(Told(takeLittle));
                Two(fromComputer, (W(PcPhoneWays.Anyway), "here", MenuLayer.Tone.Light, () => { takeLittle = null; here(); }));
                return;
            }
            BoxWords(words);
            if (here == null || !always && !PcPhoneWays.CanConvert) { Two(fromComputer, default); return; }
            Two((W(PcPhoneWays.Here), "here", MenuLayer.Tone.Blue, () =>
            {
                takeLittle = always ? null : PcPhoneWays.TooLittleMemory();
                if (takeLittle == null) here(); else Go("take");
            }), fromComputer);
        }
        protected void ForgetWays() => takeLittle = null;
    }
}
#endif
