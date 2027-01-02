#if !SWITCH
// National Dex: distortion rifts - tears that open across Sinnoh after the Champion, with Pokemon of later generations behind them. NOT
// shipped code. The design is the project author's; every number, name and text is in RiftTable, the rules in RiftRules,
// the tear itself in RiftTear, the visit behind it in RiftRoom, the key item in RiftItem.
//
// This file: the day's set (kept in the save's side file, ZukanFormEx), the tears near the player, and what happens at one: its hint, open or
// close it (Giratina in the game's field-move cut-in), enter. Only in Luminescent mode with the National Dex, for a Champion.
// Multiplayer: a player's tears are their own game's (Personal); nothing is sent and nobody else sees them. Showing a tear to others is a
// later stage: Mine() lists what there is to show. "Start a raid" at an open tear (option natdex.raids): RaidTear.
using System;
using System.Collections;
using System.Collections.Generic;
using Dpr.EvScript;
using Dpr.MsgWindow;
using PcPlatform;
using Pml;
using Pml.PokePara;
using UnityEngine;

namespace NatDex
{
    public sealed class Rifts : MonoBehaviour
    {
        public const string Option = "natdex.rifts";
        const float Shown = 46f, Kept = 52f;        // metres: a tear appears beyond the picture's edge
        const float Reach = 1.7f;

        static Rifts runner;
        static RiftSet set = new RiftSet();
        static RiftSet.Pool pool;
        static readonly System.Random random = new System.Random();
        static readonly Dictionary<Rift, RiftTear> tears = new Dictionary<Rift, RiftTear>();
        static bool busy, giver;
        static float nextLook;

        /// <summary>For tests: spots in place of the list, and the day.</summary>
        internal static IReadOnlyList<RiftSpot> TestSpots;
        internal static int TestDay;

        static IReadOnlyList<RiftSpot> Spots { get { return TestSpots ?? RiftSpots.All; } }

        /// <summary>How many a day; 0 off.</summary>
        static int Count
        {
            get
            {
                var d = PcGameOptions.Find(Option);
                return d != null && PcGameOptions.On(Option) && int.TryParse(d.Values[PcGameOptions.EffectiveIndex(Option)].value, out int n) ? n : 0;
            }
        }

        public static bool Champion { get { return FlagWork.GetSysFlag(EvWork.SYSFLAG_INDEX.SYS_FLAG_GAME_CLEAR); } }
        public static bool Active { get { return global::ZukanFormEx.Active && Count > 0 && Champion; } }
        internal static bool Busy { get { return busy; } }
        internal static RiftSet Set { get { return set; } }
        internal static IEnumerable<Rift> Mine() { return set.Rifts; }
        internal static RiftTear TearOf(Rift r) { return tears.TryGetValue(r, out var t) ? t : null; }

        // ---- the save's side file

        public static bool HasData { get { return !set.Empty; } }
        public static void Reset() { set = new RiftSet(); pool = null; Hide(); RiftRoom.Forget(); giver = false; }
        public static void Write(List<byte> to) { set.Write(to); }
        public static void Read(byte[] file, int from, int end) { set = RiftSet.Read(file, from, end); }

        // ---- the pool, from the game's tables as they are now

        internal static RiftSet.Pool Pool
        {
            get
            {
                if (pool != null) return pool;
                var evolve = global::Pml.Personal.PersonalSystem.Pc_AllEvolve.Evolve;
                int last = Mathf.Min(1025, evolve.Length - 1);
                pool = RiftRules.Pool(last, Exists, s => evolve[s].ar != null && evolve[s].ar.Length > 0, global::PcRandomizer.IsLegendary, Total);
                pool.Caught = m => ZukanWork.IsGet((uint)m);
                PcConfig.Log("RIFT: " + pool.Legends.Count + " legendary, mythical and Ultra Beast species, " + pool.Paradox.Count + " Paradox Pokemon, " + pool.Strong.Count + " strong ones");
                return pool;
            }
        }

        static global::XLSXContent.PersonalTable.SheetPersonal Data(int species, int form)
        {
            var p = global::Pml.Personal.PersonalSystem.GetPersonalData((MonsNo)species, (ushort)form);
            if (p == null || !p.valid_flag || p.monsno != species) return null;
            return form == 0 || form < p.form_max && p.id != species ? p : null;
        }

        static bool Exists(int species, int form)
        {
            var p = Data(species, form);
            // (its models are listed by sex: 255 none, 254 always female)
            return p != null && GameData.DataManager.GetPokemonCatalog((MonsNo)species, form,
                p.sex == 255 ? global::Pml.Sex.UNKNOWN : p.sex == 254 ? global::Pml.Sex.FEMALE : global::Pml.Sex.MALE, false, false) != null;
        }

        static int Total(int species, int form)
        {
            var p = Data(species, form);
            return p == null ? 0 : p.basic_hp + p.basic_atk + p.basic_def + p.basic_agi + p.basic_spatk + p.basic_spdef;
        }

        // ---- every frame of the field (FieldManager.postLateUpdate)

        static int Today { get { return TestDay != 0 ? TestDay : (int)(GameManager.nowTime.Date.Ticks / TimeSpan.TicksPerDay); } }

        internal static bool Outside
        {
            get
            {
                var type = GameManager.mapInfo[(int)PlayerWork.zoneID].MapType;
                return type == global::MapType.MAPTYPE_ROAD || type == global::MapType.MAPTYPE_TOWN;
            }
        }

        public static void Watch()
        {
            try
            {
                RiftRoom.Watch();
                Hush();
                if (busy || Time.unscaledTime < nextLook) return;
                nextLook = Time.unscaledTime + .4f;
                if (!Active || FieldConnector.IsSetupOperationRunning || EntityManager.activeFieldPlayer == null || PlayerWork.zoneID == ZoneID.UNKNOWN) { Hide(); return; }
                if (RiftRoom.Visiting) return;
                if (set.Check(Spots, Exists) | set.Update(Today, Count, Spots, Pool, random)) Log("the day's tears");
                Show();
            }
            catch (Exception e)
            {
                nextLook = Time.unscaledTime + 30f;
                PcConfig.Log("RIFT: " + e);
            }
        }

        // The game gives A to whoever can be talked to nearby, and the partner stands at the player's side. In front of a tear A is for the one the
        // player looks at: the tear, or the partner after a turn to it (a click on it turns the player).
        static FieldObjectEntity hushed;
        static void Hush()
        {
            var player = EntityManager.activeFieldPlayer;
            var partner = player != null && (Active || RiftRoom.Visiting) ? RiftRoom.Partner : null;
            if (partner != null)
            {
                float aside = Aside(player, partner.worldPosition);
                bool tear = RiftRoom.AtTear(player, out var at) && Aside(player, at) <= aside;
                foreach (var t in tears) tear |= t.Value != null && InFront(player, t.Value.Ground) && Aside(player, t.Value.Ground) <= aside;
                if (!tear) partner = null;
            }
            if (partner == hushed) return;
            if (hushed != null) hushed.EventParams.TalkBit = 15;        // (from every side, as the game sets it for a partner)
            if (partner != null) partner.EventParams.TalkBit = 0;
            hushed = partner;
        }

        static float Aside(FieldPlayerEntity player, Vector3 at)
        {
            Vector3 d = at - player.worldPosition;
            d.y = 0f;
            return Vector3.Angle(player.transform.forward, d);
        }

        static void Show()
        {
            Vector3 player = EntityManager.activeFieldPlayer.worldPosition;
            var gone = new List<Rift>();
            foreach (var t in tears)
                if (t.Value == null || !Outside || !set.Rifts.Contains(t.Key) || Flat(t.Value.Ground - player) > Kept) gone.Add(t.Key);
            foreach (var r in gone) { if (tears[r] != null) Destroy(tears[r].gameObject); tears.Remove(r); }
            if (!Outside) return;
            foreach (var r in set.Rifts)
            {
                if (tears.ContainsKey(r) || Flat(new Vector3(-r.X, 0f, r.Y) - player) > Shown) continue;
                if (!Ground(r.X, r.Y, out var at)) continue;        // (that part of the map is not there yet)
                var tear = RiftTear.Make(at, r.Open, r.Zone * 31 + r.X * 7 + r.Y);
                if (tear != null) tears.Add(r, tear);
            }
        }

        static float Flat(Vector3 d) { d.y = 0f; return d.magnitude; }

        internal static bool Ground(int x, int y, out Vector3 at)
        {
            at = new Vector3(-x, 0f, y);
            if (!Physics.Raycast(new Vector3(-x, 150f, y), Vector3.down, out var hit, 300f, Layer.Ground)) return false;
            at.y = hit.point.y;
            return true;
        }

        static void Hide()
        {
            foreach (var t in tears.Values) if (t != null) Destroy(t.gameObject);
            tears.Clear();
        }

        static void Log(string why)
        {
            var text = new System.Text.StringBuilder("RIFT: ").Append(why).Append(':');
            foreach (var r in set.Rifts) text.Append(' ').Append((ZoneID)r.Zone).Append(" (").Append(r.X).Append(',').Append(r.Y).Append(") ").Append(r.Species).Append('/').Append(r.Form)
                .Append(r.Legend ? " legend" : RiftRules.Paradox(r.Species) ? " paradox" : " strong").Append(' ').Append(r.IVs).Append(r.Open ? " open;" : ";");
            PcConfig.Log(text.ToString());
        }

        // ---- the field is idle; true = this frame's A was for us

        public static bool Tick()
        {
            if (busy) { giver = false; return true; }
            if (RiftRoom.Tick()) return true;                   // (a visit goes on when the option is switched off meanwhile: the tear is the way back)
            if (!Active) { giver = false; return false; }
            if (giver) { giver = false; if (RiftItem.Missing) { Run(Gift()); return true; } }
            if (RiftRoom.Visiting || !Dpr.SubContents.Utils.PushA) return false;
            var player = EntityManager.activeFieldPlayer;
            foreach (var t in tears)
            {
                if (t.Value == null || !InFront(player, t.Value.Ground)) continue;
                Run(Check(t.Key, t.Value));
                return true;
            }
            return false;
        }

        internal static bool InFront(FieldPlayerEntity player, Vector3 at, float reach = Reach)
        {
            Vector3 d = at - player.worldPosition;
            if (Mathf.Abs(d.y) > 1.5f) return false;
            d.y = 0f;
            return d.magnitude < .5f || d.magnitude < reach && Vector3.Angle(player.transform.forward, d) < 60f;
        }

        // One thing at a time, the player's input off meanwhile. A step that leaves the field keeps it off (the transition gives it back).
        internal static void Run(IEnumerator steps)
        {
            if (runner == null)
            {
                var go = new GameObject("Rifts");
                DontDestroyOnLoad(go);
                runner = go.AddComponent<Rifts>();
            }
            busy = true;
            PlayerWork.isPlayerInputActive = false;
            runner.StartCoroutine(Guard(steps));
        }

        static IEnumerator Guard(IEnumerator steps)
        {
            try
            {
                while (true)
                {
                    object now;
                    try { if (!steps.MoveNext()) break; now = steps.Current; }
                    catch (Exception e) { PcConfig.Log("RIFT: " + e); break; }
                    yield return now;
                }
            }
            finally
            {
                busy = false;
                if (PlayerWork.transitionZoneID == ZoneID.UNKNOWN) PlayerWork.isPlayerInputActive = true;
            }
        }

        // ---- what is said and asked

        /// <summary>One of our texts in the player's language, with the game's names in it.</summary>
        internal static string Word(string english)
        {
            var m = global::Dpr.Message.MessageManager.Instance;
            int language = RiftWords.Index((int)m.UserLanguageID, m.IsKanji);
            return RiftItem.Named(RiftWords.In(language, english), language);
        }

        internal static IEnumerator Say(string text, string file = RiftTable.TextFile, string label = RiftTable.TextLabel)
        {
            bool closed = false;
            var window = global::Nuzlocke.NzText.Show(text, () => closed = true, null, true, file, label);
            while (!closed && window != null && window.IsOpen) yield return null;
        }

        /// <summary>A question with these answers; what[0] is the one chosen, the last one when it is cancelled.</summary>
        internal static IEnumerator Ask(string text, string[] answers, int[] what)
        {
            what[0] = answers.Length - 1;
            bool done = false, asked = false;
            MsgWindow window = null;
            window = global::Nuzlocke.NzText.Show(text, () => { if (!asked) done = true; }, () =>
            {
                asked = true;
                MsgWindowManager.OpenCustomMenu(Array.ConvertAll(answers, Word), i => { if (i >= 0 && i < answers.Length) what[0] = i; done = true; });
            }, false, RiftTable.TextFile, RiftTable.TextLabel);
            while (!done) yield return null;
            if (window != null && window.IsOpen) window.CloseWindow();
            yield return null;
        }

        // ---- at a tear: its hint, then open or close it; an open one can be entered

        static IEnumerator Check(Rift rift, RiftTear tear)
        {
            string hint = Word(RiftRules.Hint(rift));
            PcTest.Probe("rift_hint");
            if (RiftItem.Missing) { yield return Say(hint); yield break; }
            if (rift.Open) runner.StartCoroutine(Prepare(tear.Ground));
            looking = true;
            runner.StartCoroutine(FindGiratina());      // (while the player reads and chooses)
            bool raids = rift.Open && RaidTear.On;
            var answers = raids ? new[] { RiftTable.Enter, RaidText.Word(RaidWords.Start), RiftTable.Close, RiftTable.Leave }
                : rift.Open ? new[] { RiftTable.Enter, RiftTable.Close, RiftTable.Leave } : new[] { RiftTable.Open, RiftTable.Close, RiftTable.Leave };
            var chosen = new int[1];
            RaidPlan raid = null;
            while (true)
            {
                yield return Ask(hint, answers, chosen);
                if (!raids || chosen[0] != 1) break;
                var plan = new RaidPlan[1];
                yield return RaidTear.Plan(rift, plan);
                if (plan[0] == null) continue;          // (back, or it cannot be: said there)
                raid = plan[0];
                chosen[0] = 0;
                break;
            }
            if (raids && raid == null && chosen[0] > 1) chosen[0]--;
            if (chosen[0] == 0 && rift.Open)
            {
                while (preparing) yield return null;
                RiftRoom.Enter(rift, raid);
            }
            else if (chosen[0] == 0)
            {
                yield return CutIn();
                yield return Run(tear.Open(), tear);
                rift.Open = true;
                PcTest.Probe("rift_opened");
            }
            else if (chosen[0] == 1)
            {
                yield return CutIn();
                yield return Gone(rift);
            }
        }

        // (the ground and the sky behind the tear, while the player reads; given back when nobody enters)
        static bool preparing;
        static IEnumerator Prepare(Vector3 at)
        {
            preparing = true;
            try
            {
                var steps = new Stack<IEnumerator>(new[] { RiftSky.Prepare(at), RiftFloor.Load() });
                while (steps.Count > 0)
                {
                    object now = null;
                    try { if (!steps.Peek().MoveNext()) { steps.Pop(); continue; } now = steps.Peek().Current; }
                    catch (Exception e) { PcConfig.Log("RIFT: " + e); steps.Pop(); continue; }
                    if (now is IEnumerator more) steps.Push(more); else yield return now;
                }
            }
            finally { preparing = false; }
            while (busy) yield return null;
            if (!RiftRoom.Visiting) { RiftFloor.Clear(); RiftSky.Clear(); }
        }

        static IEnumerator Run(IEnumerator scene, RiftTear tear)
        {
            while (tear != null && scene.MoveNext()) yield return scene.Current;
        }

        /// <summary>The tear closes for good; another one opens elsewhere, without a word.</summary>
        internal static IEnumerator Gone(Rift rift)
        {
            var tear = TearOf(rift);
            if (tear != null) yield return Run(tear.Close(), tear);
            Lose(rift);
        }

        internal static void Lose(Rift rift)
        {
            tears.Remove(rift);
            set.Replace(rift, Count, Spots, Pool, random);
            PcTest.Probe("rift_closed");
            Log("one closed");
        }

        // The player's own Giratina answers, with its form and colours: the first in the party, else the first in the boxes, one box a frame.
        static PokemonParam own;
        static bool looking;
        static IEnumerator FindGiratina()
        {
            own = null;
            var party = PlayerWork.playerParty;
            for (uint i = 0; own == null && i < party.GetMemberCount(); i++) own = Giratina(party.GetMemberPointer(i));
            for (int tray = 0; own == null && tray < Dpr.Box.BoxPokemonWork.TRAY_MAX; tray++)
            {
                yield return null;
                for (int pos = 0; own == null && pos < 30; pos++) own = Giratina(Dpr.Box.BoxPokemonWork.GetPokemon(tray, pos));
            }
            looking = false;
        }
        static PokemonParam Giratina(PokemonParam p) { return p != null && !p.IsNull() && (int)p.GetMonsNo() == 487 && !p.IsEgg(global::Pml.PokePara.EggCheckType.BOTH_EGG) ? p : null; }

        // Giratina in the game's field-move cut-in (as for Cut and Rock Smash) with its cry. The game advances it only inside its move
        // scripts, so this drives it frame by frame.
        static IEnumerator CutIn()
        {
            var ev = EvDataManager.Instanse;
            var cut = ev != null ? ev.FieldWazaCutIn : null;
            if (cut == null) yield break;
            float wait = 0f;
            while (looking && wait < 3f) { wait += Time.deltaTime; yield return null; }
            int form = own != null ? own.GetFormNo() : 0;
            if (own != null) cut.Load(own); else cut.Load((MonsNo)487, 0, global::Pml.Sex.UNKNOWN, false);
            PcConfig.Log("RIFT: Giratina answers, " + (own != null ? "the player's own, form " + form + (own.IsRare() ? ", shiny" : "") : "nobody's"));
            own = null;
            wait = 0f;
            while (!cut.IsLoaded && wait < 10f) { wait += Time.deltaTime; yield return null; }
            if (!cut.IsLoaded) { PcConfig.Log("RIFT: Giratina's cut-in did not load"); yield break; }
            cut.Play();
            ev.PlayVoice(487, form, 0);
            // (Play starts with a picture of the field; it is only busy once that is there, a frame later)
            for (wait = 0f; !cut.IsBusy && wait < 2f; wait += Time.deltaTime) { cut.Update(Time.deltaTime); yield return null; }
            for (wait = 0f; cut.IsBusy && wait < 8f; wait += Time.deltaTime) { cut.Update(Time.deltaTime); yield return null; }
            cut.Release();
            PcTest.Probe("rift_cutin");
            yield return new WaitForSeconds(.2f);
        }

        // ---- the key item: handed over after a talk with its giver, whenever a Champion has none

        /// <summary>From Luminescent's script runner: the script that runs now.</summary>
        public static void Heard(EvDataManager manager)
        {
            if (giver || (int)PlayerWork.zoneID != GiverZone || !RiftItem.Missing || !Active) return;
            int i = manager.Lumi_eventListIndex;
            var events = manager.Lumi_eventList;
            if (events == null || i < 0 || i >= events.Length || events[i] == null) return;
            string label = events[i].GetScript.Label;
            foreach (string s in RiftTable.GiverScripts) if (label.StartsWith(s, StringComparison.Ordinal)) { giver = true; return; }
        }
        static readonly int GiverZone = (int)Enum.Parse(typeof(ZoneID), RiftTable.GiverZone);

        static IEnumerator Gift()
        {
            foreach (string line in RiftTable.GiverLines) yield return Say(Word(line), RiftTable.GiverFile, RiftTable.GiverLabel);
            if (!RiftItem.Give()) yield break;
            yield return Got(Word(RiftTable.ItemName));
            PcTest.Probe("rift_gift");
        }

        static IEnumerator Got(string what)
        {
            global::Audio.AudioManager.Instance.PlaySe(global::AK.EVENTS.M_FI013, null);
            yield return Say(Word(RiftTable.Got).Replace("{0}", what));
        }

        // ---- the items of its forms, from the Pokemon itself: caught or beaten, once, and only those the player has none of.
        // Which those are, and whether the player has one: FormItemTable. Without them in the import nothing is given or noted.

        internal static int[] Owed(Rift rift)
        {
            if (!RiftTable.GiveFormItems || set.Given.Contains(rift.Species)) return Array.Empty<int>();
            return Array.FindAll(FormItemTable.ItemsOf(rift.Species), id => !FormItemTable.Has(id));
        }

        internal static IEnumerator GiveItems(Rift rift, int[] owed)
        {
            var names = new List<string>();
            foreach (int id in owed)
            {
                ItemWork.AddItem(id, 1);
                names.Add(ItemWork.GetItemInfo(id).Name);
            }
            if (names.Count == 0) yield break;
            set.Given.Add(rift.Species);
            PcConfig.Log("RIFT: " + rift.Species + " gives " + string.Join(", ", names));
            PcTest.Probe("rift_items");
            var m = global::Dpr.Message.MessageManager.Instance;
            yield return Got(RiftWords.List(RiftWords.Index((int)m.UserLanguageID, m.IsKanji), names));
        }
    }
}
#endif
