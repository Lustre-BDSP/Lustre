#if !SWITCH
// The part of MpSelfTest for the shared visible wild Pokemon: every frame of MpWild whole, cut, too long and random, and three players
// played through the host's register (MpWildHost) without a network.
using System;
using System.Collections.Generic;
using Pml.PokePara;
using UnityEngine;

namespace Udpr.Multiplayer
{
    internal static class MpWildTest
    {
        sealed class World
        {
            public readonly Dictionary<ulong, MpWildHost.Seen> Players = new Dictionary<ulong, MpWildHost.Seen>();
            public readonly List<(ulong to, byte[] frame)> Sent = new List<(ulong, byte[])>();
            public readonly Dictionary<ulong, int> Strikes = new Dictionary<ulong, int>();
            public float Now = 100f;
            public int AtOnce = 4;
            public bool CanGlow = true;
            public readonly MpWildHost Host;

            public World()
            {
                Host = new MpWildHost
                {
                    Where = c => Players.TryGetValue(c, out var s) ? s : default, SlotOf = c => (byte)c, Send = (c, b, reliable) => Sent.Add((c, b)),
                    Strike = (c, why) => Strikes[c] = StrikesOf(c) + 1, Now = () => Now, AtOnce = () => AtOnce, Rarity = p => MpWild.Rarity(p, CanGlow),
                };
            }
            public int StrikesOf(ulong c) => Strikes.TryGetValue(c, out var n) ? n : 0;
            public void Put(ulong c, float x, ushort area = 1, bool busy = false, bool battling = false, bool here = true) =>
                Players[c] = new MpWildHost.Seen { Here = here && !battling, Busy = busy, Battling = battling, Area = area, At = new Vector3(x, 0f, 0f) };
            public void Enter(ulong c, ushort area = 1) => Host.Receive(c, new MpWriter(4).U8(MpWildWire.TEnter).U16(area).ToArray());
            public void Say(ulong c, byte type, ushort id) => Host.Receive(c, MpWildWire.Id(type, id));
            public void End(ulong c, ushort id, bool gone) => Host.Receive(c, new MpWriter(4).U8(MpWildWire.TEnd).U16(id).U8(gone ? 1 : 0).ToArray());
            public void Offer(ulong c, byte[] core, float x, ushort nonce = 7) =>
                Host.Receive(c, MpWildWire.Write(new MpWildWire.Offer { Nonce = nonce, Home = new Vector3(x, 0f, 0f), Core = core }));
            public void Move(ulong c, ushort id, float x) =>
                Host.Receive(c, MpWildWire.Write(1, new List<MpWildWire.Move> { new MpWildWire.Move { Id = id, Pos = new Vector3(x, 0f, 0f) } }, null));
            public void Wait(float seconds) { for (float t = 0f; t < seconds; t += .5f) { Now += .5f; Host.Tick(); } }
            /// <summary>The last frame of this kind a player got since the last Clear, or null.</summary>
            public byte[] Got(ulong c, byte type) { for (int i = Sent.Count - 1; i >= 0; i--) if (Sent[i].to == c && Sent[i].frame[0] == type) return Sent[i].frame; return null; }
            public ushort Added(ulong c) => Got(c, MpWildWire.RAdd) is byte[] f ? (ushort)(f[1] | f[2] << 8) : (ushort)0;
        }

        static byte[] Core(Action<PokemonParam> change = null, Pml.MonsNo mons = Pml.MonsNo.HUSIGIDANE)
        {
            var p = new PokemonParam(mons, 12, 0x1234567890UL);
            change?.Invoke(p);
            var core = new byte[MpWildWire.CoreBytes];
            p.Serialize_Core(core);
            return core;
        }

        public static void Run(Action<bool, string> check, System.Random rnd)
        {
            Frames(check, rnd);
            Register(check);
        }

        static void Frames(Action<bool, string> check, System.Random rnd)
        {
            var core = Core();
            check(MpWildWire.Wild(core, out var p, out var lack) && p != null && lack == MpLack.None, "wild: a real one");
            check(!MpWildWire.Wild(Core(x => x.SetNickName("Bob")), out _, out _), "wild: one with a nickname refused");
            check(!MpWildWire.Wild(Core(x => x.ChangeEffortPower(PowerID.HP, 4)), out _, out _), "wild: one with effort values refused");
            check(!MpWildWire.Wild(Core(x => x.SetEventPokeFlag(true)), out _, out _), "wild: an event's refused");
            check(!MpWildWire.Wild(new byte[MpWildWire.CoreBytes], out _, out _) && !MpWildWire.Wild(null, out _, out _), "wild: no data refused");

            var at = new Vector3(-10.5f, 1f, 20.25f);
            var offer = new MpWildWire.Offer { Nonce = 3, Flags = 3, Home = at, Yaw = 90f, Core = core };
            var add = new MpWildWire.Add { Id = 5, Nonce = 3, Owner = 1, Holder = 255, Flags = 1, Clip = 2, Age = 12, Home = at, Pos = at, Yaw = 359.99f, Core = core };
            var moves = new List<MpWildWire.Move> { new MpWildWire.Move { Id = 5, Pos = at, Yaw = 10f, Clip = 1, Flags = 3 }, new MpWildWire.Move { Id = 6, Pos = at } };
            var got = new List<MpWildWire.Move>();
            bool Rest(byte[] d, Func<MpReader, bool> read) { var r = new MpReader(d); return r.U8(out _) && read(r); }
            Func<MpReader, bool> readOffer = r => MpWildWire.Read(r, out MpWildWire.Offer _), readAdd = r => MpWildWire.Read(r, out MpWildWire.Add _),
                readMoves = r => MpWildWire.ReadMoves(r, out _, got), readRelay = r => r.U8(out _) && MpWildWire.ReadMoves(r, out _, got);
            foreach (var (what, frame, read) in new[] { ("offer", MpWildWire.Write(offer), readOffer), ("add", MpWildWire.Write(add), readAdd),
                ("moves", MpWildWire.Write(9, moves, null), readMoves), ("moves passed on", MpWildWire.Write(9, moves, (byte)1), readRelay) })
            {
                check(Rest(frame, read), "wild " + what + ": good");
                check(frame.Length <= MpWildWire.MaxFrame, "wild " + what + ": " + frame.Length + " bytes");
                int bad = 0;
                for (int n = 1; n < frame.Length + 3; n++)
                {
                    if (n == frame.Length) continue;
                    var cut = new byte[n];
                    Buffer.BlockCopy(frame, 0, cut, 0, Math.Min(n, frame.Length));
                    if (Rest(cut, read)) bad++;
                }
                check(bad == 0, "wild " + what + ": " + bad + " cut or longer copies taken");
            }
            check(Rest(MpWildWire.Write(9, moves, null), readMoves) && got.Count == 2 && got[0].Id == 5 && got[0].Pos == at && got[0].Flags == 3, "wild moves: the values");
            foreach (float f in new[] { float.NaN, float.PositiveInfinity, 20001f, -1e30f })
            {
                offer.Home = new Vector3(0f, f, 0f);
                check(!Rest(MpWildWire.Write(offer), readOffer), "wild offer: place " + f + " refused");
            }
            offer.Home = at; offer.Flags = 4;
            check(!Rest(MpWildWire.Write(offer), readOffer), "wild offer: an unknown flag refused");
            moves[1] = new MpWildWire.Move { Id = 6, Pos = at, Flags = 4 };
            check(!Rest(MpWildWire.Write(9, moves, null), readMoves), "wild moves: an unknown flag refused");
            check(!Rest(MpWildWire.Write(9, new List<MpWildWire.Move>(), null), readMoves), "wild moves: none refused");

            // random frames into the host's register and into a player: nothing throws, nothing is made of them
            var w = new World();
            w.Put(1, 0f); w.Enter(1);
            int threw = 0;
            bool player = !MpSession.InSession;
            for (int k = 0; k < 4000; k++)
            {
                var junk = new byte[1 + rnd.Next(MpWildWire.MaxFrame)];
                rnd.NextBytes(junk);
                junk[0] = (byte)(k % 40);
                try { w.Host.Receive(1, junk); if (player) MpWild.PlayerReceive(junk); } catch (Exception) { threw++; }
            }
            w.Host.Receive(1, new byte[0]);
            check(threw == 0 && w.Host.Count == 0, "wild: random frames (" + threw + " threw, " + w.Host.Count + " made)");
            check(w.StrikesOf(1) > 3000, "wild: random frames are struck (" + w.StrikesOf(1) + ")");
            if (player) { check(MpWild.Known.Count == 0, "wild: a player keeps nothing of random frames"); MpWild.TestForget(); }
        }

        static void Register(Action<bool, string> check)
        {
            var core = Core();
            var w = new World();
            w.Put(1, 0f); w.Put(2, 10f, here: false); w.Put(3, 20f, area: 2);
            w.Enter(1); w.Enter(2); w.Enter(3);
            check(w.Got(1, MpWildWire.RClear) != null && w.Got(2, MpWildWire.RClear) == null && w.Got(3, MpWildWire.RClear) == null, "wild: an area's list goes only to one who is seen there");
            w.Put(2, 10f); w.Wait(.5f);
            check(w.Got(2, MpWildWire.RClear) != null, "wild: ... and later to one who arrives");

            w.Offer(1, core, 5f);
            ushort id = w.Added(1);
            check(id != 0 && w.Added(2) == id && w.Added(3) == 0, "wild: an offer reaches those in the area");
            check(new MpReader(w.Got(1, MpWildWire.RAdd), 1).Left > 0 && w.Got(1, MpWildWire.RAdd)[3] == 7 && w.Got(2, MpWildWire.RAdd)[3] == 0, "wild: ... its number only the one who offered");
            void NoOffer(string what, ulong who, byte[] data, float x, bool struck)
            {
                int n = w.Host.Count, s = w.StrikesOf(who);
                w.Sent.Clear();
                w.Offer(who, data, x);
                check(w.Host.Count == n && w.Got(who, MpWildWire.RRefused) != null && w.StrikesOf(who) == s + (struck ? 1 : 0), "wild offer: " + what);
            }
            NoOffer("too far from the player", 1, core, 40f, false);
            NoOffer("from one who is not in the area", 3, core, 20f, false);
            NoOffer("broken data", 1, new byte[MpWildWire.CoreBytes], 5f, true);
            NoOffer("with effort values", 1, Core(p => p.ChangeEffortPower(PowerID.HP, 4)), 5f, true);
            var alpha = Core(p => p.SetRibbon(PcPlatform.AlphaRules.MarkRibbon));
            w.Offer(1, alpha, 6f);
            check(w.Host.Count == 2, "wild offer: an Alpha");
            NoOffer("a second Alpha near", 2, alpha, 7f, false);
            var glows = Core(p => global::NatDex.TeraTypes.Set(p, 9));
            bool lumi = Lumi.LumiMode.On;          // (only there a Pokemon can have a type of its own)
            if (lumi) NoOffer("a Terastallized one beside an Alpha", 2, glows, 7f, false);
            w.Offer(2, core, 7f); w.Offer(2, core, 8f);
            NoOffer("more than at once", 2, core, 9f, false);
            if (lumi)
            {
                var g = new World();
                g.Put(1, 0f); g.Enter(1);
                g.Offer(1, glows, 5f);
                check(g.Host.Count == 1, "wild offer: a Terastallized one");
                void Not(string what, byte[] data, float x)
                {
                    g.Sent.Clear();
                    g.Offer(1, data, x);
                    check(g.Host.Count == 1 && g.Got(1, MpWildWire.RRefused) != null && g.StrikesOf(1) == 0, "wild offer: " + what);
                }
                Not("a second Terastallized one", glows, 6f);
                Not("an Alpha beside a Terastallized one", alpha, 6f);
                g.Put(1, 100f); g.Wait(.5f);
                Not("both at once", Core(p => { p.SetRibbon(PcPlatform.AlphaRules.MarkRibbon); global::NatDex.TeraTypes.Set(p, 9); }), 100f);
                g.CanGlow = false;
                Not("a Terastallized one where the session has none", glows, 100f);
            }

            // moving
            w.Sent.Clear(); w.Now += .1f;
            w.Move(1, id, 5.5f);
            check(w.Got(2, MpWildWire.RMoves) != null && w.Got(1, MpWildWire.RMoves) == null, "wild moves: passed on, not back");
            w.Sent.Clear();
            w.Move(2, id, 6f);
            check(w.Got(1, MpWildWire.RMoves) == null, "wild moves: not from another than its owner");
            w.Move(1, id, 30f);
            check(w.Got(2, MpWildWire.RMoves) == null, "wild moves: not faster than one can run");

            // touching
            w.Say(3, MpWildWire.TTouch, id);
            check(w.Got(3, MpWildWire.RNo) != null && w.Host.HolderOf(id) == 255, "wild touch: not from another area");
            w.Put(2, 30f); w.Say(2, MpWildWire.TTouch, id);
            check(w.Host.HolderOf(id) == 255, "wild touch: not from afar");
            w.Put(2, 6f); w.Say(2, MpWildWire.TTouch, id);
            check(w.Host.HolderOf(id) == 2 && w.Got(1, MpWildWire.RHeld) != null && w.Got(2, MpWildWire.RHeld) != null, "wild touch: one who does not own it gets it");
            w.Sent.Clear();
            w.Put(1, 5f); w.Say(1, MpWildWire.TTouch, id);
            check(w.Got(1, MpWildWire.RNo) is byte[] no && no[3] == (byte)MpWildWire.Why.Held && no[4] == 2, "wild touch: the second one hears who has it");
            w.Say(1, MpWildWire.TGone, id); w.Say(1, MpWildWire.TGive, id); w.End(1, id, true); w.Move(1, id, 5.6f);
            check(w.Host.HolderOf(id) == 2 && w.Got(2, MpWildWire.RMoves) == null, "wild: its owner cannot take a held one away, move or end it");
            w.Say(2, MpWildWire.TTouch, (ushort)(id + 1));
            check(w.Host.HolderOf((ushort)(id + 1)) == 255, "wild touch: one at a time");
            w.End(2, id, false);
            check(w.Host.HolderOf(id) == 255 && w.Host.Count == 4, "wild: a lost battle, it walks on");
            w.Say(2, MpWildWire.TTouch, id); w.Sent.Clear(); w.End(2, id, true);
            check(w.Host.Count == 3 && w.Got(1, MpWildWire.RGone) != null, "wild: a won one, it is gone for all");
            w.Say(2, MpWildWire.TTouch, id);
            check(w.Got(2, MpWildWire.RNo) != null, "wild touch: what is gone");

            // one whose battle never begins; one held on to
            id++;
            w.Put(2, 6f); w.Say(2, MpWildWire.TTouch, id);
            w.Wait(9f); check(w.Host.HolderOf(id) == 2, "wild: held for a while without a battle");
            w.Say(2, MpWildWire.TTouch, id); w.Wait(8f); check(w.Host.HolderOf(id) == 2, "wild: ... longer when asked");
            w.Wait(4f); check(w.Host.HolderOf(id) == 255, "wild: ... but not for good");
            w.Say(2, MpWildWire.TTouch, id);
            for (int i = 0; i < 20; i++) { w.Wait(5f); if (w.Host.HolderOf(id) != 2) break; w.Say(2, MpWildWire.TTouch, id); }
            check(w.Host.HolderOf(id) == 255, "wild: ... whatever is asked");

            // owners: away in a menu, in a battle, gone
            w = new World { AtOnce = 8 };
            w.Put(1, 0f); w.Put(2, 10f); w.Enter(1); w.Enter(2);
            w.Offer(1, core, 5f); id = w.Added(1);
            w.Put(1, 0f, busy: true); w.Put(2, 60f); w.Wait(3f); w.Sent.Clear();
            check(w.Host.Count == 1, "wild: nobody near, it stays with an owner in a menu");
            w.Put(2, 10f); w.Wait(1f);
            check(w.Got(1, MpWildWire.ROwner) is byte[] o && o[3] == 2, "wild: ... and goes to one who comes near");
            w.Put(1, 0f); w.Put(2, 10f, battling: true); w.Wait(3f);
            check(w.Got(2, MpWildWire.ROwner) is byte[] back && back[3] == 1, "wild: the owner battles, another has it");
            w.Put(2, 10f); w.Say(1, MpWildWire.TGive, id);
            check(w.Got(1, MpWildWire.ROwner)[3] == 2, "wild: given away");
            w.Sent.Clear(); w.Say(2, MpWildWire.TGive, id);
            check(w.Host.Count == 0 && w.Got(1, MpWildWire.RGone) != null, "wild: nobody can show it, it goes");
            w.Offer(1, core, 5f); id = w.Added(1); w.Host.Receive(1, new[] { MpWildWire.TLeave });
            check(w.Host.Count == 1 && w.Got(2, MpWildWire.ROwner)[3] == 2, "wild: the owner leaves the area");
            w.Host.ClientGone(2);
            check(w.Host.Count == 0, "wild: the last one leaves");

            // the holder's connection ends
            w.Enter(1); w.Put(2, 5f); w.Enter(2);
            w.Offer(1, core, 5f); id = w.Added(1); w.Say(2, MpWildWire.TTouch, id);
            w.Host.ClientGone(2);
            check(w.Host.Count == 1 && w.Host.HolderOf(id) == 255, "wild: its holder is gone before the battle");
            w.Enter(2); w.Say(2, MpWildWire.TTouch, id); w.Put(2, 5f, battling: true); w.Wait(30f);
            check(w.Host.HolderOf(id) == 2, "wild: held as long as the battle lasts");
            w.Host.ClientGone(2);
            check(w.Host.Count == 0, "wild: its holder is gone in the battle, and it too");

            // one the host's own game does not have: passed on all the same
            var row = Pml.Personal.PersonalSystem.GetPersonalData(Pml.MonsNo.HUSIGIDANE, 0);
            try
            {
                row.valid_flag = false;
                w.Enter(2); w.Put(2, 5f); w.Wait(.5f); w.Sent.Clear();
                w.Offer(1, core, 5f);
                check(w.Host.Count == 1 && w.Got(2, MpWildWire.RAdd) != null, "wild offer: a species the host lacks");
                w.Say(1, MpWildWire.TGone, w.Added(1));
            }
            finally { row.valid_flag = true; }

            int struck = w.StrikesOf(1);
            MpSession.StartClock();                                                 // (without a session it counts as having stood still)
            for (int i = 0; i < 40; i++) w.Offer(1, core, 100f);
            check(w.StrikesOf(1) > struck, "wild: offers too fast are struck");
        }
    }
}
#endif
