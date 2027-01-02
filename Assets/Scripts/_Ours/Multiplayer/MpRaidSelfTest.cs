#if !SWITCH
// The self-test of a raid on the wire (MpTeamSelfTest runs it): everything that can be behind a tear goes there and back, and what RaidSpec.Make cannot have
// made is refused. docs/MULTIPLAYER_SECURITY.md "Raids".
using System;
using System.Collections.Generic;
using NatDex;
using Pml;
using Pml.PokePara;

namespace Udpr.Multiplayer
{
    public static class MpRaidSelfTest
    {
        internal static PokemonParam Found(int species, int form, RaidTable.Difficulty how)
        {
            var rules = RaidTable.Of(how);
            return RaidBattle.Make(species, form, rules.Level, rules.PerfectIvs, null);
        }

        internal static byte[] Bytes(RaidSpec raid) => MpTeamData.Write(MpRaidData.Of(raid, (byte)GameManager.arenaInfo.ArenaData[0].ArenaID, 0, 0, -1));

        internal static void Run(Action<bool, string> check, System.Random rnd, Action<string> log)
        {
            void Same(bool ok, string what) => check(ok, "raid: " + what);
            var pool = Rifts.Pool;
            var all = new List<(int species, int form)>();
            foreach (var list in new[] { pool.Legends, pool.Paradox, pool.Strong }) all.AddRange(list);
            Same(all.Count > 0, "nothing can be behind a tear");
            if (all.Count == 0) return;

            // ---- there and back
            int bad = 0, most = 0, made = 0, teras = 0;
            for (int i = 0; i < all.Count * 2; i++)
            {
                var (species, form) = all[i / 2];
                var how = (RaidTable.Difficulty)(i % 2);
                int people = 1 + i / 2 % 4;
                bool tera = i % 3 != 0;
                string fault;
                try
                {
                    var raid = RaidSpec.Make(Found(species, form, how), how, Math.Max(2, people), tera, rnd, i % 5 == 0);
                    made++;
                    var bytes = Bytes(raid);
                    most = Math.Max(most, bytes.Length);
                    if (raid.Boss.TeraType >= 0) teras++;
                    fault = !MpTeamData.Read(bytes, out MpTeamSpec back, out var why, out var lack) ? "refused: " + why : lack != MpLack.None ? "lacks " + lack
                        : back.Differs ? "another boss made of it" : back.Raid.People != raid.People || back.Raid.HpHundredths != raid.HpHundredths ? "came back different" : null;
                }
                catch (Exception e) { fault = e.GetType().Name + " " + e.Message; }
                if (fault != null && bad++ < 8) log("raid: " + species + "/" + form + " " + how + " " + fault);
            }
            Same(bad == 0, bad + " of " + made + " raids did not come back as they were sent");
            Same(most <= MpTeamData.MaxSpec, "a raid of " + most + " bytes");
            log("raid: " + made + " raids of " + all.Count + " Pokemon there and back, " + teras + " Terastallized, " + most + " bytes at most");

            // ---- broken
            var how1 = RaidTable.Difficulty.Normal;
            var (s1, f1) = all[0];
            RaidSpec Good(Action<RaidSpec> change = null, bool again = true)
            {
                var raid = RaidSpec.Make(Found(s1, f1, how1), how1, 2, false, new System.Random(5));
                if (change == null) return raid;
                change(raid);
                if (again) raid.WorkOut();
                return raid;
            }
            bool Taken(byte[] b, out MpTeamSpec spec) => MpTeamData.Read(b, out spec, out _, out _);
            var sound = Bytes(Good());
            Same(Taken(sound, out var got) && !got.Differs && got.Raid.Partners.Count == 2, "a sound raid refused");
            int accepted = 0, threw = 0;
            for (int n = 0; n < sound.Length; n++) { var b = new byte[n]; Buffer.BlockCopy(sound, 0, b, 0, n); try { if (Taken(b, out _)) accepted++; } catch (Exception) { threw++; } }
            Same(accepted == 0 && threw == 0, "cut-off raids: " + accepted + " taken, " + threw + " threw");
            var longer = new byte[sound.Length + 1]; Buffer.BlockCopy(sound, 0, longer, 0, sound.Length);
            Same(!Taken(longer, out _), "a raid with bytes left over taken");
            const int head = 19, poke = MpDeal.CoreBytes + 3;                    // (the frame's head; one Pokemon)
            int after = head + 2 + poke;
            foreach (var (at, value, what) in new[] { (7, 1, "a status flag"), (11, 1, "behaviour flags"), (15, 3, "a Trainer"), (head, 2, "difficulty 2"), (head + 1, 2, "Tera 2"), (after + 2, 19, "Tera type 19"),
                         (after + 13, 3, "three computer partners"), (after + 14, 94, "a partner of another class"), (after + 15, 2, "a partner's Tera 2"), (after + 15, 1, "a Terastallized partner with it off") })
            { var b = (byte[])sound.Clone(); b[at] = (byte)value; Same(!Taken(b, out _), "taken with " + what); }

            void Refused(string what, Action<RaidSpec> change, bool again = true)
            {
                byte[] b;
                try { b = Bytes(Good(change, again)); } catch (Exception e) { Same(false, what + ": the test threw " + e.GetType().Name); return; }
                Same(!Taken(b, out _), "taken with " + what);
            }
            Refused("a Bidoof behind the tear", r => r.Found = Found(399, 0, how1));
            Refused("a boss of level 74", r => r.Found = RaidBattle.Make(s1, f1, 74, 6, null));
            Refused("a boss of level 90 on Normal", r => r.Found = RaidBattle.Make(s1, f1, 90, 6, null));
            Refused("a boss without perfect IVs", r => { for (int i = 0; i < 6; i++) r.Found.ChangeTalentPower((PowerID)i, 1); });
            Refused("a trained boss", r => r.Found.ChangeEffortPower(PowerID.ATK, 8));
            Refused("a boss with a move it does not learn", r => r.Found.SetWaza(0, (WazaNo)(r.Found.HaveWaza(WazaNo.HANERU) ? 1 : 150)));
            Refused("a boss that holds a Master Ball", r => r.Found.SetItem(1));
            Refused("a fused boss", r => { r.Found = RaidBattle.Make(646, 1, 75, 6, null); });
            Refused("the same partner twice", r => r.Partners[1].TrainerType = r.Partners[0].TrainerType);
            Refused("a partner's Pokemon of somebody else", r => r.Partners[0].Poke = RaidBattle.Make(150, 0, 75, 3, null));
            Refused("a partner of level 100", r => r.Partners[0].Poke = RaidBattle.Make((int)r.Partners[0].Poke.GetMonsNo(), 0, 100, 3, Moves(r.Partners[0].Poke)));
            Refused("a partner with another move", r => r.Partners[0].Poke.SetWaza(1, (WazaNo)165));
            Refused("a partner with a Master Ball", r => r.Partners[0].Poke.SetItem(1));
            Refused("a partner that has fainted", r => r.Partners[0].Poke.SetHp(0));

            // (sound, but not what this game makes of it: no fault of the sender's, no battle either)
            void Differs(string what, Action<RaidSpec> change)
            {
                bool ok = Taken(Bytes(Good(change, false)), out var spec);
                Same(ok && spec.Differs, what + (ok ? ": not noticed" : ": refused as broken"));
            }
            Differs("more HP", r => r.Boss.HpFactor += .05f);
            Differs("fewer HP", r => r.Boss.HpFactor = .01f);
            Differs("another extra move", r => r.Boss.ExtraMove = 33);
            Differs("other moves", r => (r.Boss.Moves[0], r.Boss.Moves[1]) = (r.Boss.Moves[1], r.Boss.Moves[0]));
            Differs("a Tera type", r => r.Boss.TeraType = 9);

            threw = 0;
            for (int k = 0; k < 4000; k++)
            {
                var b = (byte[])sound.Clone();
                for (int j = 1 + rnd.Next(4); j > 0; j--) b[rnd.Next(b.Length)] = (byte)rnd.Next(256);
                try
                {
                    if (Taken(b, out var spec) && spec.Raid.Fault() is { } fault && threw++ < 3) log("raid: a changed raid taken in spite of " + fault);
                }
                catch (Exception e) { if (threw++ < 3) log("raid: a changed raid threw " + e.GetType().Name + ": " + e.Message); }
            }
            Same(threw == 0, "changed raids threw or passed: " + threw);
        }

        // ---- the lobby, and a raid that does not fit the people who said yes (outside a session: this player is slot 0)
        internal static void Frames(Action<bool, string> check, Action<string> log)
        {
            void Same(bool ok, string what) => check(ok, "raid: " + what);
            var pool = Rifts.Pool;
            var any = pool.Legends.Count > 0 ? pool.Legends : pool.Paradox.Count > 0 ? pool.Paradox : pool.Strong;      // (the original game's rifts hold no legendary ones)
            if (any.Count == 0) return;                                              // (Run has said so)
            var (species, form) = any[0];
            const RaidTable.Difficulty how = RaidTable.Difficulty.Normal;
            int level = RaidTable.Of(how).Level;
            MpTeamSide One(bool scenes, int pokemon = 1)
            {
                var s = MpTeamData.Mine(PlayerWork.playerParty.GetMemberPointer(0));
                s.Scenes = scenes; s.Tera = 0;
                while (s.Party.Count < pokemon) s.Party.Add(s.Party[0]);
                return s;
            }
            byte[] good = MpTeamData.Write(One(true)), blind = MpTeamData.Write(One(false)), two = MpTeamData.Write(One(true, 2));
            byte[] Spec(int people, bool tera = false) => Bytes(RaidSpec.Make(Found(species, form, how), how, people, tera, new System.Random(3)));
            Same(MpTeamData.Read(good, out MpTeamSide back, out _, out _) && back.Scenes && MpTeamData.Read(blind, out back, out _, out _) && !back.Scenes, "the word about the scenes got lost");

            // ---- to a player
            MpTeam.Reset();
            MpWriter F(int type, uint id = 7) => new MpWriter(8192).U8(type).U32(id);
            void Player(MpWriter w) => MpTeam.PlayerReceive(w.ToArray());
            MpWriter Asks(int leader, int t1, int t2, int foes, int of, int lv) { var w = F(22).U8(leader).U8(3).U16(t1).U16(t2).U8(foes); for (int i = 0; i < foes; i++) w.U16(of).U8(lv); return w; }
            foreach (var (w, what) in new[] { (Asks(0, form, 0, 1, species, level), "by themselves"), (Asks(255, form, 0, 1, species, level), "by nobody"), (Asks(3, 256, 0, 1, species, level), "form 256"),
                         (Asks(3, form, 4, 1, species, level), "difficulty bits 4"), (Asks(3, form, 0, 2, species, level), "two bosses"), (Asks(3, form, 0, 0, species, level), "no boss"),
                         (Asks(3, form, 0, 1, 0, level), "species 0"), (Asks(3, form, 0, 1, species, level + 1), "another level"), (Asks(3, form, 0, 1, species, level).U8(0), "bytes left over") })
            { Player(w); Same(MpTeam.Current == null, "asked with " + what); MpTeam.Reset(); }
            Player(Asks(3, form, 2, 1, species, level));
            Same(MpTeam.Current != null == PcPlatform.PcRaidFiles.Ready, "somebody near asked: " + (MpTeam.Current != null ? "taken without the scenes" : "refused with the scenes"));
            MpTeam.Reset();

            var f = MpTeam.TestHere(true, false, MpTeam.FightKind.Raid);
            foreach (var w in new[] { F(31), F(31).U8(0).U8(1).U8(2), F(31).U8(4).U8(1).U8(2), F(31).U8(1).U8(255).U8(2), F(31).U8(1).U8(1).U8(0), F(31).U8(1).U8(1).U8(5), F(31).U8(1).U8(1).U8(2).U8(0),
                         F(31, 8).U8(1).U8(1).U8(2) }) Player(w);
            Same(f.Joined == 1, "a malformed word from the lobby taken");
            Player(F(31).U8(1).U8(1).U8(3));
            Same(f.Joined == 3, "a word from the lobby refused");
            f = MpTeam.TestHere(false, false, MpTeam.FightKind.Raid);
            Player(F(31).U8(1).U8(1).U8(3));
            Same(f.Joined == 1, "a word for the starter taken by somebody else");

            MpTeam.Fight InIt() { var x = MpTeam.TestHere(false, true, MpTeam.FightKind.Raid); x.Sides[1] = One(true); return x; }
            foreach (var (side, what) in new[] { (blind, "without the scenes"), (two, "with two Pokemon") })
            { InIt(); Player(F(24).U8(1).Bytes16(side)); Same(MpTeam.Current == null, "somebody " + what + " in the raid"); }
            foreach (var (spec, what) in new[] { (Spec(3), "for three with two people"), (Spec(2, true), "with Terastallization nobody chose") })
            { InIt(); Player(F(24).U8(1).Bytes16(good)); Player(F(25).Bytes16(spec)); Same(MpTeam.Current == null, "a raid " + what); }
            InIt(); Player(F(25).Bytes16(Spec(2)));
            Same(MpTeam.Current == null, "a raid before everybody's side is there");
            f = InIt(); Player(F(24).U8(1).Bytes16(good)); Player(F(25).Bytes16(Spec(2)));
            Same(MpTeam.Current == f && f.Spec != null, "a sound raid of two refused");
            MpTeam.Reset();

            // ---- to the host
            const ulong starter = 71, guest = 72, stranger = 73;
            void Host(ulong c, MpWriter w) => MpTeam.TestHost(c, w.ToArray());
            uint Fight(int phase) { MpTeam.Reset(); return MpTeam.TestFight(starter, guest, phase, good, MpTeam.FightKind.Raid); }
            uint id = Fight(0);
            Host(guest, F(3, id).U8(4));
            Same(MpTeam.TestStrikes(guest) == 1 && MpTeam.HostFights == 1, "answer 4 taken");
            Host(guest, F(11, id)); Host(stranger, F(11, id));
            Same(MpTeam.HostFights == 1, "somebody else began the raid");
            Host(starter, F(11, id));
            Same(MpTeam.HostFights == 0, "the starter could not go on alone");
            id = Fight(0); Host(guest, F(3, id).U8(3));
            Same(MpTeam.HostFights == 0 && MpTeam.TestStrikes(guest) == 0, "without the scenes: not turned away cleanly");
            id = Fight(0); Host(guest, F(3, id).U8(1).Bytes16(blind));
            Same(MpTeam.HostFights == 0, "a yes without the scenes taken");
            id = Fight(0); Host(guest, F(3, id).U8(1).Bytes16(two));
            Same(MpTeam.HostFights == 0 && MpTeam.TestStrikes(guest) == 1, "a yes with two Pokemon taken");
            id = Fight(0); Host(guest, F(3, id).U8(1).Bytes16(good));
            Same(MpTeam.HostFights == 1, "a sound yes refused");
            Host(guest, F(4, id).Bytes16(Spec(2)));
            Same(MpTeam.HostFights == 1, "a raid from somebody who did not start it");
            Host(starter, F(4, id).Bytes16(Spec(3)));
            Same(MpTeam.HostFights == 0 && MpTeam.TestStrikes(starter) == 1, "a raid for three with two people taken");
            id = Fight(1); Host(starter, F(4, id).Bytes16(Spec(2)));
            Same(MpTeam.HostFights == 1 && MpTeam.TestStrikes(starter) == 0, "a sound raid refused by the host");
            MpTeam.Reset();
            MpWriter Offer(int t1, int t2, int lv, byte[] side) => new MpWriter(8192).U8(2).U8(3).U16(t1).U16(t2).U8(1).U16(species).U8(lv).Bytes16(side);
            foreach (var (w, what) in new[] { (Offer(256, 0, level, good), "form 256"), (Offer(form, 4, level, good), "difficulty bits 4"), (Offer(form, 0, 100, good), "level 100"), (Offer(form, 0, level, two), "two Pokemon") })
            { MpTeam.TestRates(); Host(starter, w); Same(MpTeam.TestStrikes(starter) == 1, "an offer with " + what + " taken"); }
            MpTeam.TestRates();
            for (int i = 0; i < 9; i++) Host(starter, Offer(form, 2, level, good));
            Same(MpTeam.TestStrikes(starter) == 0 && MpTeam.HostFights == 0, "asking often is no fault, and no fight without anybody near");
            MpTeam.Reset();
            log("raid: lobby, sides and raids for the people in it checked");
        }

        static int[] Moves(PokemonParam p) => new[] { (int)p.GetWazaNo(0), (int)p.GetWazaNo(1), (int)p.GetWazaNo(2), (int)p.GetWazaNo(3) };
    }
}
#endif
