#if !SWITCH
// PC platform layer: music from other games and the player's own files in place of the game's (PcMusic, Player/Music). NOT shipped code.
//
// Per moment (wild battles, towns, ...) an option says: the game's own song, one of the player's songs for it, or any of its kind (PcGameOptions "music.<moment>"). The game goes on choosing and playing
// its own music exactly as before - only its music object is turned down to nothing while a chosen track plays, so everything that waits for a song's end or its length still works, and the original is
// there again at once when nothing was chosen for the next moment, or a track cannot be played.
//
// What the game means is read every frame from its Wwise states (PcMusicSongs), the fades and stops from the few events that make them (Posted, edit layer m248): the place's song waits while a battle
// goes on and comes back where it was, an event's or a contest's own music silences it, "ducking" (a window with a voice) turns it down.
using System;
using System.Collections.Generic;
using System.IO;
using Audio;
using PcMusic;
using UnityEngine;

namespace PcPlatform
{
    [DefaultExecutionOrder(-50)]                    // (LateUpdate before Wwise renders the frame's messages)
    public sealed class PcMusicPlayer : MonoBehaviour
    {
        public const string OptionPrefix = "music.";
        const float Ducked = 0.45f;                 // (the game's own ducking: -7 dB)
        const float InBattle = 1.33f;               // (the game's battle songs are 2.5 dB louder than its places', recorded 2026-12-26)

        static PcMusicPlayer instance;
        static MusicLibrary library;
        static MusicChoices choices, fromMods;
        static readonly System.Random random = new System.Random();

        // the songs of the game: one for the place, one for the battle; each with the deck that replaces it
        sealed class Slot
        {
            public string Code;                     // the game's song it is for
            public MusicMoment Moment;
            public MusicDeck Deck;                  // null: the game's own
            public string LastKey;                  // (shuffle: not the same one twice in a row)
            public bool Asked;                      // the choice was made for this song
            public string Told;                     // the song whose name was shown last (a wild battle's one song: not at every battle)
        }

        readonly Slot place = new Slot(), battle = new Slot(), title = new Slot();
        readonly List<MusicDeck> leaving = new List<MusicDeck>();       // fading out, then gone
        MusicDeck listening;                        // the Music page's preview
        bool stopped, muted, placeSilent;           // from the events
        float placeBack = 3f, placeAway = 0.3f;     // seconds of the next fade of the place's song
        bool originalOff;
        float originalWait;
        AkAudioListener listener;
        float listenerCheck;

        // ------------------------------------------------------------------ the library

        public static string OwnFolder => Path.Combine(PcPaths.UserDir, "music");
        /// <summary>The imported games: beside the converted game data.</summary>
        public static string GamesFolder => Path.Combine(PcData.Folder, "music from games");
        static string ChoicesFile => Path.Combine(PcPaths.UserDir, "music.tsv");

        public static MusicLibrary Library { get { if (library == null) Load(); return library; } }
        public static MusicChoices Choices { get { if (library == null) Load(); return choices; } }

        /// <summary>Read again (an import, files put into the folder).</summary>
        public static void Reload()
        {
            library = null;
            if (instance != null) instance.Forget();
        }

        /// <summary>Nothing of ours plays and no file is open (they are about to be deleted or replaced); what plays is chosen anew afterwards.</summary>
        public static void Drop()
        {
            if (instance == null) return;
            foreach (var s in new[] { instance.place, instance.battle, instance.title }) { s.Deck?.Dispose(); s.Deck = null; s.Asked = false; }
            foreach (var d in instance.leaving) d.Dispose();
            instance.leaving.Clear();
            instance.listening?.Dispose();
            instance.listening = null;
            MusicStream.WaitClosed();
        }

        static PcMusicImport replacing;             // an import at work: its game's earlier songs wait until it is done
        /// <summary>That import may take the place of the same game's earlier one: none of those songs is opened until it has finished; then everything is read again.</summary>
        public static void Replace(PcMusicImport import) { Drop(); replacing = import; }

        static bool Usable(MusicLibrary.Entry e) => replacing == null || e.Of.Id != replacing.Game;

        static OwnMusic listing;                    // the list of the game's own songs, while it is made (once)
        static bool unlisted;                       // ... it could not be made: not tried again before the next start
        /// <summary>How much of the list of the game's own songs is made, in %; null: it is there, or cannot be made.</summary>
        public static int? Listed => listing == null ? null : (int)(listing.Progress * 100f);

        static void Say(string text) => PcConfig.Log("music: " + text);

        static void Load()
        {
            var l = new MusicLibrary();
            if (replacing == null) PcMusicImport.PutBack();
            l.AddGames(GamesFolder, MusicSources.NameOf, Say);
            l.AddOwn(OwnFolder, "My files", Say);
            // (a list being made goes on; its songs come into the library that is there when it is done)
            if (listing == null && !unlisted && PcData.Ready)
            {
                string made;
                (made, listing) = OwnMusic.Of(Path.Combine(PcData.Root, "Audio", "GeneratedSoundBanks", PcData.WwiseBankFolder), PcPaths.Cache, Say);
                if (made != null) l.AddGame(OwnMusic.Id, OwnMusic.Name, made, Say);
                if (listing != null) Install();
            }
            fromMods = new MusicChoices();
            foreach (string dir in PcMods.LayerDirs)
            {
                var mod = PcMods.Installed.Find(m => m.Dir == dir);
                string id = mod?.Id ?? Path.GetFileName(dir.TrimEnd('/', '\\'));
                foreach (var (target, key) in l.AddMod(id, mod?.Label ?? id, Path.Combine(dir, "Music"), Say)) fromMods.Add(target, key);
            }
            try { choices = MusicChoices.Read(ChoicesFile); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Say("the chosen songs cannot be read: " + e.Message); choices = new MusicChoices(); }
            library = l;
            if (!l.Empty) Say(l.All.Count + " tracks of " + l.Games.Count + " sources");
            var unmeasured = new List<MusicLibrary.Entry>();
            foreach (var e in l.All) if (e.Of.Id == MusicLibrary.OwnId || e.Of.Id.StartsWith(MusicLibrary.ModPrefix, StringComparison.Ordinal)) unmeasured.Add(e);
            if (unmeasured.Count > 0 && instance != null) instance.StartCoroutine(new MusicLevels(Path.Combine(PcPaths.Cache, "music levels.tsv")).Run(unmeasured, MusicSources.Open, () => library == l, Say));
        }

        /// <summary>The lists as they are now, on the disk. False: could not be written.</summary>
        public static bool SaveChoices()
        {
            try { Choices.Write(ChoicesFile); return true; }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Say("the chosen songs cannot be saved: " + e.Message); return false; }
        }

        /// <summary>The own folder with a folder per moment, made when it is first asked for.</summary>
        public static string MakeOwnFolder()
        {
            foreach (var (_, name) in MusicLibrary.MomentFolders) Directory.CreateDirectory(Path.Combine(OwnFolder, name));
            return OwnFolder;
        }

        // ------------------------------------------------------------------ what plays for a song

        // the choice for a song of the game: its own list first, then its moment's; the mods' below the player's
        static (List<MusicLibrary.Entry> from, bool several) Chosen(string code, MusicMoment moment)
        {
            var list = new List<MusicLibrary.Entry>();
            void Take(IReadOnlyList<string> keys) { foreach (string k in keys) { var e = Library.Find(k); if (e != null && Usable(e)) list.Add(e); } }
            string mode = moment == MusicMoment.None ? "0" : PcGameOptions.Get(OptionPrefix + moment) ?? "0";
            if (code != null) Take(Choices.Of(MusicChoices.SongPrefix + code));
            if (list.Count == 0 && mode == "1") Take(Choices.Of(moment.ToString()));
            if (list.Count == 0 && mode == "2")
            {
                list = Library.For(moment).FindAll(Usable);
                if (list.Count == 1 && list[0].Of.Id == OwnMusic.Id) list.Clear();      // (nothing to shuffle: the game plays its song itself)
            }
            if (list.Count == 0 && mode != "2" && fromMods != null)
            {
                if (code != null) Take(fromMods.Of(MusicChoices.SongPrefix + code));
                if (list.Count == 0 && moment != MusicMoment.None) Take(fromMods.Of(moment.ToString()));
            }
            return (list, list.Count > 1);
        }

        void Choose(Slot s, string code, MusicMoment moment)
        {
            Leave(s, 0.5f);
            s.Code = code;
            s.Moment = moment;
            s.Asked = true;
            var (from, several) = Chosen(code, moment);
            if (from.Count == 0) { s.Told = null; return; }
            var pick = from[random.Next(from.Count)];
            if (several && pick.Key == s.LastKey) pick = from[(from.IndexOf(pick) + 1 + random.Next(from.Count - 1)) % from.Count];
            s.LastKey = pick.Key;
            s.Deck = new MusicDeck(pick, gameObject, !several, MusicSources.Open);
            if (s.Deck.Problem != null) Broken(s);
            else Say((code ?? moment.ToString()) + ": " + pick.Key);
        }

        void Broken(Slot s)
        {
            Say(s.Deck.Entry.Key + ": " + s.Deck.Problem + " (the game's own music plays)");
            s.Deck.Dispose();
            s.Deck = null;
        }

        void Leave(Slot s, float seconds)
        {
            if (s.Deck != null) { s.Deck.Fade(0f, seconds); leaving.Add(s.Deck); s.Deck = null; }
            s.Asked = false;
        }

        // another library or another choice: everything is chosen anew
        void Forget() { Leave(place, 0.2f); Leave(battle, 0.2f); Leave(title, 0.2f); }

        /// <summary>An option or a list was changed: heard at once.</summary>
        public static void Changed() { if (instance != null) instance.Forget(); }

        /// <summary>Another of the shuffled ones for the song playing now. False: nothing of ours plays.</summary>
        public static bool Next()
        {
            if (instance == null) return false;
            var s = instance.battle.Deck != null ? instance.battle : instance.place;
            if (s.Deck == null) return false;
            instance.Choose(s, s.Code, s.Moment);
            instance.nameAsked = true;
            return true;
        }

        /// <summary>There is another song Next can go to where the player is now.</summary>
        public static bool CanNext => instance != null && instance.place.Code != null && Chosen(instance.place.Code, instance.place.Moment).several;

        public const string NamesOption = "songnames";
        bool nameAsked;                             // (Next: its name is shown with the option off too)

        /// <summary>The option was changed: On shows the song playing now, Off takes the name away.</summary>
        public static void NamesChanged()
        {
            if (instance != null) instance.place.Told = null;
            PcSongNotice.Hide();
        }

        // a song of ours is heard: its name, once
        void Tell(Slot s)
        {
            string key = s.Deck.Entry.Key;
            if (s.Told == key && !nameAsked) return;
            s.Told = key;
            if (s != title && !PcStartMenu.MusicInGame && (nameAsked || PcGameOptions.Get(NamesOption) == "1")) PcSongNotice.Show(s.Deck.Entry.Track.Title, PcMusicScreen.GameName(s.Deck.Entry.Of));
            nameAsked = false;
        }

        // ------------------------------------------------------------------ the Music page's preview

        /// <summary>Plays a track for the Music page; the game's music is silent meanwhile. Null: over.</summary>
        public static void Listen(MusicLibrary.Entry entry)
        {
            Install();
            if (instance.listening != null) { instance.listening.Fade(0f, 0.2f); instance.leaving.Add(instance.listening); instance.listening = null; }
            if (entry == null) return;
            instance.listening = new MusicDeck(entry, instance.gameObject, true, MusicSources.Open);
            instance.listening.Fade(1f, 0.1f);
        }

        /// <summary>What is heard now: the preview, else the player's song for the battle or the place (null: the game's own), how long it has played.</summary>
        public static (MusicLibrary.Entry entry, float seconds, bool preview) Heard
        {
            get
            {
                if (instance == null) return default;
                var d = instance.listening ?? instance.battle.Deck ?? instance.place.Deck ?? instance.title.Deck;
                return d == null || d.Problem != null ? default : (d.Entry, d.Seconds, d == instance.listening);
            }
        }

        /// <summary>What the game's own song of this place is for ("Routes"), or nothing.</summary>
        public static string PlaceName => instance == null || instance.place.Moment == MusicMoment.None || instance.place.Code == null ? "" : PcGameOptions.MusicLabel(instance.place.Moment);

        public static string Listening => instance != null && instance.listening != null ? instance.listening.Entry.Key : null;
        public static string ListeningProblem => instance != null && instance.listening != null ? instance.listening.Problem : null;

        // ------------------------------------------------------------------ the game's events

        /// <summary>The game posts a music event (edit layer m248).</summary>
        public static void Posted(uint id)
        {
            if (instance == null) return;
            switch (id)
            {
                case AK.EVENTS.PLAY_BGM: case AK.EVENTS.PLAY_BGM_GAMEOVER: case AK.EVENTS.PLAY_BGM_CONTEST:
                    instance.stopped = instance.placeSilent = false; instance.placeBack = 0.5f; break;
                case AK.EVENTS.STOP_BGM: instance.stopped = true; instance.placeAway = 2.4f; break;
                case AK.EVENTS.STOP_ALL: instance.stopped = true; instance.placeAway = 0.1f; break;
                case AK.EVENTS.MUTE_BGM: instance.muted = true; break;
                case AK.EVENTS.UNMUTE_BGM: instance.muted = false; break;
                case AK.EVENTS.BA_END: instance.placeBack = 3f; break;
                case AK.EVENTS.EV_SILENCE: instance.Silence(0.1f); break;
                case AK.EVENTS.EV_SILENCE_EVO: case AK.EVENTS.EV_SILENCE_TRADE: instance.Silence(0.5f); break;
                case AK.EVENTS.EV_SILENCE_YARI: instance.Silence(4f); break;
                case AK.EVENTS.EV_SILENCE_SYEIMI: instance.Silence(1.4f); break;
                case AK.EVENTS.EV_END: case AK.EVENTS.EV_END_ARC: case AK.EVENTS.EV_END_TV: instance.Back(3f); break;
                case AK.EVENTS.EV_END_0SEC: instance.Back(1.6f); break;
                case AK.EVENTS.EV_END_0SEC_2: case AK.EVENTS.EV_END_0SEC_3: instance.Back(0.1f); break;
                case AK.EVENTS.END_PRESENT: case AK.EVENTS.B_OTH003: instance.Back(0.8f); break;
                case AK.EVENTS.BA013_TO_NEXT_AREA: instance.Back(1.3f); break;
            }
        }

        void Silence(float seconds) { placeSilent = true; placeAway = seconds; }
        void Back(float seconds) { placeSilent = false; placeBack = seconds; }

        // ------------------------------------------------------------------ every frame

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Install()
        {
            if (instance != null || Application.isEditor) return;
            var go = new GameObject("PcMusic") { hideFlags = HideFlags.HideInHierarchy };
            DontDestroyOnLoad(go);
            instance = go.AddComponent<PcMusicPlayer>();
        }

        static uint State(uint group) => AkSoundEngine.GetState(group, out uint s) == AKRESULT.AK_Success ? s : 0u;

        void LateUpdate()
        {
            float dt = Mathf.Min(Time.unscaledDeltaTime, 0.1f);
            if (replacing != null && replacing.Finished) { replacing = null; Reload(); }
            if (listing != null && listing.Finished)
            {
                string made = listing.Made;
                listing = null;
                unlisted = made == null;
                if (made != null) Library.AddGame(OwnMusic.Id, OwnMusic.Name, made, Say);
            }
            var game = AudioManager.Instance;
            bool sound = game != null && AkSoundEngine.IsInitialized(), possible = sound && (listening != null || !Library.Empty);
            bool replaces = false;
            if (possible)
            {
                uint fight = State(AK.STATES.BGM_BATTLE.GROUP), ev = State(AK.STATES.BGM_EVENT.GROUP), contest = State(AK.STATES.BGM_CONTEST.GROUP);
                bool fighting = fight != 0 && fight != AK.STATES.BGM_BATTLE.STATE.NONE && fight != AK.STATES.BGM_BATTLE.STATE.BA_SILENCE;
                bool event_ = ev != 0 && ev != AK.STATES.BGM_EVENT.STATE.NONE && ev != AK.STATES.BGM_EVENT.STATE.EV_SILENCE_100MS && ev != AK.STATES.BGM_EVENT.STATE.EV_SILENCE_2000MS &&
                              ev != AK.STATES.BGM_EVENT.STATE.EV_SILENCE_VS_TRAINER;
                bool contests = contest != 0 && contest != AK.STATES.BGM_CONTEST.STATE.NONE && contest != AK.STATES.BGM_CONTEST.STATE.B_CON_SILENCE;

                // the battle's song (its victory is another song of the same group)
                var song = fighting ? PcMusicSongs.OfBattle(fight) : default;
                if (song.Code == null) { if (battle.Asked) Leave(battle, 1f); battle.Code = null; }
                else if (!battle.Asked || battle.Code != song.Code) Choose(battle, song.Code, song.Moment);

                // the title screen's music is an event of its own
                bool titles = event_ && ev == AK.STATES.BGM_EVENT.STATE.B_OTH002;
                if (!titles) { if (title.Asked) Leave(title, 1f); }
                else if (!title.Asked) Choose(title, "TITLE", MusicMoment.Title);

                // the place's: kept while something else plays over it
                var at = PcMusicSongs.OfPlace(State(AK.STATES.BGM_FIELD.GROUP));
                bool over = fighting || event_ || contests || placeSilent;
                if (at.Code == null) { if (place.Asked && !over) Leave(place, 1f); }
                else if (!over && (!place.Asked || place.Code != at.Code)) { Choose(place, at.Code, at.Moment); placeBack = 0.4f; }

                var top = fighting ? battle : titles ? title : event_ || contests || placeSilent ? null : place;
                replaces = top?.Deck != null && !stopped;
                float ducked = State(AK.STATES.DUCKING_GENERAL.GROUP) == AK.STATES.DUCKING_GENERAL.STATE.DUCK_ON ? Ducked : 1f;
                Play(battle, top == battle && !stopped, 0.05f, 0.5f);
                Play(title, top == title && !stopped, 0.3f, 0.5f);
                Play(place, top == place && !stopped, placeBack, fighting ? 0.1f : placeAway);
                Tick(Volume(game) * ducked, dt);
                if (top?.Deck != null && !stopped && listening == null && top.Deck.Level > 0f) Tell(top);
                if (listening != null) replaces = listening.Problem == null;
                Original(game, replaces, dt);
            }
            else
            {
                Tick(0f, dt);
                if (sound) Original(game, false, dt);       // (the last song was taken away: the game's own is heard again)
            }
        }

        // a slot heard or waiting: it waits (paused) where it is, and goes on there
        void Play(Slot s, bool heard, float fadeIn, float fadeOut)
        {
            if (s.Deck == null) return;
            if (s.Deck.Problem != null) { Broken(s); return; }
            if (listening != null) heard = false;
            if (s.Deck.Ended && heard) { Choose(s, s.Code, s.Moment); if (s.Deck == null) return; }
            if (heard) { s.Deck.Pause(false); s.Deck.Fade(1f, fadeIn); }
            else
            {
                s.Deck.Fade(0f, fadeOut);
                if (s.Deck.Level <= 0f) s.Deck.Pause(true);
            }
        }

        float lastVolume = -1f;

        void Tick(float volume, float dt)
        {
            // out of focus as the game's own sound (background_audio: stopped, silent, playing)
            bool silent = !Application.isFocused && !PcBackgroundAudio.PlaysWhenUnfocused;
            if (silent) volume = 0f;
            lastVolume = volume;
            place.Deck?.Tick(volume, dt);
            battle.Deck?.Tick(volume * InBattle, dt);
            title.Deck?.Tick(volume, dt);
            listening?.Tick(silent ? 0f : Mathf.Max(volume, 0.25f), dt);
            for (int i = leaving.Count - 1; i >= 0; i--)
            {
                leaving[i].Tick(volume, dt);
                if (leaving[i].Level > 0f && leaving[i].Problem == null && leaving[i].Playing) continue;
                leaving[i].Dispose();
                leaving.RemoveAt(i);
            }
            if ((listenerCheck -= dt) <= 0f && (place.Deck ?? battle.Deck ?? title.Deck ?? listening) != null)
            {
                // Unity's own sound needs one listener; the game's cameras have Wwise's only
                listenerCheck = 2f;
                if (FindAnyObjectByType<AudioListener>() == null) gameObject.AddComponent<AudioListener>();
            }
        }

        // the options' volume, as loud as the game's own at the same setting
        float Volume(AudioManager game)
        {
            if (muted) return 0f;
            float v = game.GetVolume(AudioManager.ListenerType.Bgm, AudioManager.VolumeType.Config) * game.GetVolume(AudioManager.ListenerType.Bgm, AudioManager.VolumeType.Normal);
            return v <= 0f ? 0f : Mathf.Pow(10f, (Decibels(v) - Decibels(1f)) / 20f);
        }

        // how the volume setting sounds in the game: quick near 0, then about 3 dB for each step of ten
        static readonly (float volume, float db)[] steps = { (0f, -80f), (0.002f, -47.6f), (0.133f, -22.7f), (0.3f, -14.3f), (0.467f, -9.5f), (0.583f, -5.9f), (0.689f, -3.3f), (0.8f, 0f), (1f, 6f) };

        static float Decibels(float volume)
        {
            for (int i = 1; i < steps.Length; i++)
                if (volume <= steps[i].volume) return Mathf.Lerp(steps[i - 1].db, steps[i].db, Mathf.InverseLerp(steps[i - 1].volume, steps[i].volume, volume));
            return steps[steps.Length - 1].db;
        }

        // the game's music object on or off: off at once, on again when ours has faded out. The game sets its volume to 1 whenever a volume changes, so off is said again every frame.
        void Original(AudioManager game, bool off, float dt)
        {
            if (off) { originalOff = true; originalWait = 0.4f; }
            else if (!originalOff) return;
            else originalWait -= dt;
            if (listener == null) listener = game.GetComponentInChildren<AkAudioListener>(true);
            if (listener == null) return;
            bool on = originalWait <= 0f;
            AkSoundEngine.SetGameObjectOutputBusVolume(game.gameObject, listener.gameObject, on ? 1f : 0f);
            if (on) originalOff = false;
        }

        // ------------------------------------------------------------------ tests

        /// <summary>What plays in place of the game's song: the track, its level, its loudest sample since asked.</summary>
        public static (string key, float level, float loudest, string problem) Now(string which)
        {
            var d = instance == null ? null : (which == "battle" ? instance.battle : which == "title" ? instance.title : instance.place).Deck;
            return d == null ? (null, 0f, 0f, "") : (d.Entry.Key, d.Playing ? d.Level : 0f, d.Loudest(), d.Problem == null ? "" : ", " + d.Problem);
        }

        public static bool OriginalOff => instance != null && instance.originalOff;

        /// <summary>One line about what plays now.</summary>
        public static string Describe()
        {
            if (instance == null) return "off";
            var i = instance;
            string One(string name, Slot s) => name + "=" + (s.Code ?? "-") + ":" + (s.Deck == null ? "original" : s.Deck.Entry.Key + "@" + s.Deck.Seconds.ToString("0.0") + "s level " + s.Deck.Level.ToString("0.00") +
                " loudest " + s.Deck.Loudest().ToString("0.000") + (s.Deck.Playing ? "" : " paused"));
            return One("place", i.place) + "  " + One("battle", i.battle) + "  " + One("title", i.title) + "  original " + (i.originalOff ? "off" : "on") + "  volume " + i.lastVolume.ToString("0.00") +
                (i.stopped ? "  stopped" : "") + (i.muted ? "  muted" : "") + (i.placeSilent ? "  silent" : "");
        }
    }
}
#endif
