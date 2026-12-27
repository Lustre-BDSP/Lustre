#if !SWITCH
// PC platform layer: the game's own clock. NOT shipped code; a Lustre extension (option "clock", off = the real time, as shipped).
//
// The game's time is the real time plus an offset, and only the offset grows while the game is played: a day passes in the time the player
// chose (24 minutes as in Legends Arceus and Z-A, 72 as in Scarlet and Violet, 2 hours, or a length of their own), and at real speed while
// the game is closed, in battles and in story scenes. GameManager.nowTime gets the real DATE with the game's time
// of day (PcTime.Now): light, wild Pokemon, evolutions, music and people's hours follow it, and what happens once a day - the
// lottery, gifts, swarms, the day of the week, seasons - stays with the real day without a change of its own. What counts
// minutes needs a clock that never jumps: berries and honey trees keep the real one (edit layer m247) and get the
// extra minutes from here.
// The offset is kept per game in settings.ini when the game is saved. It is a time of day, nothing else hangs on it: a save copied to
// another computer starts there with the real time.
// In a multiplayer session everybody has the HOST's time of day (MpClock sends it) and it never waits for one player's battle. A guest's own
// clock goes on beside it and is there again afterwards.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using UnityEngine;

namespace PcPlatform
{
    [DefaultExecutionOrder(-5000)]
    public sealed class PcGameClock : MonoBehaviour
    {
        public const string Option = "clock", OwnOption = "clock.own", OwnValue = "own";
        const string Comment = "# the game's own clock: seconds it is ahead of the real time, per game (written with each save)";
        const double MinutesInTree = 360;       // a Pokemon has come to a honey tree (HoneyWork.EncountTime)

        static PcGameClock instance;
        static double ahead;                    // seconds
        static double minutes;                  // not yet given to the berries
        static double speed = 1;                // seconds of the game's time in a real one: the player's own clock
        static Stopwatch since;                 // a guest: since the host's last word (null: not a guest, or nothing heard)
        static double hostAt, hostSpeed;        // ... the host's second of the day then, and how fast its clock runs
        static string game;                     // whose offset this is
        static volatile bool saved;
        static bool atTitle;

        /// <summary>The game's time runs by itself.</summary>
        public static bool On { get { return speed > 1; } }
        /// <summary>In a session, with the host's time of day.</summary>
        public static bool Guest { get { return since != null; } }
        /// <summary>The game's calendar: it never jumps, its days are the game's days.</summary>
        public static DateTime Now { get { return On ? PcTime.Real.AddSeconds(ahead) : PcTime.Real; } }
        /// <summary>The real date with the game's time of day.</summary>
        internal static DateTime ForGame { get { return Guest || On ? PcTime.Real.Date + TimeOfDay : PcTime.Real; } }
        static TimeSpan TimeOfDay
        {
            get
            {
                var heard = since;
                return heard == null ? Now.TimeOfDay : TimeSpan.FromSeconds((hostAt + heard.Elapsed.TotalSeconds * hostSpeed) % Day);
            }
        }
        /// <summary>The hour for what must not run faster with the clock (the clouds' shadows).</summary>
        public static float SteadyHour { get { return Guest || On ? (float)PcTime.Real.TimeOfDay.TotalHours : GameManager.elapsedTimeOfDay; } }

        // ---- a session (MpClock)
        public const int Day = 86400, ShortestDay = 10, LongestDay = 1440;       // seconds; minutes of play
        /// <summary>What a host tells its guests: its second of the day, and in how many minutes its day passes.</summary>
        internal static (int second, int minutes) Told { get { return ((int)ForGame.TimeOfDay.TotalSeconds, (int)Math.Round(LongestDay / speed)); } }

        /// <summary>A guest: the host's clock. False: not a time (nothing is changed then).</summary>
        internal static bool FromHost(int second, int day)
        {
            if (second < 0 || second >= Day || day < ShortestDay || day > LongestDay) return false;
            hostAt = second; hostSpeed = (double)LongestDay / day;
            since = Stopwatch.StartNew();
            return true;
        }

        /// <summary>The session is over: the player's own clock again.</summary>
        internal static void HostGone() { since = null; }

        /// <summary>The lengths a player can choose for themself: 10 minutes to 12 hours.</summary>
        internal static (string label, string value)[] OwnLengths()
        {
            var l = new List<(string, string)>();
            for (int m = ShortestDay; m <= 720; m += m < 60 ? 5 : m < 180 ? 10 : m < 360 ? 30 : 60)
                l.Add((m < 60 ? m + " min" : m % 60 == 0 ? m / 60 + " h" : m / 60 + " h " + m % 60 + " min", m.ToString(CultureInfo.InvariantCulture)));
            return l.ToArray();
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Install()
        {
            PcSaveWriter.OnWritten = Saved;
            var go = new GameObject("PcGameClock") { hideFlags = HideFlags.HideInHierarchy };
            DontDestroyOnLoad(go);
            instance = go.AddComponent<PcGameClock>();
        }

        static double Speed()
        {
            try
            {
                if (!PcGameOptions.On(Option)) return 1;
                string chosen = PcGameOptions.Get(Option);
                if (chosen == OwnValue) chosen = PcGameOptions.Get(OwnOption);
                return int.TryParse(chosen, out int day) && day >= ShortestDay && day < LongestDay ? (double)LongestDay / day : 1;
            }
            catch (Exception) { return 1; }
        }

        /// <summary>The option changed (PcGameOptions.Set). Turned on, the game's time starts from the real one.</summary>
        public static void Reload()
        {
            double now = Speed();
            if (now > 1 && !On) { ahead = 0; minutes = 0; }
            speed = now;
            Udpr.Multiplayer.MpClock.Changed();
        }

        /// <summary>The game was saved (any thread).</summary>
        internal static void Saved() { saved = true; }

        static string Key(string id) { return "gameclock_" + id; }

        static void Load()
        {
            game = PcMods.Game;
            PcDaylight.Reload();                // (the option is the game's)
            speed = Speed();
            minutes = 0;
            ahead = double.TryParse(PcSettingsIni.Get(Key(game)), NumberStyles.Float, CultureInfo.InvariantCulture, out double kept) && kept >= 0 && kept < 1e11 ? kept : 0;
            if (On) PcConfig.Log("game clock: " + speed.ToString("0.##", CultureInfo.InvariantCulture) + " times the real time, now " + Now.ToString("HH:mm", CultureInfo.InvariantCulture));
        }

        /// <summary>For tests: the game's time jumps ahead to an hour.</summary>
        internal static void SkipTo(double hour)
        {
            double wait = (hour - Now.TimeOfDay.TotalHours + 24) % 24;
            ahead += wait * 3600;
            minutes += wait * 60;
            Udpr.Multiplayer.MpClock.Changed();
        }

        // Playing alone, time waits for the player: a battle or a story scene takes no more of the day than it really lasts.
        static bool Waits()
        {
            if (PlayerWork.isBattling) return true;
            var ev = global::Dpr.EvScript.EvDataManager.Instanse;
            return ev != null && ev.IsRunningEvent();
        }

        void Update()
        {
            var connector = GameManager.connector;
            bool title = connector == null || connector.sceneID == SceneID.Title;
            // (at the title the game can be another one, and what was played without saving is gone)
            if (title && !atTitle || game != PcMods.Game) Load();
            atTitle = title;
            if (saved)
            {
                saved = false;
                if (On) PcSettingsIni.Set(Comment, Key(game) + "=" + ahead.ToString("F0", CultureInfo.InvariantCulture));
            }
            if (!(On || Guest) || title) return;
            bool session = Udpr.Multiplayer.MpSession.InSession;
            if (!session && Waits()) return;
            // (a picture that took long - loading, a computer that slept - is not time played; a host's clock goes on, its guests' do too)
            double time = session ? Math.Min(Time.unscaledDeltaTime, 60f) : Math.Min(Time.unscaledDeltaTime, .25f);
            ahead += time * (speed - 1);
            minutes += time * ((Guest ? hostSpeed : speed) - 1) / 60;
            if (minutes >= 1 && connector.sceneID == SceneID.Field && !PlayerWork.isBattling && !FieldConnector.IsSetupOperationRunning) Grow();
        }

        // Berries take the extra minutes as they are. A honey tree takes them only until its Pokemon has come: how long it stays is real time.
        static void Grow()
        {
            int whole = (int)minutes;
            minutes -= whole;
            if (SystemTimeWork.IsPenalty()) return;
            KinomiWork.UpdateGrowTime(whole);
            var trees = PlayerWork.HoneyData;
            for (int i = 0; trees != null && i < trees.Length; i++)
            {
                var tree = trees[i];
                if (!tree.Spreaded || tree.Minutes >= MinutesInTree) continue;
                tree.Minutes = Math.Min(tree.Minutes + whole, (int)MinutesInTree);
                trees[i] = tree;
            }
        }
    }
}
#endif
