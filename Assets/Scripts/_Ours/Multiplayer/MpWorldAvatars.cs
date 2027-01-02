#if !SWITCH
// Multiplayer stage 3: world presence, the field half (MpWorld is the network half).
//
// Sends this player's state every 1/30 s tick (MpWorld drops unchanged ones between its 0.25 s idle resends) and its profile
// when it changes, and draws the other players of this area: each avatar is a clone of its character's field prefab (the
// game's own model - MpWardrobe says which bundle; the Underground's UgOpcManager builds its other players the same way),
// taken out of the EntityManager (never the active player, never in NPC / event scans) and ignored by the player's collision.
// Movement: the samples are played on the sender's clock, 0.1 s behind, position and yaw interpolated (a jump of 5 units or
// more snaps), the sender's animation clip replayed, the bicycle shown. Avatars exist only in the overworld (not the
// Underground, Union Room or Colosseum - those show their players their own way), not while this player is in a battle or
// away, and only for players in the same area with a state younger than StaleAfter.
// Techniques after uDPRE 0.5.15's PcWorld / PcWorldAvatar (clone of the dress prefab, Unregister, clock offset + 0.1 s delay,
// 5 m snap, clip replay); written for this port, no code taken over.
using System;
using System.Collections.Generic;
using UnityEngine;

namespace Udpr.Multiplayer
{
    public sealed class MpWorldAvatars : MonoBehaviour
    {
        const float SendEvery = 1f / 30f;
        const float ProfileEvery = 1f;
        const float StaleAfter = 3f;
        const float Delay = 0.1f;                   // seconds behind the sender
        const float SnapSqr = 25f;                  // 5 units

        static MpWorldAvatars instance;
        float sendTimer, profileTimer;
        bool hooked;

        sealed class Avatar
        {
            public byte Id;
            public int Gen;                           // the peer's ProfileGen it was built for
            public GameObject Go;
            public FieldPlayerEntity Player;          // (the protagonist prefabs are FieldPlayerEntity)
            public BaseEntity Entity;
            public AnimationPlayer Anim;
            public bool Loading;
            public int LoadToken;
            public double Offset; public bool HasOffset;
            public int Form = -1;
            public string Character;
            // the player's walking Pokemon (FieldWalkingManager's partner on its side)
            public string FKey;                       // species/form/sex/rare/pattern it was built for (null: none)
            public GameObject FGo;
            public int FMons, FForm;
            public bool FFemale;
            public BaseEntity FEntity;
            public AnimationPlayer FAnim;
            public int FToken;
            public PcPlatform.PcLivelyField.Life FLife;  // (what it does while it stands; null with the option off)
            public int FLifeOf = -1;                 // the PcLivelyField.Switched it was made for
        }
        const int FollowerGroup = 31;                 // (FieldManager.abUnloader group of other players' Pokemon: the game's own 0..4 never unload them)
        readonly Dictionary<int, UnityEngine.Object> followerAssets = new Dictionary<int, UnityEngine.Object>();
        readonly Dictionary<byte, Avatar> avatars = new Dictionary<byte, Avatar>();
        int tokens;
        ushort localArea = MpWorld.AwayArea;

        static void Log(string s) { UnityEngine.Debug.Log("[MpWorldAvatars] " + s); }

        /// <summary>(MpSession) The session started.</summary>
        internal static void Install()
        {
            if (instance != null) return;
            var go = new GameObject("MpWorldAvatars");
            DontDestroyOnLoad(go);
            instance = go.AddComponent<MpWorldAvatars>();
        }

        /// <summary>(MpSession) The session ended.</summary>
        internal static void Uninstall()
        {
            if (instance == null) return;
            instance.DespawnAll();
            Destroy(instance.gameObject);
            instance = null;
        }

        /// <summary>How many avatars stand in this area now (PcTest worldstate).</summary>
        public static int Shown
        {
            get
            {
                int n = 0;
                if (instance != null) foreach (var av in instance.avatars.Values) if (av.Go != null) n++;
                return n;
            }
        }

        /// <summary>Where another player's avatar stands now (MpHeal: the nurse turns to it).</summary>
        public static bool PositionOf(byte slot, out Vector3 at)
        {
            at = default;
            if (instance == null || !instance.avatars.TryGetValue(slot, out var av) || av.Go == null || av.Entity == null) return false;
            at = av.Entity.worldPosition;
            return true;
        }

        /// <summary>Another player's avatar while it is out, or null (MpEmote: what its balloon hangs over).</summary>
        public static GameObject ObjectOf(byte slot) =>
            instance != null && instance.avatars.TryGetValue(slot, out var av) && av.Go != null && av.Entity != null && av.Go.activeInHierarchy ? av.Entity.gameObject : null;

        /// <summary>The nearest other player standing in front of this player within reach (MpTalk: the talk button).</summary>
        public static bool InFront(float reach, out byte slot)
        {
            slot = 0;
            var me = EntityManager.activeFieldPlayer;
            if (instance == null || me == null) return false;
            Vector3 pos = me.worldPosition, fwd = me.transform.forward;
            fwd.y = 0f;
            if (fwd.sqrMagnitude < 1e-4f) return false;
            fwd.Normalize();
            float best = reach;
            bool found = false;
            foreach (var av in instance.avatars.Values)
            {
                if (av.Go == null || av.Entity == null || !av.Go.activeInHierarchy) continue;
                Vector3 d = av.Entity.worldPosition - pos;
                if (Mathf.Abs(d.y) > 1.5f) continue;
                d.y = 0f;
                float dist = d.magnitude;
                if (dist > best || dist < 0.05f || Vector3.Dot(d / dist, fwd) < 0.6f) continue;
                best = dist; slot = av.Id; found = true;
            }
            return found;
        }

        /// <summary>How many other players' walking Pokemon are out in this area now (PcTest worldstate).</summary>
        public static int FollowersShown
        {
            get
            {
                int n = 0;
                if (instance != null) foreach (var av in instance.avatars.Values) if (av.FGo != null && av.FGo.activeSelf) n++;
                return n;
            }
        }

        /// <summary>PcTest worldstate: one line per peer.</summary>
        public static List<string> Describe()
        {
            var l = new List<string>();
            foreach (var kv in MpWorld.Peers)
            {
                var p = kv.Value;
                string av = "no avatar";
                if (instance != null && instance.avatars.TryGetValue(kv.Key, out var a))
                    av = a.Loading ? "loading " + a.Character : a.Go != null ? "avatar " + a.Character + " at " + Fmt(a.Entity.worldPosition) + (a.Anim != null ? " clip " + a.Anim.currentIndex : "")
                        + (a.FGo != null ? ", Pokemon " + p.Profile.FMons + (a.FGo.activeSelf ? " at " + Fmt(a.FEntity.worldPosition) : " (in)") : p.Profile.FMons != 0 ? ", Pokemon " + p.Profile.FMons + " not built" : "") : "avatar gone";
                l.Add((MpWorld.NameOf(kv.Key) ?? "?") + " #" + kv.Key + ": " + (p.HasProfile ? "look " + MpWardrobe.At(p.Profile.Look) + " parts " + p.Profile.Parts : "no profile")
                    + ", where zone " + p.WhereZone + " flags " + p.WhereFlags + " map cell " + p.CellX + "," + p.CellY
                    + (p.HasState ? ", state zone " + p.Last.Zone + " at " + Fmt(p.Last.Pos) + " " + (Time.realtimeSinceStartup - p.LastAt).ToString("0.0") + " s ago" : ", no state")
                    + ", " + av);
            }
            return l;
        }

        static string Fmt(Vector3 v) => "(" + v.x.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture) + ", " + v.z.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture) + ")";

        void OnEnable()
        {
            if (hooked) return;
            SmartPoint.AssetAssistant.Sequencer.update += Tick;
            SmartPoint.AssetAssistant.Sequencer.lateUpdate += LateTick;
            hooked = true;
        }

        void OnDisable()
        {
            if (!hooked) return;
            SmartPoint.AssetAssistant.Sequencer.update -= Tick;
            SmartPoint.AssetAssistant.Sequencer.lateUpdate -= LateTick;
            hooked = false;
        }

        // ------------------------------------------------------------------ where this player is

        static FieldPlayerEntity LocalPlayer
        {
            get
            {
                var p = EntityManager.activeFieldPlayer;
                return p != null && p.gameObject.activeInHierarchy ? p : null;
            }
        }

        /// <summary>This player is in the overworld proper (avatars are drawn, its state is "here").</summary>
        static bool InField
        {
            get
            {
                if (FieldManager.Instance == null || LocalPlayer == null || PlayerWork.isBattling) return false;
                if (ZoneWork.IsUnderGround(PlayerWork.zoneID)) return false;
                if (NatDex.RiftRoom.Visiting) return false;     // (each player's rift is their own; a raid would change this)
                if (UnionRoomManager.isInstantiated || ColiseumRoomManager.isInstantiated || UgNetworkManager.isInstantiated) return false;
                return true;
            }
        }

        static bool Busy
        {
            get
            {
                try
                {
                    var ev = Dpr.EvScript.EvDataManager.Instanse;
                    return Dpr.UI.UIManager.IsFieldOpenMenu() || (ev != null && ev.IsRunningEvent());
                }
                catch (Exception) { return false; }
            }
        }

        // ------------------------------------------------------------------ each frame

        void Tick(float deltaTime)
        {
            if (MpSession.Current == null) { DespawnAll(); return; }
            try { SendMine(); } catch (Exception e) { Log("send: " + e.GetType().Name + " " + e.Message); }
            try { Manage(); } catch (Exception e) { Log("avatars: " + e.GetType().Name + " " + e.Message); }
        }

        void SendMine()
        {
            float dt = Time.unscaledDeltaTime;
            profileTimer -= dt;
            if (profileTimer <= 0f)
            {
                profileTimer = ProfileEvery;
                int look = MpWardrobe.MyLook();
                if (look >= 0)
                {
                    var prof = new MpWorld.Profile { Look = (ushort)look, Color = (byte)Mathf.Clamp(PlayerWork.colorID, 0, 15), BikeColor = (byte)Mathf.Min(PlayerWork.bicycleColor, (byte)15), Parts = MyParts() };
                    MyFollower(ref prof);
                    MpWorld.SendProfile(prof);
                }
                // the Town Map cell (MpTownmap; NoCell where the map has none for this place)
                if (MpTownmap.MyCell(out var cx, out var cy)) MpWorld.SendCell(cx, cy);
                else MpWorld.SendCell(MpWorld.NoCell, MpWorld.NoCell);
            }
            sendTimer += dt;
            if (sendTimer < SendEvery) return;
            sendTimer = Mathf.Min(sendTimer - SendEvery, SendEvery);
            var s = new MpWorld.State { Zone = (ushort)Mathf.Clamp((int)PlayerWork.zoneID, 0, 0xFFFE), Ms = (uint)(Time.realtimeSinceStartupAsDouble * 1000.0) };
            var player = LocalPlayer;
            if (!InField || player == null)
            {
                s.Flags = (byte)(MpWorld.Flag.Away | (PlayerWork.isBattling ? MpWorld.Flag.Battle | MpWorld.Flag.Busy : 0));
            }
            else
            {
                s.Pos = player.worldPosition; s.Yaw = Mathf.Repeat(player.yawAngle, 360f);
                var anim = player.GetAnimationPlayer();
                s.Anim = (byte)Mathf.Clamp(anim != null ? anim.currentIndex : 0, 0, 255);
                s.Form = (byte)(PlayerWork.IsFormBicycle() ? 1 : PlayerWork.IsFormSwim() ? 2 : 0);
                s.Flags = (byte)((player.DashFlag ? MpWorld.Flag.Dash : 0) | (Busy ? MpWorld.Flag.Busy : 0) | (MpDoors.MineOpen ? MpWorld.Flag.Door : 0));
                // the walking Pokemon, while it is out
                var ctl = FieldManager.fwMng != null ? FieldManager.fwMng.GetPartnerPokeController() : null;
                var fe = ctl != null && ctl.gameObject.activeInHierarchy && ctl.model != null ? ctl.model.entity : null;
                if (fe != null)
                {
                    var fp = fe.worldPosition;
                    if (Mathf.Abs(fp.x) <= MpWorld.MaxCoord && Mathf.Abs(fp.y) <= MpWorld.MaxCoord && Mathf.Abs(fp.z) <= MpWorld.MaxCoord)
                    {
                        s.FFlags = 1; s.FPos = fp; s.FYaw = Mathf.Repeat(fe.yawAngle, 360f);
                        var fa = ctl.view != null ? ctl.view.GetAnimPlayer() : null;
                        s.FAnim = (byte)Mathf.Clamp(PcPlatform.PcLivelyField.PeerAnim(fa != null ? fa.currentIndex : 0), 0, 255);
                    }
                }
            }
            if (!(Mathf.Abs(s.Pos.x) <= MpWorld.MaxCoord && Mathf.Abs(s.Pos.y) <= MpWorld.MaxCoord && Mathf.Abs(s.Pos.z) <= MpWorld.MaxCoord))
            {
                // (a position the host would refuse - far out or not a number: sent as a plain away state, nothing of the pose or the
                // follower in it, so the host's checks pass and it does not count as a broken frame)
                s = new MpWorld.State { Zone = s.Zone, Ms = s.Ms, Flags = (byte)((s.Flags & (byte)(MpWorld.Flag.Battle | MpWorld.Flag.Busy)) | (byte)MpWorld.Flag.Away) };
            }
            MpWorld.SendState(s);
        }

        // the walking Pokemon's look (species, form, sex, shiny; the personality value only for Spinda's spots - nothing else
        // about the Pokemon leaves this game: docs/MULTIPLAYER_SECURITY.md rule 7)
        static void MyFollower(ref MpWorld.Profile prof)
        {
            var fw = FieldManager.fwMng;
            var pp = fw != null ? fw.PartnerPokeParam : null;
            if (pp == null || !fw.IsPokeParaOK(pp)) return;
            prof.FMons = (ushort)pp.GetMonsNo();
            prof.FForm = (byte)Mathf.Min(pp.GetFormNo(), 127);
            prof.FSex = (byte)Mathf.Clamp((int)pp.GetSex(), 0, 2);
            prof.FRare = (byte)((pp.IsRare() ? 1 : 0) | (global::PcPlatform.PcAlphas.Shown(pp) ? 2 : 0));
            prof.FRnd = pp.GetMonsNo() == global::Pml.MonsNo.PATTIIRU ? pp.GetPersonalRnd() : 0u;
        }

        static byte MyParts()
        {
            MpWorld.Part p = 0;
            if (global::FlagWork.GetSysFlag(global::Dpr.EvScript.EvWork.SYSFLAG_INDEX.SYS_GET_CAP)) p |= MpWorld.Part.Cap;
            if (global::FlagWork.GetFlag(global::Dpr.EvScript.EvWork.FLAG_INDEX.FE_SHOES_GET)) p |= MpWorld.Part.Shoes;
            if (global::FlagWork.GetFlag(global::Dpr.EvScript.EvWork.FLAG_INDEX.FE_POKETCH_GET)) p |= MpWorld.Part.Watch;
            return (byte)p;
        }

        void Manage()
        {
            bool field = InField;
            ushort area = field ? MpWorld.AreaOf((ushort)PlayerWork.zoneID) : MpWorld.AwayArea;
            if (area != localArea) { DespawnAll(); localArea = area; }
            if (!field) return;
            float now = Time.realtimeSinceStartup;
            MpDoors.Show(area, now, StaleAfter);
            var gone = new List<byte>();
            foreach (var a in avatars.Keys) if (!MpWorld.Peers.ContainsKey(a)) gone.Add(a);
            foreach (var id in gone) Despawn(id);
            foreach (var kv in MpWorld.Peers)
            {
                var p = kv.Value;
                bool wanted = p.HasProfile && p.HasState && !p.Last.Is(MpWorld.Flag.Away) && now - p.LastAt < StaleAfter
                              && MpWorld.AreaOf(p.Last.Zone) == area;
                avatars.TryGetValue(kv.Key, out var av);
                if (!wanted) { if (av != null) Despawn(kv.Key); continue; }
                if (av != null && av.Gen != p.ProfileGen) { Despawn(kv.Key); av = null; }
                if (av == null) Spawn(kv.Key, p);
                else if (av.Go != null) Follower(av, p);
            }
        }

        // ------------------------------------------------------------------ spawn / despawn

        void Spawn(byte id, MpWorld.Peer p)
        {
            string character = MpWardrobe.At(p.Profile.Look);
            string bundle = MpWardrobe.FieldBundle(character);
            var pack = bundle == null ? PcPlatform.PcCharacters.FindPackChar(character) : null;
            if (bundle == null && pack == null)
            {
                bundle = MpWardrobe.DefaultBundle(true);
                Log((MpWorld.NameOf(id) ?? "a player") + "'s character " + character + " cannot be loaded here - the default outfit stands in");
            }
            if (bundle == null && pack == null) return;
            var av = new Avatar { Id = id, Gen = p.ProfileGen, Loading = true, LoadToken = ++tokens, Character = character };
            avatars[id] = av;
            int token = av.LoadToken;
            byte color = p.Profile.Color, bike = p.Profile.BikeColor, parts = p.Profile.Parts;
            string name = MpWorld.NameOf(id) ?? "Player";
            if (pack != null)
            {
                // a character pack's character this game has in none of its slots: its converted model read from its file (as the
                // start menu's preview reads it - PcCharacterPreview), the shared protagonist bundles it needs being open in the field
                SmartPoint.AssetAssistant.Sequencer.Start(MpLooks.LoadPack(pack, prefab => Build(id, token, prefab, color, bike, parts, name, character)));
                return;
            }
            string modelName = bundle.Substring(bundle.LastIndexOf('/') + 1);
            SmartPoint.AssetAssistant.Sequencer.Start(Dpr.SubContents.Utils.LoadAsset(bundle, asset =>
            {
                // (called once per object of the bundle - textures, materials, ...: only the prefab named as the bundle is the
                // model, as UgOpcManager.CreateCharacter checks; once built, later calls change nothing)
                var prefab = asset as GameObject;
                if (prefab == null || prefab.name != modelName) return;
                Build(id, token, prefab, color, bike, parts, name, bundle);
            }, false, false, 0));
        }

        void Build(byte id, int token, GameObject prefab, byte color, byte bike, byte parts, string name, string what)
        {
            {
                if (!avatars.TryGetValue(id, out var cur) || cur.LoadToken != token || !cur.Loading) return;     // (despawned / respawned / built)
                cur.Loading = false;
                if (prefab == null) { avatars.Remove(id); return; }
                string bundle = what;
                if (!MpWorld.Peers.TryGetValue(id, out var peer) || !peer.HasState || !InField) { avatars.Remove(id); return; }
                var go = Instantiate(prefab);
                go.name = "MpWorld " + name;
                go.SetActive(true);
                var entity = go.GetComponent<BaseEntity>();
                if (entity == null) { Destroy(go); avatars.Remove(id); Log("the model of " + bundle + " has no entity"); return; }
                entity.Unregister();                                 // (never the active player; out of NPC / event scans)
                if (entity is FieldObjectEntity fo) fo.IsIgnorePlayerCollision = true;
                if (go.TryGetComponent<ColorVariation>(out var cv)) cv.ColorIndex = color;
                var player = entity as FieldPlayerEntity;
                if (player != null)
                {
                    player.bicycleColorIndex = Mathf.Clamp(bike, 0, Mathf.Max(0, player.PcBicycleColorCount - 1));
                    // (as WorkApplyVisibility does for this game's own player, from the sender's story flags)
                    player.hatVariation = (parts & (byte)MpWorld.Part.Cap) != 0 ? 0 : 1;
                    player.shoesVariation = (parts & (byte)MpWorld.Part.Shoes) != 0 ? 0 : 1;
                    player.watchVisibility = (parts & (byte)MpWorld.Part.Watch) != 0;
                }
                entity.SetPositionDirect(peer.Last.Pos);
                entity.SetYawAngleDirect(peer.Last.Yaw);
                cur.Go = go; cur.Entity = entity; cur.Player = player; cur.Anim = entity.GetAnimationPlayer();
                Log(name + " appears (" + cur.Character + ")");
            }
        }

        void Despawn(byte id)
        {
            if (!avatars.TryGetValue(id, out var av)) return;
            avatars.Remove(id);
            if (av.Go != null) Destroy(av.Go);
            DropFollower(av);
        }

        void DespawnAll()
        {
            foreach (var av in avatars.Values) { if (av.Go != null) Destroy(av.Go); DropFollower(av); }
            avatars.Clear();
            MpDoors.Drop();
            // (their Pokemon's bundles go with them: nothing of this group is shown any more)
            if (followerAssets.Count > 0)
            {
                followerAssets.Clear();
                try { FieldManager.abUnloader?.Unload(FollowerGroup); } catch (Exception e) { Log("unload: " + e.GetType().Name); }
            }
        }

        // ------------------------------------------------------------------ the players' walking Pokemon

        void Follower(Avatar av, MpWorld.Peer p)
        {
            var f = p.Profile;
            // (the personality value only shapes Spinda's spots: for any other Pokemon it is not part of the look, so a changed
            // value there does not replace the follower)
            uint rnd = (global::Pml.MonsNo)f.FMons == global::Pml.MonsNo.PATTIIRU ? f.FRnd : 0u;
            string key = f.FMons == 0 ? null : f.FMons + "/" + f.FForm + "/" + f.FSex + "/" + f.FRare + "/" + rnd;
            if (key == av.FKey) return;
            DropFollower(av);
            av.FKey = key;
            if (key == null) return;
            var catalog = GameData.DataManager.GetPokemonCatalog((global::Pml.MonsNo)f.FMons, f.FForm, (global::Pml.Sex)f.FSex, f.FShiny, false);
            // (a species this player's import lacks can still have a row, a stand-in's)
            if (!global::Pml.Personal.PersonalSystem.CheckPokeExist((global::Pml.MonsNo)f.FMons, f.FForm) || global::NatDex.Missing.Is(f.FMons, f.FForm)) catalog = null;
            if (catalog == null) { Log((MpWorld.NameOf(av.Id) ?? "a player") + "'s Pokemon " + f.FMons + " form " + f.FForm + " has no model here - not shown"); return; }
            int token = ++tokens;
            av.FToken = token;
            SmartPoint.AssetAssistant.Sequencer.Start(LoadFollower(av, f, catalog, token));
        }

        System.Collections.IEnumerator LoadFollower(Avatar av, MpWorld.Profile f, XLSXContent.PokemonInfo.SheetCatalog catalog, int token)
        {
            yield return Dpr.FureaiHiroba.FureaiDataManager.LoadPokeAsset((global::Pml.MonsNo)f.FMons, followerAssets, f.FForm, (global::Pml.Sex)f.FSex, f.FShiny, FollowerGroup);
            // (another avatar may be loading the same bundle: its entry is null until that load lands)
            for (int wait = 0; wait < 600 && followerAssets.TryGetValue(catalog.UniqueID, out var pending) && pending == null; wait++) yield return null;
            if (av.FToken != token || av.Go == null || !avatars.ContainsValue(av)) yield break;
            if (!followerAssets.TryGetValue(catalog.UniqueID, out var asset) || !(asset is GameObject prefab)) { Log("no model for Pokemon " + f.FMons); yield break; }
            try
            {
                var go = Instantiate(prefab);
                go.name = "MpWorld " + (MpWorld.NameOf(av.Id) ?? "Player") + "'s Pokemon";
                go.SetActive(true);
                var patcheel = go.GetComponent<Dpr.PatcheelPattern>();
                if (patcheel != null) patcheel.SetPattern(f.FRnd);
                go.transform.localScale = Vector3.one * catalog.FieldWalkingScale;
                if (f.FAlpha) global::PcPlatform.PcAlphas.OthersFollower(go, f.FMons, f.FForm);
                var entity = go.GetComponent<BaseEntity>();
                if (entity == null) { Destroy(go); yield break; }
                entity.Unregister();                                 // (out of the NPC / event scans; never talked to)
                if (entity is FieldObjectEntity fo) fo.IsIgnorePlayerCollision = true;
                if (MpWorld.Peers.TryGetValue(av.Id, out var peer) && peer.HasState) { entity.SetPositionDirect(peer.Last.FPos); entity.SetYawAngleDirect(peer.Last.FYaw); }
                if (global::ZukanFormEx.Active)
                    global::PcPlatform.PcBattleModel.AttachField(go, f.FMons, f.FForm, f.FShiny, f.FFemale);
                av.FGo = go; av.FEntity = entity; av.FAnim = entity.GetAnimationPlayer();
                av.FMons = f.FMons; av.FForm = f.FForm; av.FFemale = f.FFemale; av.FLifeOf = -1;
                Log((MpWorld.NameOf(av.Id) ?? "a player") + "'s Pokemon appears (" + f.FMons + ")");
            }
            catch (Exception e) { Log("follower: " + e.GetType().Name + " " + e.Message); }
        }

        static void DropFollower(Avatar av)
        {
            av.FToken = -1;
            if (av.FGo != null) Destroy(av.FGo);
            av.FGo = null; av.FEntity = null; av.FAnim = null; av.FKey = null; av.FLife = null; av.FLifeOf = -1;
        }

        // ------------------------------------------------------------------ movement (after the entities' own update)

        void LateTick(float deltaTime)
        {
            if (avatars.Count == 0) return;
            double nowMs = Time.realtimeSinceStartupAsDouble * 1000.0;
            foreach (var av in avatars.Values)
            {
                if (av.Go == null || av.Entity == null || !MpWorld.Peers.TryGetValue(av.Id, out var p)) continue;
                try { Move(av, p, nowMs); } catch (Exception e) { Log("move: " + e.GetType().Name + " " + e.Message); }
            }
        }

        static void Move(Avatar av, MpWorld.Peer p, double nowMs)
        {
            var buf = p.Samples;
            if (buf.Count == 0) return;
            // the sender's clock -> ours: offset = now - its time; the smallest seen wins (the least delayed sample), a drift of
            // more than 2 s resets it, else it creeps up slowly (the sender's clock running a little slower)
            double o = nowMs - buf[buf.Count - 1].Ms;
            if (!av.HasOffset || o < av.Offset || Math.Abs(o - av.Offset) > 2000.0) { av.Offset = o; av.HasOffset = true; }
            else av.Offset += Math.Min(2.0, o - av.Offset);
            double rt = nowMs - av.Offset - Delay * 1000.0;
            while (buf.Count >= 2 && buf[1].Ms <= rt) buf.RemoveAt(0);
            var a = buf[0];
            var b = buf.Count >= 2 ? buf[1] : a;
            Vector3 pos; float yaw;
            if ((b.Pos - a.Pos).sqrMagnitude >= SnapSqr || buf.Count < 2)
            {
                pos = a.Pos; yaw = a.Yaw;
            }
            else
            {
                double span = Math.Max(1e-4, (double)unchecked(b.Ms - a.Ms));
                float t = Mathf.Clamp01((float)((rt - a.Ms) / span));
                pos = Vector3.Lerp(a.Pos, b.Pos, t);
                yaw = Mathf.LerpAngle(a.Yaw, b.Yaw, t);
            }
            av.Entity.worldPosition = pos;
            av.Entity.yawAngle = yaw;
            if (av.Anim != null && av.Anim.clips != null && a.Anim < av.Anim.clips.Length && av.Anim.currentIndex != a.Anim)
                av.Anim.Play(a.Anim, 0.15f);
            if (av.Player != null && av.Form != a.Form) { av.Form = a.Form; av.Player.PcRemoteForm(a.Form); }
            // the walking Pokemon: shown while the sender's is out, moved on the same samples
            if (av.FGo != null && av.FEntity != null)
            {
                bool shown = (a.FFlags & 1) != 0;
                if (av.FGo.activeSelf != shown) av.FGo.SetActive(shown);
                if (shown)
                {
                    Vector3 fpos; float fyaw;
                    if ((b.FFlags & 1) == 0 || (b.FPos - a.FPos).sqrMagnitude >= SnapSqr || buf.Count < 2) { fpos = a.FPos; fyaw = a.FYaw; }
                    else
                    {
                        double span = Math.Max(1e-4, (double)unchecked(b.Ms - a.Ms));
                        float t = Mathf.Clamp01((float)((rt - a.Ms) / span));
                        fpos = Vector3.Lerp(a.FPos, b.FPos, t);
                        fyaw = Mathf.LerpAngle(a.FYaw, b.FYaw, t);
                    }
                    av.FEntity.worldPosition = fpos;
                    av.FEntity.yawAngle = fyaw;
                    if (av.FAnim != null && av.FAnim.clips != null && a.FAnim < av.FAnim.clips.Length && av.FAnim.currentIndex != a.FAnim)
                        av.FAnim.Play(a.FAnim, 0.15f);
                    if (av.FLifeOf != PcPlatform.PcLivelyField.Switched)
                    {
                        // (new here, or the option was switched: its own pose back at once, then what the option says now)
                        av.FLifeOf = PcPlatform.PcLivelyField.Switched;
                        av.FLife?.Remove();
                        av.FLife = PcPlatform.PcLivelyField.Peer(av.FGo, av.FEntity, av.FMons, av.FForm, av.FFemale);
                    }
                    PcPlatform.PcLivelyField.TickPeer(av.FLife, a.FAnim);
                }
            }
        }
    }
}
#endif
