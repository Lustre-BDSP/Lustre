#if !SWITCH
// National Dex: behind a distortion rift - a visit to the Distortion Room (D10R0902) and the Pokemon that waits there.
//
// The room is the game's own. A visit is a state of ours, kept in memory only: the player's place in front of the tear, the flags the room's
// scripts write as it loads (put back at once), its own objects hidden while the visit lasts.
// A SAVE IS NEVER INSIDE: while a visit lasts, whatever is written to the save has the player in front of the tear and the flags as they
// were (Saving / Saved around the one place that turns the save into bytes), so it loads outside - in any build, with or without rifts.
// Every way out of the room ends the visit: the tear, the room's door (sent to the tear's place), a whiteout.
using System;
using System.Collections;
using System.Collections.Generic;
using Dpr.EvScript;
using PcPlatform;
using Pml;
using Pml.PokePara;
using UnityEngine;

namespace NatDex
{
    public static class RiftRoom
    {
        internal const ZoneID Room = ZoneID.D10R0902;
        // (cells of the room: where the player comes in, looking north; the Pokemon, a small one where the pedestal was: nobody can step there;
        // the tear back)
        internal static Vector2Int Entry = new Vector2Int(16, 19), Stand = new Vector2Int(16, 12), StandSmall = new Vector2Int(16, 13), Back = new Vector2Int(17, 21);
        const float North = 180f;

        // What the room's scripts write as it loads, and the one that would play its first-visit camera.
        static readonly int[] Flags = { 1301, 1327, 1661, 1663, 1691, 1692 }, SystemFlags = { 773, 910 }, Works = { 234, 235, 236, 237, 238, 239, 246 };
        const int Reversed = 773;           // the camera stands on its head (the room's own view in Luminescent)
        const int SeenRoom = 1692, StoryDone = 1301;

        enum Step { None, Going, Inside, Leaving }
        static Step step;
        static Rift rift;
        static bool met, ended, won;        // its encounter has begun; is over; caught or beaten
        static RaidPlan raid;               // the encounter is a raid (RaidTear); null: the player alone
        static bool lostRaid;               // ... and its turns ran out: the rift pushes everybody out, the tear stays
        static bool loaded;                 // the room has loaded (again, after a battle): its scripts have run
        static (ZoneID zone, Vector2Int grid, float height, float yaw) outside;
        static bool[] flags, systemFlags;
        static int[] works;

        static PokemonParam waiting;
        static GameObject model;
        static RiftTear tear;
        static AssetRequest request;
        static int loading;                 // 0 not yet, 1 on its way, 2 done
        static bool had;

        sealed class AssetRequest { public string Bundle; public UnityEngine.Object Asset; public bool Done; }

        public static bool Visiting { get { return step != Step.None; } }
        internal static Rift Now { get { return rift; } }
        internal static bool Ready { get { return step == Step.Inside && model != null; } }
        internal static bool Over { get { return ended; } }

        /// <summary>Does this belong to somebody who goes through the tear, so that it is not outside any more? The player and the partner that walks
        /// along. Everybody else near the tear stays in the picture of the place outside: people, Pokemon that wander about, other
        /// players with their partners who did not come. (A raid: all who joined, and their partners.)</summary>
        internal static bool IsInside(Transform part)
        {
            var player = EntityManager.activeFieldPlayer;
            var partner = Partner;
            return player != null && part.IsChildOf(player.transform) || partner != null && part.IsChildOf(partner.transform);
        }

        /// <summary>The Pokemon that walks with the player, or null. (EntityManager.activeFieldPartner is never set by the game.)</summary>
        internal static FieldObjectEntity Partner
        {
            get
            {
                var controller = FieldManager.fwMng?.GetPartnerPokeController();
                return controller != null && controller.model != null && !controller.model.isDestroyed ? controller.model.entity : null;
            }
        }

        // It comes along. The game's map table lets no partner into this room; for the length of a visit it does, in memory
        // only. Everything that ends a visit ends this too (Forget).
        static bool letIn;
        static void LetPartnerIn(bool visit)
        {
            if (letIn == visit) return;
            var room = GameManager.mapInfo[(int)Room];
            if (visit && room.TureAruki) return;
            room.TureAruki = letIn = visit;
        }
        internal static bool PartnerAllowed { get { return GameManager.mapInfo[(int)Room].TureAruki; } }

        // ---- in

        internal static void Enter(Rift into, RaidPlan asRaid = null)
        {
            var player = EntityManager.activeFieldPlayer;
            rift = into;
            raid = asRaid;
            met = ended = won = lostRaid = false;
            // (in front of the tear, not in it: the cells around a place are free)
            var before = player.gridPosition;
            if (before == new Vector2Int(into.X, into.Y)) before.y++;
            outside = (PlayerWork.zoneID, before, player.Height, before == player.gridPosition ? player.yawAngle : North);
            Keep();
            // (its first-visit camera stays away, and what stands there after the story)
            PlayerWork.SetBool((EvWork.FLAG_INDEX)SeenRoom, true);
            step = Step.Going;
            LetPartnerIn(true);
            wide = RiftFloor.Ready;
            Go(Room, wide ? RiftFloor.Edge : Entry, 2f, North);
            // (its model takes up to half a second to put together: while the screen is still black)
            Clear();
            loading = 1;
            SmartPoint.AssetAssistant.Sequencer.Start(Load());
            PcTest.Probe("rift_entered");
            PcConfig.Log("RIFT: into the room for " + into.Species + "/" + into.Form);
        }

        // As after a battle: the player stands where the save says.
        static void Go(ZoneID zone, Vector2Int grid, float height, float yaw)
        {
            PlayerWork.SetPlayerGrid(grid);
            PlayerWork.SetPlayerHeight(height);
            PlayerWork.SetPlayerRotation(yaw);
            PlayerWork.SetTransitionZone(zone, -1);
        }

        static void Keep()
        {
            flags = Array.ConvertAll(Flags, f => PlayerWork.GetBool((EvWork.FLAG_INDEX)f));
            systemFlags = Array.ConvertAll(SystemFlags, f => PlayerWork.GetSytemFlag((EvWork.SYSFLAG_INDEX)f));
            works = Array.ConvertAll(Works, w => PlayerWork.GetInt((EvWork.WORK_INDEX)w));
        }

        static void PutBack()
        {
            if (flags == null) return;
            for (int i = 0; i < Flags.Length; i++) PlayerWork.SetBool((EvWork.FLAG_INDEX)Flags[i], flags[i]);
            for (int i = 0; i < SystemFlags.Length; i++) PlayerWork.SetSytemFlag((EvWork.SYSFLAG_INDEX)SystemFlags[i], systemFlags[i]);
            for (int i = 0; i < Works.Length; i++) PlayerWork.SetInt((EvWork.WORK_INDEX)Works[i], works[i]);
        }

        // ---- every frame of the field

        internal static void Watch()
        {
            if (step == Step.None || FieldConnector.IsSetupOperationRunning) return;
            var to = PlayerWork.transitionZoneID;
            if (to != ZoneID.UNKNOWN)
            {
                // The room's own door leads to where the player came from.
                if (step == Step.Inside && to != outside.zone && PlayerWork.Warp == PlayerWork.WarpType.None && !PlayerWork.IsZenmetuFlag) Out();
                return;
            }
            if (PlayerWork.isBattling || PlayerWork.isEncount) return;
            if (PlayerWork.zoneID == Room) { HideStatue(); if (wide) Wide(); }
            if (step == Step.Going || step == Step.Inside && PlayerWork.zoneID == Room) return;       // (Tick: the scripts of the room are through then)
            // Outside again, whichever way.
            if (PlayerWork.zoneID == Room) return;
            PutBack();
            var left = rift;
            bool over = ended && !lostRaid && !RiftRules.Stays(rift), here = step == Step.Leaving, pushed = lostRaid;
            Forget();
            if (pushed)
            {
                if (Rifts.TearOf(left) == null && ++waited < 60) { rift = left; step = Step.Leaving; ended = lostRaid = true; return; }      // (the same)
                waited = 0;
                Rifts.Run(PushedOut());
            }
            if (!over) return;
            // A strong Pokemon's tear closes by itself after its one encounter.
            if (here && Rifts.TearOf(left) != null) Rifts.Run(Rifts.Gone(left));
            else if (here && ++waited < 60) { rift = left; step = Step.Leaving; ended = true; return; }        // (the tear is on its way)
            else Rifts.Lose(left);
            waited = 0;
        }
        static int waited;
        // (the press that closes the message must not speak to the tear in front of the player)
        static IEnumerator PushedOut()
        {
            yield return Rifts.Say(RaidText.Word(RaidWords.PushedOut));
            yield return new WaitForSeconds(.3f);
        }

        /// <summary>The field is idle; true = it was for us.</summary>
        internal static bool Tick()
        {
            if (step == Step.Going && PlayerWork.zoneID == Room) Arrived();
            if (step != Step.Inside) return false;
            if (loaded || Changed()) { loaded = false; Settle(); }
            if (wide && !RiftFloor.Built) return false;
            if (lostRaid) { Out(); return true; }
            if (loading == 2 && had && model == null) { had = false; loading = 0; }      // (gone with the scene: a link battle, an evolution)
            if (ended && won) { won = false; var owed = Rifts.Owed(rift); if (owed.Length > 0) { Rifts.Run(Rifts.GiveItems(rift, owed)); return true; } }
            if (model == null && !ended && loading == 0) { loading = 1; SmartPoint.AssetAssistant.Sequencer.Start(Load()); }
            var back = wide ? RiftFloor.Tear : Back;
            if (tear == null && Rifts.Ground(back.x, back.y, out var at)) { tear = RiftTear.Make(at, true, rift.Zone * 31 + rift.X * 7 + rift.Y); Block(at); }
            var player = EntityManager.activeFieldPlayer;
            if (wide && model != null && framed > 0f && Time.unscaledTime > framed) { framed = 0f; RiftFloor.Fit(Big(model)); }
            if (model != null && !ended && !met)       // (met: the battle is starting, the field still counts as idle)
            {
                float body = Mathf.Clamp(size, .4f, 4f);
                Vector3 d = model.transform.position - player.worldPosition; d.y = 0f;
                bool touch = d.magnitude < body + 1.5f;       // (many reach out in front of themselves)
                bool others = raid?.Fight != null && Udpr.Multiplayer.MpTeam.Current == raid.Fight;       // (they are waiting: at once)
                if (touch || others || Dpr.SubContents.Utils.PushA && Rifts.InFront(player, model.transform.position, body + 2f)) { Rifts.Run(Meet()); return true; }
            }
            if (tear != null && Dpr.SubContents.Utils.PushA && Rifts.InFront(player, tear.Ground)) { Rifts.Run(AskBack()); return true; }
            return false;
        }

        internal static bool AtTear(FieldPlayerEntity player, out Vector3 at)
        {
            at = tear != null ? tear.Ground : default;
            return tear != null && Rifts.InFront(player, at);
        }

        // Nobody stands in the tear, the partner neither.
        static GameObject post;
        static void Block(Vector3 at)
        {
            if (post != null) UnityEngine.Object.Destroy(post);
            post = new GameObject("RiftTearPost") { layer = Layer.ObstacleLayer };
            post.transform.position = at + Vector3.up;
            post.AddComponent<BoxCollider>().size = new Vector3(.5f, 2f, .5f);
        }

        static void Arrived()
        {
            step = Step.Inside;
            loaded = true;
        }

        // The room's scripts ran again: it loaded once more.
        static bool Changed()
        {
            for (int i = 0; i < Flags.Length; i++) if (PlayerWork.GetBool((EvWork.FLAG_INDEX)Flags[i]) != flags[i]) return true;
            return PlayerWork.GetSytemFlag((EvWork.SYSFLAG_INDEX)Reversed) != RiftTable.UpsideDown;
        }

        static void Settle()
        {
            PutBack();
            PlayerWork.SetSytemFlag((EvWork.SYSFLAG_INDEX)Reversed, RiftTable.UpsideDown);
            HideOwn();
        }

        // (RiftFloor and RiftSky, in the first frames of the room, still dark; the Pokemon and the tear come when its scripts are through)
        static bool wide;                   // this visit is on the wide ground
        static float framed;                // when the Pokemon's size can be measured (its first frames have no bones yet)
        static void Wide()
        {
            if (!RiftFloor.Built)
            {
                HideParts();
                RiftFloor.Build(Room);
                RiftSky.Show(RiftFloor.Centre, RiftFloor.Radius);
            }
            RiftFloor.Frame();
        }

        // The room's own things: nothing of the story can be touched or seen during a visit - its people and objects, the hanging stone Giratina
        // with the disc and the rock it hangs from, the pedestal in the middle. Whole objects are switched off, with
        // their colliders and shadows. The map is new each time the room loads, so Luminescent's own scenes have all of it.
        static readonly string[] Hidden = { "P_D_056_Pedestal_01", "P_D_056_Stage_01", "P_D_064_FloorCliff_02" };

        // The statue is a Pokemon the scripts put there: its model comes later than the rest of the room, and again after a battle.
        const string Statue = "D10R0902_DOUZOU";
        static float nextStatue;
        static void HideStatue()
        {
            if (Time.unscaledTime < nextStatue) return;
            var statue = GameObject.Find(Statue);
            nextStatue = Time.unscaledTime + (statue == null ? .25f : 0f);
            if (statue == null) return;
            statue.SetActive(false);
            PcConfig.Log("RIFT: hidden " + Statue);
        }

        /// <summary>Does this belong to the room? Its map and its people and objects bear its name, and go with it. Only such things are changed for
        /// a visit: what the game keeps from zone to zone is not ours to switch off (ev_dummy, which carries the camera of events).</summary>
        internal static bool OfRoom(Transform part)
        {
            for (; part != null; part = part.parent) if (part.name.StartsWith("D10R0", StringComparison.Ordinal)) return true;
            return false;
        }

        static void HideOwn()
        {
            var gone = new List<string>();
            foreach (var entity in EntityManager.fieldObjects)
            {
                if (entity == null || !entity.gameObject.activeSelf || !OfRoom(entity.transform)) continue;
                gone.Add(entity.name);
                entity.gameObject.SetActive(false);
            }
            if (gone.Count > 0) PcConfig.Log("RIFT: hidden " + string.Join(", ", gone));
            HideParts();
        }

        static void HideParts()
        {
            foreach (var r in UnityEngine.Object.FindObjectsByType<MeshRenderer>())
            {
                if (Array.IndexOf(Hidden, r.name) < 0 || !OfRoom(r.transform)) continue;
                PcConfig.Log("RIFT: hidden " + r.name);
                r.gameObject.SetActive(false);
            }
        }

        static IEnumerator AskBack()
        {
            var chosen = new int[1];
            yield return Rifts.Ask(Rifts.Word(RiftTable.GoBack), new[] { RiftTable.Yes, RiftTable.No }, chosen);
            if (chosen[0] == 0) Out();
        }

        static void Out()
        {
            step = Step.Leaving;
            PutBack();
            Go(outside.zone, outside.grid, outside.height, outside.yaw);
        }

        /// <summary>The visit is over, or another save was loaded.</summary>
        internal static void Forget()
        {
            step = Step.None;
            rift = null;
            Udpr.Multiplayer.MpRaidLobby.Left(raid?.Fight);
            raid = null;
            met = ended = won = lostRaid = false;
            waiting = null;
            flags = null;
            LetPartnerIn(false);
            Clear();
            wide = false;
            RiftFloor.Clear();
            RiftSky.Clear();
        }

        static void Clear()
        {
            loading = 0;
            had = false;
            if (model != null) UnityEngine.Object.Destroy(model);
            model = null;
            if (tear != null) UnityEngine.Object.Destroy(tear.gameObject);
            tear = null;
            if (post != null) UnityEngine.Object.Destroy(post);
            post = null;
            if (request != null) { SmartPoint.AssetAssistant.AssetManager.UnloadAssetBundle(request.Bundle); request = null; }
        }

        // ---- the Pokemon

        static float size;

        /// <summary>A new one for every encounter: its shininess is rolled each time, with Luminescent's odds and the Shiny Charm.</summary>
        static PokemonParam Roll()
        {
            int level = raid?.Rules.Level ?? RiftRules.Level(rift), ivs = Math.Max(rift.IVs, raid?.Rules.PerfectIvs ?? 0);
            var party = global::Dpr.EncountTools.CreateSimpleParty((MonsNo)rift.Species, level, form0: (ushort)rift.Form, talentVNum: (byte)ivs);
            var p = party.GetMemberPointer(0);
            if (p.GetFormNo() != rift.Form) p.ChangeFormNo((ushort)rift.Form, null);
            p.RecoverAll();
            return p;
        }

        static IEnumerator Load()
        {
            waiting ??= Roll();
            var catalog = global::Dpr.SubContents.Utils.GetPokemonCatalog(waiting);
            if (catalog == null) { PcConfig.Log("RIFT: no model for " + rift.Species); loading = 2; yield break; }
            var wanted = new AssetRequest { Bundle = global::Dpr.SubContents.Utils.GetPokemonAssetbundleName(catalog.AssetBundleName) };
            request = wanted;
            var ask = SmartPoint.AssetAssistant.AssetManager.AppendAssetBundleRequest(wanted.Bundle, true, null, null);
            SmartPoint.AssetAssistant.AssetManager.DispatchRequests(null);
            while (ask.assetBundleRequest != null && ask.assetBundleRequest.status < SmartPoint.AssetAssistant.RequestStatus.Complete) yield return null;
            while (request == wanted && step == Step.Going && (PlayerWork.zoneID != Room || PlayerWork.transitionZoneID != ZoneID.UNKNOWN || FieldConnector.IsSetupOperationRunning
                || EntityManager.activeFieldPlayer == null || wide && !RiftFloor.Built)) yield return null;
            if (request != wanted || step != Step.Going && step != Step.Inside || PlayerWork.zoneID != Room) yield break;      // (the player has left)
            Physics.SyncTransforms();
            var assets = ask.assetBundleRequest?.cache?.loadedAssets;
            GameObject prefab = null;
            if (assets != null) foreach (var a in assets) if (a is GameObject g) { prefab = g; break; }
            if (prefab == null || !Rifts.Ground(wide ? RiftFloor.Middle.x : Stand.x, wide ? RiftFloor.Middle.y : Stand.y, out var at)) { PcConfig.Log("RIFT: " + wanted.Bundle + " did not load"); loading = 2; yield break; }
            size = catalog.BodySize;
            if (size < 1f && !wide) at.z = StandSmall.y;
            if (size < .6f && wide) { at.x = -RiftFloor.Near.x; at.z = RiftFloor.Near.y; }        // (a tiny one waits near the edge, beside the player's way)
            var go = UnityEngine.Object.Instantiate(prefab);
            go.name = "RiftPokemon";
            go.SetActive(true);
            go.transform.localScale = Vector3.one * (catalog.FieldWalkingScale > 0f ? catalog.FieldWalkingScale : 1f);
            var entity = go.GetComponent<BaseEntity>();
            if (entity != null)
            {
                entity.Unregister();                                 // (out of the game's scans of people and objects)
                if (entity is FieldObjectEntity o) o.IsIgnorePlayerCollision = true;
                entity.SetPositionDirect(at);
            }
            var player = EntityManager.activeFieldPlayer;
            go.transform.rotation = Quaternion.LookRotation(new Vector3(player.worldPosition.x - at.x, 0f, player.worldPosition.z - at.z));
            PcConfig.Log("RIFT: at " + at + " facing " + go.transform.forward + ", the player at " + player.worldPosition + " facing " + player.transform.forward);
            var pattern = go.GetComponent<global::Dpr.PatcheelPattern>();
            if (pattern != null) pattern.SetPattern(waiting.GetPersonalRnd());
            PcBattleModel.AttachField(go, rift.Species, rift.Form, waiting.IsRare(), waiting.GetSex() == global::Pml.Sex.FEMALE);
            entity?.GetAnimationPlayer()?.Play(0, 0f, 0f);
            model = go;
            had = true;
            framed = Time.unscaledTime + .25f;
            loading = 2;
            PcTest.Probe("rift_pokemon");
            PcConfig.Log("RIFT: " + rift.Species + "/" + rift.Form + " Lv " + waiting.GetLevel() + (waiting.IsRare() ? " (shiny)" : "") + " waits, body " + size.ToString("F2"));
        }

        static float Big(GameObject go)
        {
            Bounds all = new Bounds(go.transform.position, Vector3.zero);
            foreach (var r in go.GetComponentsInChildren<Renderer>()) if (r.enabled && !(r is ParticleSystemRenderer)) all.Encapsulate(r.bounds);
            return Mathf.Max(all.max.y - go.transform.position.y, .7f * Mathf.Max(all.size.x, all.size.z));
        }

        // Its cry, then an ordinary wild battle, or the raid.
        static IEnumerator Meet()
        {
            met = true;
            var player = EntityManager.activeFieldPlayer;
            Vector3 d = model.transform.position - player.worldPosition;
            player.SetYawAngleDirect(Mathf.Atan2(d.x, d.z) * Mathf.Rad2Deg);
            EvDataManager.Instanse.PlayVoice(rift.Species, rift.Form, 0);
            yield return new WaitForSeconds(1.2f);
            if (raid != null)
            {
                PcTest.Probe("rift_raid");
                if (raid.Fight != null)
                {
                    var began = new bool[1];
                    yield return Udpr.Multiplayer.MpRaidLobby.Together(raid, waiting, began);
                    if (began[0]) yield break;
                }
                if (!RaidBattle.Start(waiting, raid.Difficulty, raid.Own())) { ended = lostRaid = true; met = false; }
                yield break;
            }
            var result = new global::Dpr.Field.EncountResult { Type = global::Dpr.Field.EncountResult.BtlType.Single };
            result.Enemy[0] = (MonsNo)rift.Species;
            result.Level[0] = (int)waiting.GetLevel();
            var party = new PokeParty();
            party.AddMember(waiting);
            PcTest.Probe("rift_battle");
            FieldManager.Instance.PcSymbolBattle(result, party, false);
        }

        /// <summary>A wild battle has ended (PcRoaming.NoteBattleResult).</summary>
        public static void Ended(global::Dpr.Battle.Logic.BtlResult result)
        {
            if (step != Step.Inside || !met) return;
            ended = loaded = true;
            met = false;
            won = result == global::Dpr.Battle.Logic.BtlResult.BTL_RESULT_WIN || result == global::Dpr.Battle.Logic.BtlResult.BTL_RESULT_CAPTURE;
            lostRaid = raid != null && !won;
            Clear();
            PcConfig.Log("RIFT: the encounter is over: " + result);
        }

        // ---- the save (PlayerWork.CustomSaveAsyncOperation)

        static (ZoneID zone, Vector2Int grid, float height, float yaw) inside;
        static bool[] flagsNow, systemFlagsNow;
        static int[] worksNow;

        /// <summary>Just before the save becomes bytes: the player in front of the tear, the flags as they were before the visit.</summary>
        public static void Saving()
        {
            inside.zone = ZoneID.UNKNOWN;
            if (step == Step.None || flags == null) return;
            inside = (PlayerWork.zoneID, PlayerWork.grid, PlayerWork.height, PlayerWork.rotation);
            var (f, s, w) = (flags, systemFlags, works);
            Keep();
            (flagsNow, systemFlagsNow, worksNow) = (flags, systemFlags, works);
            (flags, systemFlags, works) = (f, s, w);
            PutBack();
            Place(outside);
            PcTest.Probe("rift_saved_outside");
        }

        /// <summary>... and just after.</summary>
        public static void Saved()
        {
            if (inside.zone == ZoneID.UNKNOWN) return;
            Place(inside);
            inside.zone = ZoneID.UNKNOWN;
            var (f, s, w) = (flags, systemFlags, works);
            (flags, systemFlags, works) = (flagsNow, systemFlagsNow, worksNow);
            PutBack();
            (flags, systemFlags, works) = (f, s, w);
        }

        static void Place((ZoneID zone, Vector2Int grid, float height, float yaw) at)
        {
            PlayerWork.zoneID = at.zone;
            PlayerWork.SetPlayerGrid(at.grid);
            PlayerWork.SetPlayerHeight(at.height);
            PlayerWork.SetPlayerRotation(at.yaw);
        }
    }
}
#endif
