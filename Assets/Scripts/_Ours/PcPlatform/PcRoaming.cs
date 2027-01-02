#if !SWITCH
// PC platform layer: wild Pokemon you can see on the overworld.
// Backported from uDPRE 0.5.15 (PcRoaming of its player). Placing one, how it walks and when it is touched are Lustre's own.
//
// The overworld's wild Pokemon walk around the player the way the Grand Underground's symbol encounters do (PcRoamAI.cs);
// walking into one starts its battle (FieldManager.PcSymbolBattle). They are rolled from the area's encounter table
// (FieldEncount.PcRollSymbol), on land and while surfing, and appear / go only where the camera does not show them; the others
// stay where they were over a battle. settings.ini, read once at start: roaming = 0 (off, the shipped game) | 1 (with the
// random encounters) | 2 (instead of them: FieldEncount_Check starts no random battle - Poke Radar, roaming legendaries and
// partner double battles stay); roaming_count = 1..8 (default 4); roaming_chase = 0..100 percent of them notice the player
// and run at him (default 25).
using System;
using System.Collections.Generic;
using Dpr.Battle.Logic;
using Dpr.Field.Walking;
using Pml.PokePara;
using SmartPoint.AssetAssistant;
using UnityEngine;

namespace PcPlatform
{
    public partial class PcRoaming : MonoBehaviour
    {
        public class Symbol
        {
            public global::Dpr.Field.EncountResult result;
            public global::Pml.PokeParty party;
            public PokemonParam param;
            public global::XLSXContent.PokemonInfo.SheetCatalog catalog;
            public bool water;
            public bool chases;
            public Vector3 spawn;
            public Vector3 pos;
            public Quaternion rot;
            public float age;
            public string bundle;
            public AssetRequestOperation op;
            public bool loaded;
            public GameObject prefab;
            public GameObject go;
            public FieldPokemonEntity entity;
            public WalkingCharacterController chara;
            public bool alpha;      // an Alpha Pokemon (PcAlphas)
            public int tera = -1;   // Terastallized, into this type (NatDex.TeraWild)
            public bool glows;      // ... with its crystal on (the files are there)
            public bool Rare => alpha || tera >= 0;
            public bool bold;       // it would chase the player without being one
            public bool called;     // ... it has called out
            public float growth = 1f;   // ... how much bigger than its species
            public bool anywhere, still;    // tests: placed in the camera's view; stands
            public bool inView;     // a test put it there: it may appear in the picture
            public bool? asleep;    // what it did when it was taken off the field for a battle (option "lively")
            // in a multiplayer session (PcRoamShared.cs)
            internal global::Udpr.Multiplayer.MpWild.Shared share;     // what the host knows of it; null: this player's alone
            internal bool puppet;                       // another player's game moves it
            internal ushort nonce; internal float offeredAt;           // offered to the host, no answer yet
            internal bool settled;                      // it has appeared
            internal Vector3 full; internal float size = 1f;           // its scale, and how much of it while it appears or goes
            internal global::Udpr.Multiplayer.MpWildWire.Move told; internal float toldAt;
            internal PcLivelyField.Life life; internal int lifeOf = -1;
            internal int saw;

            public float Height { get { return Mathf.Clamp(catalog.BodySize * 3f, 2f, 6f) * growth; } }
            public float Body { get { return AlphaRules.Body(catalog.BodySize, growth); } }

            public Symbol() { }
        }

        const float FarDrop = 46f;
        const int MinRing = 8;
        const int MaxRing = 24;
        const int FarTiles = 30;
        const int Spacing = 3;
        const int DoorRange = 5;
        const int Tries = 40;
        const float Lifetime = 90f;
        const float SpawnEvery = 0.5f;
        const float HitHeight = 1.99f;
        const float ViewMargin = 0.15f;
        const float TouchGrace = 3f;
        const float NoticeGrace = 6f;
        const float AlphaCall = 14f;    // an Alpha calls out when the player comes this near

        public static int Mode { get; set; }
        static int maxCount = 4;
        static int chasePercent = 25;
        static PcRoaming instance;
        static BtlResult lastResult = BtlResult.BTL_RESULT_WIN;
        static List<uint> lastCaught = new List<uint>();

        bool afterBattle;
        bool graceArmed;
        List<Symbol> stillOn = new List<Symbol>();
        Symbol battled;
        List<Symbol> symbols = new List<Symbol>();
        List<Symbol> kept = new List<Symbol>();
        ZoneID keptZone = (ZoneID)(-1);
        List<Symbol> orphans = new List<Symbol>();
        PcRoamWalking walking = new PcRoamWalking();
        float nextSpawn;
        ZoneID zone = (ZoneID)(-1);
        FieldManager field;
        Symbol touched;
        float touchAfter;
        float noticeAfter;
        bool stopped;

        public static bool NoRandomEncounters { get { return Mode == 2; } }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Install()
        {
            Load();
            Ensure();
        }

        // the settings: the game's options (PcGameOptions roaming / roaming.count / roaming.chase - the Options
        // window); while a game has never had them chosen, settings.ini roaming / roaming_count /
        // roaming_chase as before
        static void Load()
        {
            int v = 0;
            string s = null;
            // (in a multiplayer session the three are the session's values - Match options, PcGameOptions.EffectiveIndex - and the
            // old ini keys do not count: the session agreed on the options, so a world from the ini would differ from the other side's)
            try { s = Opt("roaming", "roaming", false); } catch (Exception) { s = PcSettingsIni.Get("roaming"); }
            Mode = s != null && int.TryParse(s.Trim(), out v) && (uint)v < 3 ? v : 0;
            try { s = Opt("roaming.count", "roaming_count", true); } catch (Exception) { s = PcSettingsIni.Get("roaming_count"); }
            if (s != null && int.TryParse(s.Trim(), out v))
                maxCount = Mathf.Clamp(v, 1, 8);
            try { s = Opt("roaming.chase", "roaming_chase", true); } catch (Exception) { s = PcSettingsIni.Get("roaming_chase"); }
            if (s != null && int.TryParse(s.Trim(), out v))
                chasePercent = Mathf.Clamp(v, 0, 100);
            PcConfig.Log("ROAMING: mode " + Mode
                + (Mode == 0 ? " (as the game)" : Mode == 1 ? " (visible wild Pokemon + random encounters)" : " (visible wild Pokemon instead of random encounters)")
                + (Mode == 0 ? "" : ", up to " + maxCount + ", " + chasePercent + "% chase"));
        }

        // an option's setting: the session's or the chosen one; else the ini key, else (orDefault) the option's default
        static string Opt(string key, string iniKey, bool orDefault)
        {
            if (PcGameOptions.SessionValue(key) || PcGameOptions.Chosen(key))
                return PcGameOptions.Get(key);
            return PcSettingsIni.Get(iniKey) ?? (orDefault ? PcGameOptions.Get(key) : null);
        }

        static void Ensure()
        {
            if ((Mode != 0 || PcMods.HasModFile("NatDex/natdex.json")) && instance == null)
            {
                var go = new GameObject("PcRoaming");
                go.hideFlags = HideFlags.HideInHierarchy;
                DontDestroyOnLoad(go);
                instance = go.AddComponent<PcRoaming>();
            }
        }

        // Zones with no visible wild Pokemon: none on file, the Underground / Union Room / Secret Bases, the Battle Tower
        // rooms (ColiseumRoomManager up), D11R0101 (251) and EVERYWHERE (345).
        public static bool ZoneAllowed(ZoneID z)
        {
            if ((int)z < 0 || (int)z == 251 || (int)z == 345)
                return false;
            if ((int)z >= GameManager.mapInfo.ZoneData.Length)
                return false;
            if (ZoneWork.IsUnderGround(z) || ZoneWork.IsUnionRoom(z) || ZoneWork.IsSecretBase(z))
                return false;
            if (ColiseumRoomManager.isInstantiated)
                return false;
            return GameManager.GetFieldEncountData(z) != null;
        }

        // The screen is (nearly) black: Pokemon may appear and go anywhere.
        public static bool Covered()
        {
            return SmartPoint.Components.Fader.fillPower >= 0.95f;
        }

        // Feet, middle or head (height) inside the field camera's view, with a margin. No camera: in view.
        public static bool InView(Vector3 feet, float height)
        {
            Camera cam = GameManager.fieldCamera != null ? GameManager.fieldCamera.GetCamera() : null;
            if (cam == null)
                return true;
            float scale = 1f;   // uDPRE: PcWidescreen.On narrows it (not in this tree)
            for (int i = 0; i < 3; i++)
            {
                Vector3 v = cam.WorldToViewportPoint(feet + Vector3.up * (i * height * 0.5f));
                if (0f < v.z)
                {
                    float x = (v.x - 0.5f) * scale + 0.5f;
                    float y = (v.y - 0.5f) * scale + 0.5f;
                    if (-ViewMargin < x && x < 1f + ViewMargin && -ViewMargin < y && y < 1f + ViewMargin)
                        return true;
                }
            }
            return false;
        }

        /// <summary>The options changed (PcGameOptions.Set), or a multiplayer session's values began or ended (MpSession): read
        /// again - on starts them, off sends the ones out away.</summary>
        public static void Reload()
        {
            Load();
            Ensure();
        }

        GameObject dexPartner;
        int dexSpecies, dexForm;
        bool dexRare, dexFemale;

        // The walking manager can replace the entity on zone changes, or reuse
        // one when a partner changes form. Wait for its renderer to be ready.
        void UpdatePartnerModel()
        {
            var fw = FieldManager.fwMng;
            var controller = fw != null ? fw.GetPartnerPokeController() : null;
            var entity = controller != null && controller.model != null && !controller.model.isDestroyed ? controller.model.entity : null;
            if (entity == null || !entity.gameObject.activeInHierarchy) return;
            var param = fw.PartnerPokeParam;
            if (param == null || param.IsNull()) return;
            var owner = entity.gameObject;
            int species = (int)param.GetMonsNo(), form = param.GetFormNo();
            bool rare = param.IsRare(), female = param.GetSex() == global::Pml.Sex.FEMALE;
            if (owner == dexPartner && species == dexSpecies && form == dexForm && rare == dexRare && female == dexFemale) return;
            if (!PcBattleModel.HasCompatibleBody(owner)) return;
            PcBattleModel.AttachField(owner, species, form, rare, female);
            dexPartner = owner;
            dexSpecies = species;
            dexForm = form;
            dexRare = rare;
            dexFemale = female;
        }

        // A stationary symbol does not join the roaming population. It reuses
        // the bundle lifetime and the imported idle, even with roaming off.
        Symbol bond;
        int bondDay;
        float bondRetry;
        bool announced;
        // Lustre's choice, not source data: a sea rock on Route 226 the player reaches by Surf (the design asks only for that).
        static readonly Vector2Int Rock = new Vector2Int(731,350);

        void UpdateBond()
        {
            var player = EntityManager.activeFieldPlayer;
            var fm = FieldManager.Instance;
            int day = player != null && fm != null && !PlayerWork.isBattling && global::ZukanFormEx.Active
                ? global::Mega.BondEncounter.Today() : 0;
            if (day == 0 || day != bondDay)
            {
                if (bond != null) Release(bond);
                bond = null;
                announced = false;
                bondDay = day;
                bondRetry = 0;
                if (day == 0) return;
            }
            var ev = global::Dpr.EvScript.EvDataManager.Instanse;
            if (!PlayerWork.isPlayerInputActive || fm.IsEncountUpdate() || ev == null ||
                PlayerWork.transitionZoneID != ZoneID.UNKNOWN || FieldConnector.IsSetupOperationRunning ||
                ev.IsRunningEvent() || global::Dpr.UI.UIManager.IsFieldOpenMenu()) return;
            if (!announced)
            {
                if (!PcMods.HasModFile("NatDex/Models/658_1.ref") || !PcMods.HasModFile("NatDex/Models/658_2.ref")) return;
                announced = true;
                global::Mega.FantinaGift.Show(PcStartMenuWords.W("Something is watching from the waves…"));
            }
            var delta = player.gridPosition - Rock;
            if (delta.sqrMagnitude > 20*20)
            {
                if (bond != null) Release(bond);
                bond = null;
                return;
            }
            if (bond == null)
            {
                if (Time.unscaledTime < bondRetry) return;
                var p = global::Mega.BondEncounter.Create(day);
                var catalog = global::Dpr.SubContents.Utils.GetPokemonCatalog(p);
                if (catalog == null) return;
                string bundle = global::Dpr.SubContents.Utils.GetPokemonAssetbundleName(catalog.AssetBundleName);
                bond = new Symbol { param=p, catalog=catalog, bundle=bundle, water=true,
                    pos=new Vector3(.5f-Rock.x,2.12f,Rock.y-.5f), rot=Quaternion.identity };
                bond.op = AssetManager.AppendAssetBundleRequest(bundle,true,null,null);
                AssetManager.DispatchRequests(null);
                return;
            }
            if (bond.op != null) Finish(bond,true);
            if (!bond.go)
            {
                // A completed request can contain no usable prefab. Release its
                // bundle and back off before retrying while the player stays here.
                if (bond.op == null)
                {
                    Release(bond);
                    bond = null;
                    bondRetry = Time.unscaledTime + 5;
                }
                return;
            }
            if (!player.IsSwim()) return;
            if (Vector2.Distance(new Vector2(player.worldPosition.x,player.worldPosition.z),new Vector2(bond.pos.x,bond.pos.z)) > 2.15f) return;
            if ((GameController.push & (int)global::nn.hid.NpadButton.A) == 0) return;
            ev.PlayVoice(658,1,0);
            global::Mega.BondEncounter.Start(fm,day,bond.param);
        }

        void Update()
        {
            AskedTooLong();
            UpdateBond();
            if (EntityManager.activeFieldPlayer != null && !PlayerWork.isBattling && global::ZukanFormEx.Active)
                UpdatePartnerModel();
            if (Mode == 0 && (symbols.Count > 0 || kept.Count > 0 || battled != null))
            {
                DropAll();                          // (switched off in the Options window)
                ReleaseKept();
            }
            for (int i = orphans.Count - 1; i >= 0; i--)
            {
                if (orphans[i].op != null)
                {
                    var req = orphans[i].op.assetBundleRequest;
                    if (req != null)
                    {
                        if (req.status < RequestStatus.Complete)
                            continue;
                        if (req.status == RequestStatus.Complete)
                            AssetManager.UnloadAssetBundle(orphans[i].bundle);
                    }
                }
                orphans.RemoveAt(i);
            }
            if (Mode == 0)
                return;                             // off: only the pending bundle releases above still run

            FieldPlayerEntity player = EntityManager.activeFieldPlayer;
            FieldManager fm = FieldManager.Instance;
            var ev = global::Dpr.EvScript.EvDataManager.Instanse;
            bool covered = Covered();
            if (player == null || fm == null || ev == null || (object)fm != (object)field)
            {
                if (symbols.Count > 0)
                    Keep(false);
                field = fm;
                return;
            }
            if (PlayerWork.isBattling || fm.IsEncountUpdate())
            {
                if (!stopped)
                {
                    stopped = true;
                    walking.StopAll(true);
                }
                if (covered || PlayerWork.isBattling)
                    Keep(true);
                return;
            }
            if (PlayerWork.zoneID != zone)
            {
                if (covered)
                {
                    DropAll();
                    ReleaseKept();
                }
                zone = PlayerWork.zoneID;
            }
            Share(player, covered);
            if (afterBattle)
            {
                afterBattle = false;
                graceArmed = true;
                noticeAfter = float.MaxValue;
                touchAfter = float.MaxValue;
                SoloAfterBattle();
            }
            if (kept.Count > 0)
                Restore(covered);
            bool busy = !PlayerWork.isPlayerInputActive || ev.IsRunningEvent() || global::Dpr.UI.UIManager.IsFieldOpenMenu();
            if (graceArmed && !busy && !covered)
                StartGraces();
            bool armed = graceArmed;
            bool hold = busy || armed;
            if (stopped != hold)
            {
                stopped = hold;
                walking.StopAll(hold);
            }
            float dt = Time.deltaTime;
            for (int i = symbols.Count - 1; i >= 0; i--)
            {
                Symbol s = symbols[i];
                if (s.go == null && (object)s.chara != null)
                {
                    // the game destroyed the clone (the field went away under it)
                    Keep(false);
                    return;
                }
                if (s.go == null)
                {
                    if (s.nonce != 0)
                        continue;   // the host has not answered yet
                    if (s.op != null && !Finish(s, covered))
                        continue;   // still loading
                    if (s.go == null)
                    {
                        Release(s);
                        symbols.RemoveAt(i);
                        continue;
                    }
                }
                s.pos = s.go.transform.position;
                s.rot = s.go.transform.rotation;
                if (!busy && !armed)
                    s.age += dt;
                Grow(s, dt);
                float d = Vector2.Distance(new Vector2(s.pos.x, s.pos.z), new Vector2(player.worldPosition.x, player.worldPosition.z));
                if (!s.puppet && (FarTiles < d || (s.Rare ? Lifetime * 2f : Lifetime) < s.age || (s.water != player.IsSwim() && MinRing < d)))
                {
                    if ((covered || !InView(s.pos, s.Height)) && !PassOn(s, (s.Rare ? Lifetime * 2f : Lifetime) < s.age))
                    {
                        Release(s);
                        symbols.RemoveAt(i);
                        continue;
                    }
                }
                if (s.alpha && !s.called && !busy && !armed && d < AlphaCall && !Asleep(s) && !(s.puppet && s.share.Asleep))      // (a sleeping one calls once it is up)
                {
                    s.called = true;
                    PcAlphas.Call(s.param, false, d);
                }
                if (!busy && !armed && s.share != null && s.size >= 1f && CanTouch(player, s))
                {
                    if (Ask(s))
                        return;
                }
                else if (!busy && !armed && s.share == null && s.nonce == 0 && s.result != null && CanTouch(player, s))
                {
                    Battle(fm, s);
                    return;
                }
            }
            if (!ZoneAllowed(zone))
                return;
            if (FlagWork.GetSysFlag(global::Dpr.EvScript.EvWork.SYSFLAG_INDEX.SYS_FLAG_PAIR))
                return;
            if (ev.IsRunningEvent())
                return;
            if (global::Dpr.UI.UIManager.IsFieldOpenMenu())
                return;
            if (!covered && !PlayerWork.isPlayerInputActive)
                return;
            int n = CountHere(player);
            if (maxCount <= n || !MayRoll())
                return;
            if (!covered)
            {
                if (Time.unscaledTime < nextSpawn)
                    return;
                nextSpawn = Time.unscaledTime + SpawnEvery;
                TrySpawn(player, false);
                return;
            }
            // behind a black screen: fill up at once
            for (; n < maxCount; n++)
                TrySpawn(player, true);
        }

        public void Freeze(bool stop)
        {
            if (stopped == stop)
                return;
            stopped = stop;
            walking.StopAll(stop);
        }

        /// <summary>Whether the player touches the Pokemon that stands at p.</summary>
        static bool Hit(FieldPlayerEntity player, Symbol s, Vector3 p)
        {
            if (player.IsSwim() != s.water)
                return false;

            var apart = p - player.worldPosition;
            // Somebody on a bridge above it does not touch it.
            if (Mathf.Abs(apart.y) > HitHeight)
                return false;

            return apart.x * apart.x + apart.z * apart.z < s.Body * s.Body;
        }

        void Battle(FieldManager fm, Symbol s)
        {
            if (!stopped)
            {
                stopped = true;
                walking.StopAll(true);
            }
            if (s.chara != null && s.chara.emoticon != null)
                s.chara.emoticon.Delete();
            touched = s;
            var life = LifeOf(s);
            if (life != null)
                life.Touch();
            PcConfig.Log("ROAMING: battle " + s.param.GetMonsNo() + " Lv " + s.param.GetLevel() + (s.param.IsRare() ? " (shiny)" : ""));
            fm.PcSymbolBattle(s.result, s.party, s.water);
        }

        // Rolls one Pokemon from the area's encounter table and puts it on a free cell 8..24 tiles around the player (3..24
        // behind a black screen), out of the camera's view, not near another one or a door; its model loads in the background.
        void TrySpawn(FieldPlayerEntity player, bool covered)
        {
            bool swim = player.IsSwim();
            Vector2Int grid = player.gridPosition;
            var doors = new List<Vector3>();
            var doorObjs = EntityManager.fieldDoorObjects;
            if (doorObjs == null)
                return;
            for (int i = 0; i < doorObjs.Length; i++)
            {
                if (doorObjs[i] != null)
                    doors.Add(doorObjs[i].transform.position);
            }
            Vector3 found = Vector3.zero;
            bool ok = false;
            int minRing = covered ? 3 : MinRing;
            for (int t = 0; t < Tries && !ok; t++)
            {
                float angle = UnityEngine.Random.Range(0f, Mathf.PI * 2f);
                float r = UnityEngine.Random.Range((float)minRing, (float)MaxRing);
                var cell = new Vector2Int(grid.x + Mathf.RoundToInt(Mathf.Cos(angle) * r), grid.y + Mathf.RoundToInt(Mathf.Sin(angle) * r));
                int code, stop;
                GameManager.GetAttribute(cell, out code, out stop);
                var table = GameManager.GetAttributeTable(code);
                if (table == null || !table.Encount || stop != 0 || AttributeID.MATR_IsWater(code) != swim)
                    continue;
                var pos = new Vector3(-cell.x, player.worldPosition.y, cell.y);
                if (!swim)
                {
                    if (!CollisionUtility.IsCollideGround(pos, 10f, Layer.Ground))
                        continue;
                    pos.y += CollisionUtility.CollideGround(pos, 10f, Layer.Ground);
                    if (Mathf.Abs(pos.y - player.worldPosition.y) > 4f)
                        continue;
                }
                if (global::Dpr.SubContents.Utils.isEnterbleAttribute(pos, swim ? global::Ug.MoveType.Water : global::Ug.MoveType.Ground) != global::Dpr.SubContents.Utils.MoveTypeResult.OK)
                    continue;
                if (!Clear(pos, swim, pos.y))
                    continue;
                bool near = false;
                foreach (Symbol o in symbols)
                {
                    // (where it came up, and where it has walked to since)
                    if (global::Dpr.SubContents.Utils.IsInDistance(o.spawn, pos, Spacing) || o.entity != null && global::Dpr.SubContents.Utils.IsInDistance(o.entity.transform.position, pos, Spacing))
                        near = true;
                }
                foreach (Vector3 door in doors)
                {
                    if (global::Dpr.SubContents.Utils.IsInDistance(door, pos, DoorRange))
                        near = true;
                }
                if (near)
                    continue;
                if (!covered && InView(pos, 3f))
                    continue;
                found = pos;
                ok = true;
            }
            if (!ok)
                return;

            var result = global::Dpr.Field.FieldEncount.PcRollSymbol(swim);
            if (result == null)
                return;
            var party = PcAlphas.VisibleParty(result, !RareOut(), Roomy(found));
            if (party == null || party.GetMemberCount() == 0)
                return;
            PokemonParam p = party.GetMemberPointer(0);
            if (p == null || p.IsNull() || p.GetMonsNo() == global::Pml.MonsLimit.TamagoNo)
                return;
            var s = new Symbol();
            s.result = result;
            s.party = party;
            s.param = p;
            s.water = swim;
            s.spawn = found;
            s.pos = found;
            s.alpha = PcAlphas.Shown(p);
            s.tera = global::NatDex.TeraWild.Of(p);
            s.bold = UnityEngine.Random.Range(0, 100) < chasePercent;
            s.chases = s.bold || s.alpha;
            s.rot = Quaternion.Euler(0f, UnityEngine.Random.Range(0f, 360f), 0f);
            s.catalog = global::Dpr.SubContents.Utils.GetPokemonCatalog(p);
            if (s.catalog == null)
                return;     // uDPRE throws here (null catalog)
            if (!covered && InView(found, s.Height))
                return;
            s.bundle = global::Dpr.SubContents.Utils.GetPokemonAssetbundleName(s.catalog.AssetBundleName);
            s.op = AssetManager.AppendAssetBundleRequest(s.bundle, true, null, null);
            AssetManager.DispatchRequests(null);
            symbols.Add(s);
            OfferUp(s);
            PcConfig.Log("ROAMING: spawned " + p.GetMonsNo() + " Lv " + p.GetLevel() + (covered ? " (black screen)" : "") + ", " + symbols.Count + " here");
        }

        /// <summary>The option Alpha Pokemon or Wild Tera Pokemon was switched: those that carry the mark look and behave as it says now.</summary>
        internal static void RareChanged()
        {
            if (instance == null) return;
            foreach (Symbol s in instance.symbols) instance.Present(s);
            foreach (Symbol s in instance.kept) instance.Present(s);
            if (instance.battled != null) instance.Present(instance.battled);
        }

        void Present(Symbol s)
        {
            bool now = PcAlphas.Shown(s.param);
            int tera = global::NatDex.TeraWild.Of(s.param);
            if (now == s.alpha && tera == s.tera)
                return;
            s.alpha = now;
            s.tera = tera;
            s.chases = s.bold || now;
            s.growth = 1f;              // (Place: an Alpha's own)
            if (s.go == null)
                return;                 // (still loading, or off the field for a battle)
            s.pos = s.go.transform.position;
            s.rot = s.go.transform.rotation;
            Unplace(s);
            Place(s);
        }

        // An Alpha or a Terastallized one is about: only one at a time.
        bool RareOut()
        {
            foreach (Symbol s in symbols) if (s.Rare) return true;
            foreach (Symbol s in kept) if (s.Rare) return true;
            return battled != null && battled.Rare || SharedRareNear();
        }

        // Room for an Alpha: nothing solid within two metres of the cell's middle.
        static bool Roomy(Vector3 pos)
        {
            return !Physics.CheckSphere(new Vector3(pos.x, pos.y + 2.2f, pos.z), 2f, Layer.Jump | Layer.Obstacle);
        }

        // The model's asset bundle is done: take its prefab and place a clone (unless the camera now shows the spot). False while
        // it still loads.
        bool Finish(Symbol s, bool covered)
        {
            if (s.op == null)
                return true;
            var req = s.op.assetBundleRequest;
            if (req == null)
                return true;
            if (req.status < RequestStatus.Complete)
                return false;
            s.op = null;
            s.loaded = req.status == RequestStatus.Complete;
            if (s.loaded && req.cache != null && req.cache.loadedAssets != null)
            {
                var assets = req.cache.loadedAssets;
                for (int i = 0; i < assets.Length; i++)
                {
                    s.prefab = assets[i] as GameObject;
                    if (s.prefab != null)
                        break;
                }
                if (s.prefab != null)
                {
                    if (!covered && !s.anywhere && !s.inView && InView(s.pos, s.Height))
                        return true;
                    Place(s);
                }
            }
            else
            {
                PcConfig.Log("ROAMING: " + s.bundle + " did not load (" + req.status + ")");
            }
            return true;
        }

        // Instantiate, switched on: the game's object loader switches some field models off, their clones must be on.
        public static GameObject CloneActive(GameObject prefab)
        {
            GameObject go = UnityEngine.Object.Instantiate(prefab);
            if (go != null && !go.activeSelf)
                go.SetActive(true);
            return go;
        }

        /// <summary>Puts a waiting Pokemon (or the bond rock) on the field, now that its prefab has been loaded.</summary>
        void Place(Symbol s)
        {
            var species = (int)s.param.GetMonsNo();
            var form = (int)s.param.GetFormNo();
            var rare = s.param.IsRare();

            s.go = CloneActive(s.prefab);
            s.go.transform.SetPositionAndRotation(s.pos, s.rot);

            var size = s.catalog.FieldWalkingScale;
            if (!(size > 0f))
                size = s.catalog.FieldScale;
            if (!(size > 0f))
                size = 1f;

            if (s == bond)
            {
                s.go.transform.localScale = Vector3.one * (size * 1.4f);
                PcBattleModel.AttachField(s.go, 658, 1, rare, false);
                PcBondRipple.Attach(s.go);
                PcTest.Probe("bond_rock");
                return;
            }

            var entity = s.go.GetComponent<FieldPokemonEntity>();
            if (entity == null)
            {
                UnityEngine.Object.Destroy(s.go);
                s.go = null;
                return;
            }
            s.entity = entity;

            // The walker below is made for the size the Pokemon has at that moment, so all growing comes first.
            s.go.transform.localScale = Vector3.one * size;
            var alpha = PcAlphas.Shown(s.param);
            if (alpha)
            {
                s.growth = PcAlphas.Big(s.go, species, form);
                PcAlphaLook.Attach(s.go);
            }

            if (s.tera >= 0) s.glows = PcTeraGlow.Wild(s.go, s.tera);

            if (s.puppet)
            {
                // (as another player's walking Pokemon, MpWorldAvatars: out of the game's own scans, moved by PlayPuppets)
                entity.Unregister();
                entity.IsIgnorePlayerCollision = true;
                entity.SetPositionDirect(s.pos);
                entity.SetYawAngleDirect(s.rot.eulerAngles.y);
                s.life = null;
                s.lifeOf = -1;
                Dress(s, species, form, rare);
                Appear(s);
                return;
            }

            entity.EventParams.SaveObject = false;
            if (s.water)
                entity.isLanding = false;

            var chara = walking.ToWalkingCharacter(entity);
            s.chara = chara;
            // Becoming a walker ties the entity to story flag 1, which would hide it. This has to stay behind that call.
            entity.EventParams.VanishFlagIndex = -1;

            chara.model.SetPokemonParam(s.param);
            chara.model.collisionModel.isIgnoreCollision = true;
            chara.view.isWaitMotionMove = s.catalog.Waitmoving;

            Dress(s, species, form, rare);
            SetUpRoaming(s, alpha);
            if (s.share != null)
                Appear(s);

            // The manager ignores "stop" when it is stopped already, and the new one would walk about alone.
            if (stopped)
            {
                walking.StopAll(false);
                walking.StopAll(true);
            }
        }

        /// <summary>Its own look: an imported model, Spinda's spots.</summary>
        static void Dress(Symbol s, int species, int form, bool rare)
        {
            if (ZukanFormEx.Active)
                PcBattleModel.AttachField(s.go, species, form, rare, s.param.GetSex() == Pml.Sex.FEMALE);

            var spots = s.go.GetComponentInChildren<Dpr.PatcheelPattern>(true);
            if (spots != null)
                spots.SetPattern(s.param.GetPersonalRnd());
        }

        /// <summary>Tells a new Pokemon where it lives and how it behaves.</summary>
        void SetUpRoaming(Symbol s, bool alpha)
        {
            var chara = s.chara;
            var param = s.param;
            var water = s.water;

            var roam = (PcRoamModel)chara.model.AI.aiModel;
            roam.water = water;
            roam.chases = s.chases;
            roam.frozen = s.still;
            roam.InitPos = s.spawn;
            roam.noticeAfter = noticeAfter;
            roam.entrancePosition = DoorPlaces();

            roam.newLife = () => PcLivelyField.Wild(chara, param, water, null);
            roam.life = PcLivelyField.Wild(chara, param, water, s.asleep);
            roam.lifeOf = PcLivelyField.Switched;

            if (!alpha)
                return;

            roam.sight = 9f;
            roam.sightAngle = 75f;
            roam.chaseReach = 7f;
            roam.rounds = true;
            var self = s.entity.transform;
            roam.noticed = () =>
            {
                var player = EntityManager.activeFieldPlayer;
                var distance = player != null ? Vector3.Distance(self.position, player.worldPosition) : 0f;
                PcAlphas.Call(param, true, distance);
            };
        }

        /// <summary>Where the doors of the area are. Empty when there are none.</summary>
        static List<Vector3> DoorPlaces()
        {
            var places = new List<Vector3>();
            var doors = EntityManager.fieldDoorObjects;
            if (doors != null)
            {
                foreach (var door in doors)
                {
                    if (door != null)
                        places.Add(door.transform.position);
                }
            }
            return places;
        }

        // Takes the clone off the field. False when the game's removal threw and it was unhooked by hand (the walking manager
        // is then replaced).
        bool Unplace(Symbol s)
        {
            bool intact = true;
            if (s == null)
                return intact;
            var life = LifeOf(s);
            if (life != null)
                s.asleep = life.Mind.Rests;
            if ((object)s.chara == null)
            {
                if (s.go != null)
                    UnityEngine.Object.Destroy(s.go);
            }
            else if (s.go != null && s.entity != null && s.chara != null)
            {
                try
                {
                    var ev = global::Dpr.EvScript.EvDataManager.Instanse;
                    if (ev != null)
                        ev.FieldObjectEntityRemove(s.entity);
                    walking.SubWalkingCharacter(s.entity, true);
                }
                catch (Exception e)
                {
                    PcConfig.Log("ROAMING: taking " + s.bundle + " off the field: " + e.GetType().Name + " - by hand");
                    Sequencer.earlyLateUpdate -= s.chara.MyUpdate;
                    Sequencer.lateUpdate -= s.chara.MyLateUpdate;
                    EntityManager.Remove(s.entity);
                    UnityEngine.Object.Destroy(s.go);
                    walking = new PcRoamWalking();
                    stopped = false;
                    intact = false;
                }
            }
            else
            {
                Sequencer.earlyLateUpdate -= s.chara.MyUpdate;
                Sequencer.lateUpdate -= s.chara.MyLateUpdate;
                intact = false;
            }
            s.go = null;
            s.entity = null;
            s.chara = null;
            return intact;
        }

        // Unplace, and let go of the model's asset bundle (later, by Update, when it is still loading).
        bool Release(Symbol s)
        {
            bool intact = Unplace(s);
            if (s.op == null)
            {
                if (s.loaded)
                    AssetManager.UnloadAssetBundle(s.bundle);
            }
            else
            {
                orphans.Add(s);
            }
            s.loaded = false;
            s.prefab = null;
            return intact;
        }

        void DropAll()
        {
            bool intact = true;
            foreach (Symbol s in symbols)
                intact &= Release(s);
            symbols.Clear();
            touched = null;
            if (battled != null)
            {
                intact &= Release(battled);
                battled = null;
            }
            stillOn.Clear();
            foreach (Symbol s in leaving)
                intact &= Release(s);
            leaving.Clear();
            if (!intact)
                walking = new PcRoamWalking();
            stopped = false;
            walking.StopAll(false);
        }

        // A battle (or the field going away): every placed Pokemon is taken off the field and kept for Restore; the one being
        // battled is kept apart (battled) for SoloAfterBattle.
        void Keep(bool fieldThere)
        {
            bool intact = true;
            foreach (Symbol s in leaving)
                intact &= Release(s);
            leaving.Clear();
            foreach (Symbol s in symbols)
            {
                s.nonce = 0;
                s.size = 1f;
                if (s == touched && s.prefab != null && s.loaded)
                {
                    intact &= Unplace(s);
                    if (battled != null && battled != s)
                        Release(battled);
                    battled = s;
                    continue;
                }
                if (s != touched && s.prefab != null && s.loaded)
                {
                    intact &= Unplace(s);
                    kept.Add(s);
                    continue;
                }
                intact &= Release(s);
            }
            symbols.Clear();
            touched = null;
            keptZone = zone;
            afterBattle = true;
            ResetWalking(intact & fieldThere);
        }

        // Back from the battle in the same zone: the kept Pokemon are placed again where they were (unless that is in view).
        void Restore(bool covered)
        {
            touchAfter = Time.unscaledTime + TouchGrace;
            noticeAfter = Time.unscaledTime + NoticeGrace;
            if (keptZone != zone || PlayerWork.zoneID != zone)
            {
                ReleaseKept();
                return;
            }
            foreach (Symbol s in kept)
            {
                if (s.prefab == null || !Again(s) || (!covered && s.share == null && InView(s.pos, s.Height)))
                {
                    Release(s);
                    continue;
                }
                Place(s);
                if (s.go == null)
                    Release(s);
                else
                    symbols.Add(s);
            }
            kept.Clear();
        }

        public static void NoteBattleResult(BtlResult r)
        {
            lastResult = r;
            global::Udpr.Multiplayer.MpWild.BattleEnded(r);
            global::Mega.BondEncounter.End(r);
            global::NatDex.RiftRoom.Ended(r);
        }

        // The personal randoms of the Pokemon caught in a battle.
        public static void NoteBattleCatches(List<PokemonParam> own, List<PokemonParam> other)
        {
            lastCaught.Clear();
            var lists = new List<PokemonParam>[] { own, other };
            for (int i = 0; i < lists.Length; i++)
            {
                if (lists[i] == null)
                    continue;
                foreach (PokemonParam p in lists[i])
                {
                    if (p != null && !p.IsNull())
                        lastCaught.Add(p.GetPersonalRnd());
                }
            }
        }

        // The last battle was run from (and forget it).
        public static bool RanAway()
        {
            BtlResult r = lastResult;
            lastResult = BtlResult.BTL_RESULT_WIN;
            return r == BtlResult.BTL_RESULT_RUN;
        }

        // The Pokemon just battled: when the player ran, it stays where it was; otherwise it goes.
        void SoloAfterBattle()
        {
            Symbol b = battled;
            if (b == null)
                return;
            battled = null;
            BtlResult r = lastResult;
            lastResult = BtlResult.BTL_RESULT_WIN;
            if (b.share != null)
            {
                kept.Add(b);        // (the host says whether it is still there: Restore)
                return;
            }
            if (r == BtlResult.BTL_RESULT_RUN && b.prefab != null && keptZone == zone && PlayerWork.zoneID == zone)
            {
                Place(b);
                if (b.go != null)
                {
                    symbols.Add(b);
                    PcConfig.Log("ROAMING: ran from " + b.param.GetMonsNo() + " - it stays");
                    return;
                }
            }
            Release(b);
        }

        // After a battle, once the player can move: no touching for TouchGrace, no noticing for NoticeGrace; the ones the
        // player stands in (stillOn) cannot be touched until he has left them.
        void StartGraces()
        {
            graceArmed = false;
            touchAfter = Time.unscaledTime + TouchGrace;
            noticeAfter = Time.unscaledTime + NoticeGrace;
            stillOn.Clear();
            FieldPlayerEntity player = EntityManager.activeFieldPlayer;
            foreach (Symbol s in symbols)
            {
                if (s.chara != null)
                {
                    var m = s.chara.model.AI.aiModel as PcRoamModel;
                    if (m != null)
                        m.noticeAfter = noticeAfter;
                }
                if (player != null && s.go != null && Hit(player, s, s.go.transform.position))
                    stillOn.Add(s);
            }
        }

        bool CanTouch(FieldPlayerEntity player, Symbol s)
        {
            bool hit = Hit(player, s, s.pos);
            // (leaving one during the grace counts too: stepping back onto it after the grace is a touch)
            bool on = stillOn.Count > 0 && stillOn.Contains(s);
            if (on && !hit)
                stillOn.Remove(s);
            if (Time.unscaledTime < touchAfter || on)
                return false;
            return hit;
        }

        void ReleaseKept()
        {
            foreach (Symbol s in kept)
                Release(s);
            kept.Clear();
        }

        void ResetWalking(bool intact)
        {
            if (!intact)
                walking = new PcRoamWalking();
            stopped = false;
            walking.StopAll(false);
        }

        // Room for a Pokemon at pos (height y): on ground within 1.5 (land), nothing solid around its body.
        public static bool Clear(Vector3 pos, bool water, float y)
        {
            var at = new Vector3(pos.x, y, pos.z);
            if (!water)
            {
                if (!CollisionUtility.IsCollideGround(at, 2f, Layer.Ground))
                    return false;
                if (Mathf.Abs(CollisionUtility.CollideGround(at, 2f, Layer.Ground)) > 1.5f)
                    return false;
            }
            return !Physics.CheckSphere(new Vector3(pos.x, y + 0.5f, pos.z), 0.35f, Layer.Jump | Layer.Obstacle);
        }

        /// <summary>Whether a step brings a Pokemon into the body of another one. Two that already stand in each other may walk apart.</summary>
        public static bool IntoAnother(BaseEntity who, Vector3 from, Vector3 to)
        {
            if (instance == null) return false;
            Symbol self = instance.symbols.Find(s => s.entity == who);
            if (self == null) return false;
            foreach (Symbol s in instance.symbols)
            {
                if (s == self || s.entity == null || !s.entity.gameObject.activeInHierarchy) continue;
                var there = s.entity.transform.position;
                if (Mathf.Abs(there.y - to.y) > HitHeight) continue;
                float after = Flat(to, there);
                // (Body is what the player walks into: it has the player's own half width in it)
                float room = self.Body + s.Body - PlayerHalf;
                if (after < room * room && after < Flat(from, there)) return true;
            }
            return false;
        }

        const float PlayerHalf = 0.3f;
        static float Flat(Vector3 a, Vector3 b) => (a.x - b.x) * (a.x - b.x) + (a.z - b.z) * (a.z - b.z);

        public static float GroundAt(Vector3 pos, bool water, float y)
        {
            if (water)
                return y;
            return CollisionUtility.CollideGround(new Vector3(pos.x, y, pos.z), 2f, Layer.Ground) + y;
        }

        public static float GroundY(Vector3 at, float refY)
        {
            var p = new Vector3(at.x, refY, at.z);
            if (CollisionUtility.IsCollideGround(p, 20f, Layer.Ground))
                refY = CollisionUtility.CollideGround(p, 20f, Layer.Ground) + refY;
            return refY;
        }

        // ---- tests (PcTestAlpha)

        internal static List<Symbol> TestSymbols()
        {
            return instance != null ? instance.symbols : new List<Symbol>();
        }

        internal static bool TestTouch()
        {
            foreach (Symbol s in TestSymbols())
            {
                if (!s.Rare || s.go == null) continue;
                instance.Battle(FieldManager.Instance, s);
                return true;
            }
            return false;
        }

        // One visible Pokemon beside the player, whatever the camera sees: an Alpha or (plain) not. Null when it is on its way.
        internal static string TestSpawn(int species, int form, int near, bool still, bool alpha, bool rare = false, bool tera = false)
        {
            var player = EntityManager.activeFieldPlayer;
            if (instance == null || player == null || Mode == 0) return "Visible wild Pokemon is off";
            var result = global::Dpr.Field.FieldEncount.PcRollSymbol(player.IsSwim());
            if (result == null) return "no wild Pokemon here";
            if (species > 0)
            {
                result.Enemy[0] = (global::Pml.MonsNo)species;
                result.karanaForm = form;
            }
            Vector3 at = Vector3.zero;
            bool ok = false;
            for (int ring = near; ring < near + 4 && !ok; ring++)
                for (int k = 0; k < 24 && !ok; k++)
                {
                    float angle = (k % 2 == 0 ? k : -k) * Mathf.PI / 24f - Mathf.PI / 2f;       // from the screen's top outwards
                    at = player.worldPosition + new Vector3(Mathf.Cos(angle) * ring, 0f, Mathf.Sin(angle) * ring);
                    ok = Clear(at, player.IsSwim(), at.y);
                    foreach (Symbol o in instance.symbols)
                        if (Vector3.Distance(o.pos, at) < 2.5f) ok = false;
                }
            if (!ok) return "no free place";
            PcAlphas.Force = alpha;
            global::NatDex.TeraWild.Force = tera;
            var party = PcAlphas.VisibleParty(result, alpha || tera, alpha);
            PcAlphas.Force = global::NatDex.TeraWild.Force = false;
            var p = party.GetMemberPointer(0);
            if (rare && !p.IsRare()) p.SetRare();
            var s = new Symbol { result = result, party = party, param = p, water = player.IsSwim(), spawn = at, pos = at, alpha = PcAlphas.Shown(p), tera = global::NatDex.TeraWild.Of(p),
                chases = !still && alpha, rot = Quaternion.LookRotation(player.worldPosition - at), catalog = global::Dpr.SubContents.Utils.GetPokemonCatalog(p) };
            if (s.catalog == null) return "no such model";
            s.still = still;
            s.bundle = global::Dpr.SubContents.Utils.GetPokemonAssetbundleName(s.catalog.AssetBundleName);
            s.op = AssetManager.AppendAssetBundleRequest(s.bundle, true, null, null);
            AssetManager.DispatchRequests(null);
            s.anywhere = true;
            instance.symbols.Add(s);
            return null;
        }

        // ---- tests (PcTestLively.cs): a given Pokemon at a given place

        static PcLivelyField.Life LifeOf(Symbol s)
        {
            var m = s.go != null && s.chara != null && s.chara.model != null && s.chara.model.AI != null ? s.chara.model.AI.aiModel as PcRoamModel : null;
            return m != null ? m.life : null;
        }

        // it sleeps (PcRoamModel.Asleep): an Alpha does not call out then
        static bool Asleep(Symbol s)
        {
            var life = LifeOf(s);
            return life != null && PcLivelyField.On && life.Asleep;
        }

        internal static bool TestSpawn(PokemonParam p, Vector3 at, bool water, bool chase, bool battle, bool asleep)
        {
            if (instance == null || Mode == 0 || p == null) return false;
            var s = new Symbol { param = p, water = water, spawn = at, pos = at, chases = chase, bold = chase, alpha = PcAlphas.Shown(p), tera = global::NatDex.TeraWild.Of(p), rot = Quaternion.identity };
            s.party = new global::Pml.PokeParty();
            s.party.AddMember(p);
            s.catalog = global::Dpr.SubContents.Utils.GetPokemonCatalog(p);
            if (s.catalog == null) return false;
            s.pos.y = s.spawn.y = GroundAt(at, water, at.y);
            s.bundle = global::Dpr.SubContents.Utils.GetPokemonAssetbundleName(s.catalog.AssetBundleName);
            s.inView = true;
            if (asleep) s.asleep = true;
            if (battle) s.result = new global::Dpr.Field.EncountResult { Type = global::Dpr.Field.EncountResult.BtlType.Single };
            s.op = AssetManager.AppendAssetBundleRequest(s.bundle, true, null, null);
            AssetManager.DispatchRequests(null);
            instance.symbols.Add(s);
            return true;
        }

        internal static void TestDrop() { if (instance != null) instance.DropAll(); }

        static readonly List<PcLivelyField.Life> testLives = new List<PcLivelyField.Life>();
        internal static List<PcLivelyField.Life> TestLives()
        {
            testLives.Clear();
            if (instance != null)
                foreach (Symbol s in instance.symbols)
                {
                    var life = LifeOf(s);
                    if (life != null) testLives.Add(life);
                }
            return testLives;
        }

        public PcRoaming() { }
    }
}
#endif
