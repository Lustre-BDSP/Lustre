#if !SWITCH
// PC platform layer: the visible wild Pokemon in a multiplayer session (Udpr.Multiplayer.MpWild has the message and says how it works).
//
// This player's game moves its own as always (PcRoaming) and tells the others where they are. Those of the others are puppets here: the
// same model without a walker, played a little behind what their owner's game sends. One changes from the one to the other where it stands.
// Outside a session nothing here runs.
using System;
using System.Collections.Generic;
using Pml.PokePara;
using SmartPoint.AssetAssistant;
using Udpr.Multiplayer;
using UnityEngine;

namespace PcPlatform
{
    public partial class PcRoaming
    {
        const float ShowWithin = 36f;       // units: one nearer than this is put on the field; past FarDrop it is taken off again
        const float GrowFor = .5f;          // seconds: appearing and going in the picture
        const float AskFor = 3f, OfferFor = 5f, ListFor = 10f;
        const float SendEvery = .1f, SendStill = 1f;
        const float PeerGrace = 1.5f;       // another player is not noticed for so long after a menu, NoticeGrace after a battle
        const int MostOut = 24;

        /// <summary>The option "Visible at once" (in a session: the host's).</summary>
        internal static int AtOnce { get { return maxCount; } }

        bool sharing;                       // in a session, and in a place whose wild Pokemon everybody sees
        float sharingSince;
        MpWild.Shared asking;               // touched: the host has not answered yet
        float askedAt, nextMoves;
        readonly List<Symbol> leaving = new List<Symbol>();
        readonly List<MpWildWire.Move> sending = new List<MpWildWire.Move>();
        readonly Dictionary<byte, float> notBefore = new Dictionary<byte, float>();

        void OnEnable() { Sequencer.lateUpdate += PlayPuppets; }
        void OnDisable() { Sequencer.lateUpdate -= PlayPuppets; }

        static bool Known(Symbol s) { return !s.share.Dropped && MpWild.Known.TryGetValue(s.share.Id, out var now) && now == s.share; }

        // Where its wild Pokemon are everybody's: the field, but not a rift, the Underground or a room of its own.
        static ushort SharedArea(ZoneID zone)
        {
            if (!MpWild.On || Mode == 0 || (int)zone < 0 || ZoneWork.IsUnderGround(zone) || global::NatDex.RiftRoom.Visiting
                || UnionRoomManager.isInstantiated || ColiseumRoomManager.isInstantiated || UgNetworkManager.isInstantiated)
                return MpWorld.AwayArea;
            return MpWorld.AreaOf((ushort)zone);
        }

        /// <summary>Whether this player's game may roll another one now.</summary>
        bool MayRoll()
        {
            // (a host that does not answer: this player's own are better than none, and are offered once it does)
            return !TestNoRoll && (!sharing || MpWild.Listed || Time.unscaledTime - sharingSince > ListFor);
        }

        /// <summary>How many count for the option "Visible at once".</summary>
        int CountHere(FieldPlayerEntity player)
        {
            if (!sharing) return symbols.Count;
            int n = 0;
            foreach (var s in symbols) if (s.share == null) n++;
            foreach (var s in MpWild.Known.Values) if (!s.Dropped && Apart(s.Pos, player.worldPosition) < MpWildHost.NearReach) n++;
            return n;
        }

        static float Apart(Vector3 a, Vector3 b) { return Vector2.Distance(new Vector2(a.x, a.z), new Vector2(b.x, b.z)); }

        bool SharedRareNear()
        {
            var player = EntityManager.activeFieldPlayer;
            if (sharing && player != null)
                foreach (var s in MpWild.Known.Values)
                    if (!s.Dropped && s.Param != null && (PcAlphas.Shown(s.Param) || global::NatDex.TeraWild.Of(s.Param) >= 0) && Apart(s.Pos, player.worldPosition) < MpWildHost.AlphaReach) return true;
            return false;
        }

        void OfferUp(Symbol s)
        {
            if (!sharing || s.share != null || s.party == null || s.party.GetMemberCount() != 1) return;
            s.nonce = MpWild.Offer(s.param, s.pos, s.rot.eulerAngles.y, s.water, s.bold);
            s.offeredAt = Time.unscaledTime;
        }

        // ------------------------------------------------------------------ each frame in the field, before the rest

        void Share(FieldPlayerEntity player, bool covered)
        {
            ushort area = SharedArea(PlayerWork.zoneID);
            bool now = area != MpWorld.AwayArea;
            if (now != sharing) { sharing = now; sharingSince = Time.unscaledTime; }
            if (MpWild.On && area != MpWild.Area)
            {
                if (MpWild.Area != MpWorld.AwayArea) { DropAll(); ReleaseKept(); }
                MpWild.Stay(area);
                sharingSince = Time.unscaledTime;
            }
            Shrink();
            if (!sharing) return;
            if (MpWild.Now == null && battled == null && MpWild.Listed) Peers();

            for (int i = symbols.Count - 1; i >= 0; i--)
            {
                var s = symbols[i];
                if (s.nonce != 0 && Time.unscaledTime - s.offeredAt > OfferFor) { Refuse(s); continue; }
                if (s.share == null)
                {
                    // (rolled before the session, or while the host had not told what is here)
                    if (s.nonce == 0 && MpWild.Listed) OfferUp(s);
                    continue;
                }
                if (!Known(s)) { symbols.RemoveAt(i); Leave(s, covered); continue; }
                if (s.puppet == s.share.Mine) TurnInto(s, !s.share.Mine);
                var roam = RoamOf(s);
                if (roam != null) roam.frozen = s.still || !s.share.Free;
                if (s.puppet && Apart(s.share.Pos, player.worldPosition) > FarDrop) { Release(s); symbols.RemoveAt(i); }
            }
            Adopt(player);
            SendMoves();
        }

        // Those of the area that come near are put on the field; this player's own far away are given up.
        void Adopt(FieldPlayerEntity player)
        {
            foreach (var known in MpWild.Known.Values)
            {
                if (known.Dropped || Out(known) != null) continue;
                float d = Apart(known.Pos, player.worldPosition);
                if (known.Mine && known.Free && d > FarDrop) GiveUp(known);
                if (known.Param == null || d > ShowWithin || symbols.Count >= MostOut) continue;
                var s = new Symbol { share = known, param = known.Param, water = known.Water, bold = known.Bold, puppet = !known.Mine, inView = true };
                s.alpha = PcAlphas.Shown(s.param);
                s.tera = global::NatDex.TeraWild.Of(s.param);
                s.chases = s.bold || s.alpha;
                s.catalog = global::Dpr.SubContents.Utils.GetPokemonCatalog(s.param);
                if (s.catalog == null) { known.Param = null; if (known.Mine) MpWild.Give(known.Id); continue; }
                Stand(s);
                s.bundle = global::Dpr.SubContents.Utils.GetPokemonAssetbundleName(s.catalog.AssetBundleName);
                s.op = AssetManager.AppendAssetBundleRequest(s.bundle, true, null, null);
                AssetManager.DispatchRequests(null);
                symbols.Add(s);
                PcConfig.Log("ROAMING: shared " + s.param.GetMonsNo() + " Lv " + s.param.GetLevel() + " #" + known.Id + " of " + known.Owner);
            }
        }

        Symbol Out(MpWild.Shared known)
        {
            foreach (var s in symbols) if (s.share == known) return s;
            foreach (var s in kept) if (s.share == known) return s;
            return battled != null && battled.share == known ? battled : null;
        }

        /// <summary>Its place and its life so far, as the host knows them.</summary>
        static void Stand(Symbol s)
        {
            s.spawn = s.share.Home;
            s.pos = s.share.Pos;
            s.rot = Quaternion.Euler(0f, s.share.Yaw, 0f);
            s.age = Time.unscaledTime - s.share.Born;
            s.asleep = s.share.Asleep ? true : (bool?)null;
            s.saw = s.share.Noticed;
        }

        static void GiveUp(MpWild.Shared known)
        {
            if (Time.unscaledTime < known.GiveAfter) return;
            known.GiveAfter = Time.unscaledTime + OfferFor;
            MpWild.Give(known.Id);
        }

        // A puppet becomes this player's own to move, or the other way round, where it stands.
        void TurnInto(Symbol s, bool puppet)
        {
            bool there = s.go != null;
            if (there) Unplace(s);
            s.puppet = puppet;
            Stand(s);
            if (there) { s.settled = true; Place(s); }
        }

        /// <summary>One of the session's that has to go or changes hands instead of being just dropped (too old, too far). False: it is this
        /// player's alone.</summary>
        bool PassOn(Symbol s, bool old)
        {
            if (s.share == null) return false;
            if (!s.share.Free) return true;
            if (!old) { GiveUp(s.share); return true; }
            s.share.Dropped = true;
            MpWild.Gone(s.share.Id);
            return false;
        }

        // ------------------------------------------------------------------ what the others see

        void SendMoves()
        {
            if (Time.unscaledTime < nextMoves) return;
            nextMoves = Time.unscaledTime + SendEvery;
            sending.Clear();
            foreach (var s in symbols)
            {
                if (s.share == null || s.puppet || !s.share.Free || s.go == null || s.entity == null || sending.Count >= MpWildWire.MaxMoves) continue;
                var life = LifeOf(s);
                var roam = RoamOf(s);
                var anim = s.entity.GetAnimationPlayer();
                var m = new MpWildWire.Move { Id = s.share.Id, Pos = s.go.transform.position, Yaw = s.go.transform.eulerAngles.y,
                    Clip = (byte)Mathf.Clamp(PcLivelyField.PeerAnim(life, anim != null ? anim.currentIndex : 0), 0, 255),
                    Flags = (byte)((roam != null && roam.after ? MpWildWire.Noticed : 0) | (life != null && PcLivelyField.On && life.Mind.Asleep ? MpWildWire.Asleep : 0)) };
                bool same = (m.Pos - s.told.Pos).sqrMagnitude < 1e-4f && Mathf.Abs(Mathf.DeltaAngle(m.Yaw, s.told.Yaw)) < .5f && m.Clip == s.told.Clip && m.Flags == s.told.Flags;
                if (same && Time.unscaledTime - s.toldAt < SendStill) continue;
                s.told = m; s.toldAt = Time.unscaledTime;
                s.share.Pos = m.Pos; s.share.Yaw = m.Yaw; s.share.Clip = m.Clip; s.share.Asleep = (m.Flags & MpWildWire.Asleep) != 0;
                sending.Add(m);
            }
            if (sending.Count > 0) MpWild.Moves(sending);
        }

        void PlayPuppets(float deltaTime)
        {
            foreach (var s in symbols)
            {
                if (s.go != null && s.glows) s.glows = PcTeraGlow.Wild(s.go, s.tera);      // (the field may have another camera now)
                if (!s.puppet || s.go == null || s.entity == null) continue;
                try { Play(s); } catch (Exception e) { PcConfig.Log("ROAMING: shared: " + e.GetType().Name + " " + e.Message); }
            }
        }

        static void Play(Symbol s)
        {
            s.share.Play(out var pos, out var yaw, out var clip, out var asleep);
            s.entity.worldPosition = pos;
            s.entity.yawAngle = yaw;
            // (a clip its model has not: another game's import, or what the option "livelier" shows there; it keeps the one it plays)
            var anim = s.entity.GetAnimationPlayer();
            if (anim != null && anim.clips != null && clip < anim.clips.Length && anim.currentIndex != clip) anim.Play(clip, .15f);
            if (s.lifeOf != PcLivelyField.Switched)
            {
                s.lifeOf = PcLivelyField.Switched;
                s.life?.Remove();
                s.life = PcLivelyField.Peer(s.go, s.entity, (int)s.param.GetMonsNo(), s.param.GetFormNo(), s.param.GetSex() == global::Pml.Sex.FEMALE);
            }
            PcLivelyField.TickPeer(s.life, clip, asleep);
            if (s.saw == s.share.Noticed) return;
            s.saw = s.share.Noticed;
            var icon = s.go.GetComponent<global::Dpr.FureaiHiroba.Emoticon>();
            if (icon == null) icon = s.go.AddComponent<global::Dpr.FureaiHiroba.Emoticon>();
            if (InView(pos, s.Height)) icon.Enter(0, true);
            var player = EntityManager.activeFieldPlayer;
            if (s.alpha && player != null) PcAlphas.Call(s.param, true, Vector3.Distance(pos, player.worldPosition));
        }

        /// <summary>New in the picture: it grows there. (A walker is measured at its full size before.)</summary>
        void Appear(Symbol s)
        {
            var player = EntityManager.activeFieldPlayer;
            if (player != null && Hit(player, s, s.pos) && !stillOn.Contains(s)) stillOn.Add(s);
            if (s.settled || Covered() || !InView(s.pos, s.Height)) { s.settled = true; return; }
            s.settled = true;
            s.full = s.go.transform.localScale;
            s.size = .02f;
            s.go.transform.localScale = s.full * s.size;
        }

        static void Grow(Symbol s, float dt)
        {
            if (s.size >= 1f || s.go == null) return;
            s.size = Mathf.Min(1f, s.size + dt / GrowFor);
            s.go.transform.localScale = s.full * s.size;
        }

        /// <summary>It goes: at once where nobody looks, else it shrinks away.</summary>
        void Leave(Symbol s, bool covered)
        {
            stillOn.Remove(s);
            if (s.go == null || covered || !InView(s.pos, s.Height)) { Release(s); return; }
            var roam = RoamOf(s);
            if (roam != null) roam.frozen = true;
            if (s.size >= 1f) s.full = s.go.transform.localScale;
            leaving.Add(s);
        }

        void Shrink()
        {
            for (int i = leaving.Count - 1; i >= 0; i--)
            {
                var s = leaving[i];
                s.size -= Time.deltaTime / GrowFor;
                if (s.go != null && s.size > .02f) { s.go.transform.localScale = s.full * s.size; continue; }
                leaving.RemoveAt(i);
                Release(s);
            }
        }

        static PcRoamModel RoamOf(Symbol s)
        {
            return s.go != null && s.chara != null && s.chara.model != null && s.chara.model.AI != null ? s.chara.model.AI.aiModel as PcRoamModel : null;
        }

        // ------------------------------------------------------------------ whom a wild one may run after: the other players

        void Peers()
        {
            foreach (var peer in MpWorld.Peers)
            {
                var last = peer.Value.Last;
                bool battle = last.Is(MpWorld.Flag.Battle);
                if (!battle && !last.Is(MpWorld.Flag.Away) && !last.Is(MpWorld.Flag.Busy) && MpWorldAvatars.PositionOf(peer.Key, out _)) continue;
                float until = Time.unscaledTime + (battle ? NoticeGrace : PeerGrace);
                if (!notBefore.TryGetValue(peer.Key, out var was) || was < until) notBefore[peer.Key] = until;
            }
        }

        /// <summary>Another player this player's wild Pokemon can see now, and where they stand.</summary>
        internal static bool Prey(byte slot, out Vector3 at)
        {
            at = default;
            return instance != null && instance.sharing && (!instance.notBefore.TryGetValue(slot, out var from) || Time.unscaledTime >= from) && MpWorldAvatars.PositionOf(slot, out at);
        }

        internal static bool Sharing { get { return instance != null && instance.sharing; } }

        // ------------------------------------------------------------------ touching one: the host decides who battles it

        bool Ask(Symbol s)
        {
            if (!s.share.Free)
            {
                // (somebody battles it. Free again while the player stands in it, it has to be left first)
                if (!stillOn.Contains(s)) stillOn.Add(s);
                return false;
            }
            if (asking != null || !MpWild.Touch(s.share.Id)) return false;
            asking = s.share;
            askedAt = Time.unscaledTime;
            PlayerWork.isPlayerInputActive = false;
            return true;
        }

        void AskedTooLong()
        {
            if (asking == null || Time.unscaledTime - askedAt < AskFor) return;
            Denied(asking.Id, 0, MpWildWire.Nobody);
        }

        internal static bool Waiting(ushort id) { return instance != null && instance.asking != null && instance.asking.Id == id; }

        internal static void StopWaiting()
        {
            if (instance == null || instance.asking == null) return;
            instance.asking = null;
            var ev = global::Dpr.EvScript.EvDataManager.Instanse;
            if (!PlayerWork.isBattling && (ev == null || !ev.IsRunningEvent()) && !global::Dpr.UI.UIManager.IsFieldOpenMenu())
                PlayerWork.isPlayerInputActive = true;
        }

        internal static void Denied(ushort id, MpWildWire.Why why, byte who)
        {
            if (!Waiting(id)) return;
            foreach (var s in instance.symbols)
                if (s.share == instance.asking && !instance.stillOn.Contains(s)) instance.stillOn.Add(s);
            StopWaiting();
            string name = who != MpWildWire.Nobody ? MpWorld.NameOf(who) : null;
            PcConfig.Log("ROAMING: #" + id + " not ours to battle: " + (why == 0 ? "no answer" : why.ToString()));
            if (why == 0) MpChat.Notice(PcStartMenuWords.W("The host did not answer."));
            else if (why == MpWildWire.Why.Held) MpChat.Notice(name != null ? string.Format(PcStartMenuWords.W("{0} is already battling that Pokémon!"), name)
                : PcStartMenuWords.W("Somebody is already battling that Pokémon!"));
        }

        /// <summary>The battle on one this player holds (MpWild.StartBattle).</summary>
        internal static bool BattleShared(MpWild.Shared held)
        {
            var fm = FieldManager.Instance;
            var ev = global::Dpr.EvScript.EvDataManager.Instanse;
            if (instance == null || fm == null || ev == null || EntityManager.activeFieldPlayer == null || PlayerWork.isBattling || fm.IsEncountUpdate() || ev.IsRunningEvent()
                || global::Dpr.UI.UIManager.IsFieldOpenMenu()) return false;
            // (always from the bytes the host has: whoever had it before, it is as fresh as when it appeared)
            if (!MpWildWire.Wild(held.Core, out var p, out var lack) || lack != MpLack.None) return false;
            p.RecoverAll();
            Symbol s = null;
            foreach (var x in instance.symbols) if (x.share == held) s = x;
            if (s == null) s = new Symbol { share = held, water = held.Water, puppet = !held.Mine };
            s.param = p;
            Prepare(s);
            instance.Battle(fm, s);
            return true;
        }

        /// <summary>The battle on the one just touched does not take place after all (MpTeamField): as after an escape, the player can walk away from it.</summary>
        internal static void CallOff()
        {
            if (instance == null) return;
            instance.touched = null;
            instance.StartGraces();
        }

        // What its battle needs: a party of its own, and the kind of battle this player would have here.
        static void Prepare(Symbol s)
        {
            s.party = new global::Pml.PokeParty();
            s.party.AddMember(s.param);
            s.result = new global::Dpr.Field.EncountResult
            {
                Type = PlayerWork.GetSytemFlag(global::Dpr.EvScript.EvWork.SYSFLAG_INDEX.SYS_FLAG_SAFARI_MODE)
                    ? global::Dpr.Field.EncountResult.BtlType.Safari : global::Dpr.Field.EncountResult.BtlType.Single,
                IsRare = s.param.IsRare(), karanaForm = s.param.GetFormNo(),
            };
            s.result.Enemy[0] = s.param.GetMonsNo();
            s.result.Level[0] = (int)s.param.GetLevel();
        }

        // ------------------------------------------------------------------ the host's word (MpWild)

        internal static void Accepted(ushort nonce, MpWild.Shared known)
        {
            if (instance != null)
                foreach (var s in instance.symbols)
                    if (s.nonce == nonce) { s.nonce = 0; s.share = known; s.puppet = false; return; }
            known.Dropped = true;
            MpWild.Gone(known.Id);           // (dropped while the answer was on its way)
        }

        internal static void Refused(ushort nonce, MpWildWire.Why why)
        {
            if (instance == null) return;
            foreach (var s in instance.symbols)
                if (s.nonce == nonce) { PcConfig.Log("ROAMING: " + s.param.GetMonsNo() + " refused: " + why); instance.Refuse(s); return; }
        }

        void Refuse(Symbol s)
        {
            s.nonce = 0;
            symbols.Remove(s);
            Leave(s, false);
        }

        /// <summary>No session any more: what is out here is this player's own from now on. One that somebody else battles goes.</summary>
        internal static void SharingEnded()
        {
            if (instance == null) return;
            var me = instance;
            if (me.asking != null) StopWaiting();
            me.sharing = false;
            me.notBefore.Clear();
            for (int i = me.symbols.Count - 1; i >= 0; i--)
            {
                var s = me.symbols[i];
                s.nonce = 0;
                if (s.share == null) continue;
                if (!s.share.Free && s != me.touched) { me.symbols.RemoveAt(i); me.Leave(s, false); continue; }
                bool puppet = s.puppet;
                if (puppet) me.TurnInto(s, false);
                me.Own(s);
            }
            for (int i = me.kept.Count - 1; i >= 0; i--)
            {
                var s = me.kept[i];
                if (s.share == null) continue;
                if (!s.share.Free) { me.kept.RemoveAt(i); me.Release(s); continue; }
                me.Own(s);
            }
            if (me.battled != null) me.Own(me.battled);
        }

        void Own(Symbol s)
        {
            if (s.share == null) return;
            s.share = null;
            s.puppet = false;
            var roam = RoamOf(s);
            if (roam != null) roam.frozen = s.still;
            if (s.result == null) { s.param.RecoverAll(); Prepare(s); }
        }

        /// <summary>Back from a battle: which of those that were out are still there, and where. False: it is not.</summary>
        static bool Again(Symbol s)
        {
            if (s.share == null) return true;
            if (!Known(s)) return false;
            s.puppet = !s.share.Mine;
            Stand(s);
            return true;
        }
    }
}
#endif
