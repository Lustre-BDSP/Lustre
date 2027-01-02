#if !SWITCH
// Multiplayer stage 4: another player healing at a Pokemon Center is shown - display only.
//
// The game's heal script (ev_heal_p01 -> now_zone_to_pcwoman_code_pc_kaihuku) puts each Poke Ball on the counter's machine
// (_POKECEN_PUT_BALL), makes it glow (_PC_RECOVER_ANM), clears it (_POKECEN_CLEAR_BALL) and the nurse bows (_OJIGI). Those
// four commands also tell the host here (THeal: what + slot + ball); the host passes it only to players standing in the same
// zone by the positions it accepted (MpWorld), at most Burst events per Window per sender (more are dropped and struck).
// A player shown the event plays it on its OWN machine (FieldPokemonCenterEntity: balls, glow, clear) while its own field
// runs no event, and its nurse turns to the machine, back to that player's avatar, and bows - nothing of this player's
// party, save or script is touched. Values are checked (slot 0..5, ball id in the game's range). Balls left by a player who
// stops sending are cleared after Stale seconds.
using System;
using System.Collections.Generic;
using Unity.Collections;
using Unity.Netcode;
using UnityEngine;

namespace Udpr.Multiplayer
{
    public static class MpHeal
    {
        const string Msg = "udpr.heal";
        const byte THeal = 1, RHeal = 11;
        public enum What : byte { Put = 1, Glow = 2, Clear = 3, Bow = 4 }
        const int MaxFrame = 12;
        const int Burst = 30;
        const float Window = 10f;
        const int StrikesToDrop = 20;
        const float Stale = 15f;

        static NetworkManager nm;
        static bool hosting, attached;

        sealed class Rate { public float WindowStart; public int Count, Strikes; }
        static readonly Dictionary<ulong, Rate> rates = new Dictionary<ulong, Rate>();

        static void Log(string s) { UnityEngine.Debug.Log("[MpHeal] " + s); }
        static byte Slot(ulong client) => MpSession.SlotOfClient(client);

        /// <summary>A monitor icon's values: numbers a Pokemon can have, sex / shiny / egg in range. (One this game does not have shows no
        /// icon: Known.)</summary>
        public static bool IconOk(ushort mons, byte form, byte sex, byte rare, byte egg)
        {
            if (mons < 1 || sex > 2 || rare >= (byte)Pml.PokePara.RareType.NUM || egg > 1) return false;
            return mons is > 0 and <= 4095 && form <= 127;
        }

        static bool Known(ushort mons, byte form)
        {
            try { return Pml.Personal.PersonalSystem.CheckPokeExist((Pml.MonsNo)mons, form) && !NatDex.Missing.Is(mons, form); }
            catch (Exception) { return false; }
        }

        public static bool ValueOk(byte what, byte slot, byte ball)
        {
            if (what < (byte)What.Put || what > (byte)What.Bow) return false;
            if (what == (byte)What.Put) return slot < 6 && ball >= 1 && ball < (byte)Pml.BallId.MAX;
            return slot == 0 && ball == 0;
        }

        internal static void Attach(NetworkManager manager, bool host)
        {
            Reset();
            nm = manager; hosting = host; attached = true;
            nm.CustomMessagingManager.RegisterNamedMessageHandler(Msg, (sender, reader) =>
            {
                int len = reader.Length - reader.Position;
                if (len <= 0 || len > MaxFrame) { if (hosting) Strike(sender, "a frame of " + len + " bytes"); return; }
                var d = new byte[len];
                reader.ReadBytesSafe(ref d, len);
                try
                {
                    if (hosting) HostReceive(sender, d);
                    else if (sender == NetworkManager.ServerClientId) PlayerReceive(d);
                }
                catch (Exception e) { Log("frame handling: " + e.GetType().Name); if (hosting) Strike(sender, "a frame that threw"); }
            });
            SmartPoint.AssetAssistant.Sequencer.update -= Update;
            SmartPoint.AssetAssistant.Sequencer.update += Update;
        }

        internal static void Reset()
        {
            attached = false; hosting = false; nm = null;
            rates.Clear();
            ClearShown();
        }

        // ------------------------------------------------------------------ this player's heal (EvDataManager)

        /// <summary>A ball put on the machine (with the icon the monitor shows for it).</summary>
        public static void TellPut(int slot, int ball, Pml.PokePara.PokemonParam p)
        {
            if (!attached || p == null) return;
            ushort mons = (ushort)p.GetMonsNo(); byte form = (byte)Mathf.Clamp(p.GetFormNo(), 0, 255);
            byte sex = (byte)p.GetSex(), rare = (byte)p.GetRareType(), egg = (byte)(p.IsEgg(Pml.PokePara.EggCheckType.BOTH_EGG) ? 1 : 0);
            byte s = (byte)Mathf.Clamp(slot, 0, 255), b = (byte)Mathf.Clamp(ball, 0, 255);
            if (!ValueOk((byte)What.Put, s, b) || !IconOk(mons, form, sex, rare, egg)) return;
            ToHost(new MpWriter(MaxFrame).U8(THeal).U8((byte)What.Put).U8(s).U8(b).U16(mons).U8(form).U8(sex).U8(rare).U8(egg).ToArray());
        }

        /// <summary>One step of this player's own heal at a Pokemon Center (glow, clear, bow), for the others there to see.</summary>
        public static void Tell(What what, int slot = 0, int ball = 0)
        {
            if (!attached || what == What.Put) return;
            byte s = (byte)Mathf.Clamp(slot, 0, 255), b = (byte)Mathf.Clamp(ball, 0, 255);
            if (!ValueOk((byte)what, s, b)) return;
            ToHost(new MpWriter(4).U8(THeal).U8((byte)what).U8(s).U8(b).ToArray());
        }

        static void ToHost(byte[] bytes)
        {
            if (hosting) { HostReceive(NetworkManager.ServerClientId, bytes); return; }
            if (nm == null || !nm.IsConnectedClient) return;
            try
            {
                using (var fw = new FastBufferWriter(bytes.Length, Allocator.Temp))
                {
                    fw.WriteBytesSafe(bytes);
                    nm.CustomMessagingManager.SendNamedMessage(Msg, NetworkManager.ServerClientId, fw, NetworkDelivery.ReliableSequenced);
                }
            }
            catch (Exception e) { Log("send: " + e.GetType().Name); }
        }

        // ------------------------------------------------------------------ host

        static void Strike(ulong client, string why)
        {
            if (client == NetworkManager.ServerClientId) { Log("own frame refused: " + why); return; }
            if (!rates.TryGetValue(client, out var r)) rates[client] = r = new Rate();
            r.Strikes++;
            if (r.Strikes == 1 || r.Strikes % 5 == 0) Log("member " + client + ": " + why + " (" + r.Strikes + ")");
            if (r.Strikes >= StrikesToDrop)
            {
                Log("member " + client + " dropped: too many refused heal frames");
                try { nm?.DisconnectClient(client, "refused"); } catch (Exception) { }
            }
        }

        static void HostReceive(ulong client, byte[] d)
        {
            if (MpSession.Current == null || MpSession.Current.MemberName(client) == null) { Strike(client, "not a member yet"); return; }
            var r = new MpReader(d);
            if (!r.U8(out var t) || t != THeal || !r.U8(out var what) || !r.U8(out var slot) || !r.U8(out var ball) || !ValueOk(what, slot, ball))
            { Strike(client, "bad heal frame"); return; }
            ushort mons = 0; byte form = 0, sex = 0, rare = 0, egg = 0;
            if (what == (byte)What.Put && (!r.U16(out mons) || !r.U8(out form) || !r.U8(out sex) || !r.U8(out rare) || !r.U8(out egg) || !IconOk(mons, form, sex, rare, egg)))
            { Strike(client, "bad heal icon"); return; }
            if (!r.End()) { Strike(client, "bad heal frame"); return; }
            if (!rates.TryGetValue(client, out var rt)) rates[client] = rt = new Rate { WindowStart = Time.realtimeSinceStartup };
            float now = Time.realtimeSinceStartup;
            if (now - rt.WindowStart >= Window) { rt.WindowStart = now; rt.Count = 0; }
            if (++rt.Count > Burst * (1f + MpSession.Behind / Window)) { Strike(client, "heal frames too fast"); return; }
            if (!MpWorld.HostZoneOf(client, out var zone)) return;
            var mw = new MpWriter(MaxFrame + 1).U8(RHeal).U8(Slot(client)).U8(what).U8(slot).U8(ball);
            if (what == (byte)What.Put) mw.U16(mons).U8(form).U8(sex).U8(rare).U8(egg);
            var w = mw.ToArray();
            foreach (var c in MpWorld.HostInZone(zone)) if (c != client) Send(c, w);
        }

        static void Send(ulong client, byte[] bytes)
        {
            if (client == NetworkManager.ServerClientId) { PlayerReceive(bytes); return; }
            if (nm == null) return;
            try
            {
                using (var fw = new FastBufferWriter(bytes.Length, Allocator.Temp))
                {
                    fw.WriteBytesSafe(bytes);
                    nm.CustomMessagingManager.SendNamedMessage(Msg, client, fw, NetworkDelivery.ReliableSequenced);
                }
            }
            catch (Exception e) { Log("send to " + client + ": " + e.GetType().Name); }
        }

        // ------------------------------------------------------------------ players: shown on this player's own machine

        static byte showingFor = 255;           // the slot whose heal the machine shows now (255: none)
        static float lastAt;
        static FieldCharacterEntity nurse;
        static bool nurseTurned; static float nurseYaw, bowAt = -1f, restoreAt = -1f;
        public static int Shown { get; private set; }     // (PcTest) events played here so far

        internal static void PlayerReceive(byte[] d)      // (internal: MpSelfTest feeds it junk)
        {
            var r = new MpReader(d);
            if (!r.U8(out var t) || t != RHeal || !r.U8(out var from) || !r.U8(out var what) || !r.U8(out var slot) || !r.U8(out var ball)) return;
            if (!ValueOk(what, slot, ball) || MpWorld.NameOf(from) == null) return;
            ushort mons = 0; byte form = 0, sex = 0, rare = 0, egg = 0;
            if (what == (byte)What.Put && (!r.U16(out mons) || !r.U8(out form) || !r.U8(out sex) || !r.U8(out rare) || !r.U8(out egg) || !IconOk(mons, form, sex, rare, egg))) return;
            if (!r.End()) return;
            if (!MpWorld.Peers.TryGetValue(from, out var peer) || !peer.HasState || peer.Last.Zone != (ushort)PlayerWork.zoneID) return;
            if (EntityManager.fieldPokemonCenter == null || EntityManager.fieldPokemonCenter.Length == 0) return;
            if (LocalEventRunning()) return;                                     // (this player's own script uses the machine)
            if (showingFor != 255 && showingFor != from && Time.realtimeSinceStartup - lastAt < Stale) return;   // (one at a time)
            showingFor = from; lastAt = Time.realtimeSinceStartup;
            Shown++;
            // (in order through a short queue: a ball is put once its model is loaded here, and what follows waits for it)
            if (queue.Count < 16) queue.Enqueue((from, (What)what, slot, ball, Time.realtimeSinceStartup, new Icon { Mons = mons, Form = form, Sex = sex, Rare = rare, Egg = egg }, (ushort)PlayerWork.zoneID));
        }

        struct Icon { public ushort Mons; public byte Form, Sex, Rare, Egg; }
        static readonly Queue<(byte from, What what, byte slot, byte ball, float at, Icon icon, ushort zone)> queue = new Queue<(byte, What, byte, byte, float, Icon, ushort)>();
        static bool ballsShown;                 // balls / icons of a remote heal are on the machine (a Clear or a cleanup takes them off)

        // (a script of this player's own field owns the machine while it runs)
        static bool LocalEventRunning()
        {
            var ev = Dpr.EvScript.EvDataManager.Instanse;
            return ev != null && ev.IsRunningEvent();
        }

        // (the machine and its monitor back to empty - only what a remote heal put there; never while a local script owns them)
        static void ClearDisplay()
        {
            ballsShown = false;
            if (LocalEventRunning()) return;
            if (EntityManager.fieldPokemonCenter != null && EntityManager.fieldPokemonCenter.Length > 0)
            {
                EntityManager.fieldPokemonCenter[0].DestroyAllBall();
                if (EntityManager.fieldPokemonCenterMonitor != null && EntityManager.fieldPokemonCenterMonitor.Length > 0)
                    EntityManager.fieldPokemonCenterMonitor[0].DestroyAllIcons();
            }
        }
        const float LoadWait = 3f;

        static void Play()
        {
            while (queue.Count > 0)
            {
                if (EntityManager.fieldPokemonCenter == null || EntityManager.fieldPokemonCenter.Length == 0) { queue.Clear(); return; }
                // (what was queued is played only where it was seen and while no script of this player's own owns the machine: otherwise
                // the whole queue is stale - a Put and the steps behind it - and goes, leaving the display to the local script)
                if (LocalEventRunning() || queue.Peek().zone != (ushort)PlayerWork.zoneID) { queue.Clear(); showingFor = 255; return; }
                var e = queue.Peek();
                var center = EntityManager.fieldPokemonCenter[0];
                if (e.what == What.Put)
                {
                    var pc = Dpr.EvScript.EvDataManager.Instanse?.PokemonCenter;
                    if (pc == null) { queue.Dequeue(); continue; }
                    if (!pc.PcLoadBall((Pml.BallId)e.ball))
                    {
                        if (Time.realtimeSinceStartup - e.at < LoadWait) return;      // (still loading: wait, keep the order)
                        queue.Dequeue(); continue;                                     // (never loaded: skipped)
                    }
                }
                queue.Dequeue();
                Step(center, e.from, e.what, e.slot, e.ball, e.icon);
            }
        }

        static void Step(FieldPokemonCenterEntity center, byte from, What what, byte slot, byte ball, Icon icon)
        {
            var monitor = EntityManager.fieldPokemonCenterMonitor != null && EntityManager.fieldPokemonCenterMonitor.Length > 0 ? EntityManager.fieldPokemonCenterMonitor[0] : null;
            switch (what)
            {
                case What.Put:
                    TurnNurse(center.transform.position, true);
                    center.PutBall(slot, (Pml.BallId)ball);
                    ballsShown = true;
                    if (Known(icon.Mons, icon.Form)) monitor?.PcDisplayIcon(slot, (Pml.MonsNo)icon.Mons, icon.Form, (Pml.Sex)icon.Sex, (Pml.PokePara.RareType)icon.Rare, icon.Egg == 1);
                    break;
                case What.Glow:
                    center.PlayHealEffect();
                    monitor?.PlayHealAnimation();
                    break;
                case What.Clear:
                    center.DestroyAllBall();
                    monitor?.DestroyAllIcons();
                    ballsShown = false;
                    if (MpWorldAvatars.PositionOf(from, out var at)) TurnNurse(at, false);
                    break;
                case What.Bow:
                    if (FindNurse() != null) { nurse.GetAnimationPlayer().Play(16, 0f, 0f); bowAt = Time.realtimeSinceStartup; }
                    if (ballsShown) ClearDisplay();                 // (a bow with no Clear before it: the balls would stay once showingFor is let go)
                    showingFor = 255;
                    break;
            }
        }

        static FieldCharacterEntity FindNurse()
        {
            if (nurse != null) return nurse;
            var all = EntityManager.fieldCharacters;
            if (all == null) return null;
            foreach (var c in all)
                if (c != null && c.gameObject.name.EndsWith("PCWOMAN1", StringComparison.OrdinalIgnoreCase)) { nurse = c; break; }
            return nurse;
        }

        static void TurnNurse(Vector3 to, bool remember)
        {
            var n = FindNurse();
            if (n == null) return;
            if (remember && !nurseTurned) { nurseYaw = n.yawAngle; nurseTurned = true; }
            Vector3 d = to - n.transform.position; d.y = 0f;
            if (d.sqrMagnitude < 1e-4f) return;
            n.SetYawAngleDirect(Mathf.Atan2(d.x, d.z) * Mathf.Rad2Deg);
            restoreAt = Time.realtimeSinceStartup + Stale;
        }

        static void Update(float dt)
        {
            try
            {
                Play();
                float now = Time.realtimeSinceStartup;
                if (bowAt > 0f && now - bowAt > 1.5f)
                {
                    bowAt = -1f;
                    if (nurse != null) nurse.GetAnimationPlayer().Play(0, 0.2f, 0f);
                    restoreAt = now + 1.5f;
                }
                if (restoreAt > 0f && now > restoreAt)
                {
                    restoreAt = -1f;
                    if (nurse != null && nurseTurned) nurse.SetYawAngleDirect(nurseYaw);
                    nurseTurned = false;
                }
                if (showingFor != 255 && now - lastAt > Stale)
                {
                    showingFor = 255;
                    ClearDisplay();
                }
                if (nurse == null) return;
                if (nurse.gameObject == null) { nurse = null; nurseTurned = false; }
            }
            catch (Exception e) { Log("update: " + e.GetType().Name); nurse = null; }
        }

        static void ClearShown()
        {
            // (the session ends: what a remote heal still owns - its balls, the nurse's turn - is put back first; a local script's
            // display is left as it is. Reset runs inside MpSession.Finish, so nothing here may throw.)
            try
            {
                if (ballsShown) ClearDisplay();
                if (nurseTurned && nurse != null && nurse.gameObject != null) nurse.SetYawAngleDirect(nurseYaw);
            }
            catch (Exception e) { Log("clear: " + e.GetType().Name); }
            ballsShown = false;
            showingFor = 255; nurse = null; nurseTurned = false; bowAt = restoreAt = -1f;
            queue.Clear();
        }
    }
}
#endif
