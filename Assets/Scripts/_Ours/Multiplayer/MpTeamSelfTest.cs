#if !SWITCH
// The self-test of the team battle messages (MpSelfTest runs it): what a side and the foes may look like, and malformed input for every
// message in both directions. docs/MULTIPLAYER_SECURITY.md "Team battles".
using System;
using Pml;
using Pml.PokePara;
using Dpr.Battle.Logic;

namespace Udpr.Multiplayer
{
    public static class MpTeamSelfTest
    {
        internal static void Run(Action<bool, string> check, System.Random rnd, Action<string> log)
        {
            void Same(bool ok, string what) => check(ok, "team: " + what);
            if (GameData.DataManager.TrainerTable == null || PlayerWork.playerParty == null || PlayerWork.playerParty.GetMemberCount() == 0) { log("team: no game loaded, skipped"); return; }

            // ---- a side
            var mine = MpTeamData.Mine();
            var side = MpTeamData.Write(mine);
            Same(side.Length <= MpTeamData.MaxSide, "a side of " + side.Length + " bytes");
            Same(MpTeamData.Read(side, out MpTeamSide back, out var why, out var lack) && lack == MpLack.None, "own side refused: " + why + " " + lack);
            if (back != null)
            {
                Same(back.Name == mine.Name && back.TrainerId == mine.TrainerId && back.Party.Count == mine.Party.Count && back.DexCaught == mine.DexCaught, "own side came back different");
                for (int i = 0; i < back.Party.Count; i++)
                    Same(back.Party[i].GetMonsNo() == mine.Party[i].GetMonsNo() && back.Party[i].GetHp() == mine.Party[i].GetHp() && back.Party[i].GetExp() == mine.Party[i].GetExp(), "own Pokemon " + i + " came back different");
            }
            bool Side(byte[] b) => MpTeamData.Read(b, out MpTeamSide _, out _, out _);
            int accepted = 0, threw = 0;
            for (int n = 0; n < side.Length; n++) { var b = new byte[n]; Buffer.BlockCopy(side, 0, b, 0, n); try { if (Side(b)) accepted++; } catch (Exception) { threw++; } }
            Same(accepted == 0 && threw == 0, "cut-off sides: " + accepted + " taken, " + threw + " threw");
            var longer = new byte[side.Length + 1]; Buffer.BlockCopy(side, 0, longer, 0, side.Length);
            Same(!Side(longer) && !Side(null) && !Side(new byte[MpTeamData.MaxSide + 1]), "a side with bytes left over, none, or too big taken");
            int name = 4 + 1 + System.Text.Encoding.UTF8.GetByteCount(mine.Name);        // (offset of the byte after the name)
            byte[] With(byte[] of, int at, int value) { var b = (byte[])of.Clone(); b[at] = (byte)value; return b; }
            foreach (var (at, value, what) in new[] { (name, 2, "sex 2"), (name + 1, 0, "language 0"), (name + 1, 6, "language 6"), (name + 1, 11, "language 11"), (name + 3, 16, "body 16"), (name + 4, 2, "hat 2"),
                         (name + 5, 2, "shoes 2"), (name + 6, 101, "follow level 101"), (name + 7, 255, "capture cap 255"), (name + 8, 101, "level cap 101"), (name + 9, 101, "badge cap 101"), (name + 10, 200, "run cap 200"), (name + 13, 255, "more species than there are"),
                         (name + 14, 161, "a Pokedex too long"), (name + 15 + mine.Dex.Length, 22, "Tera choice 22"), (name + 15 + mine.Dex.Length, 255, "Tera choice 255"),
                         (name + 16 + mine.Dex.Length, 0, "nobody"), (name + 16 + mine.Dex.Length, 7, "seven Pokemon"), (5, 7, "a control character in the name") })
                Same(!Side(With(side, at, value)), "a side with " + what + " taken");
            var status = With(With(side, side.Length - 1, 200), side.Length - 1, 200);
            Same(!Side(status), "status 200 taken");
            var hp = (byte[])side.Clone(); hp[side.Length - 3] = 255; hp[side.Length - 2] = 255;
            Same(!Side(hp), "HP 65535 taken");
            threw = 0;
            for (int k = 0; k < 4000; k++)
            {
                var b = (byte[])side.Clone();
                for (int j = 1 + rnd.Next(4); j > 0; j--) b[rnd.Next(b.Length)] = (byte)rnd.Next(256);
                try
                {
                    if (MpTeamData.Read(b, out MpTeamSide s, out _, out var l) && l == MpLack.None)
                        foreach (var p in s.Party) if (p.GetHp() > p.GetMaxHp() || p.GetLevel() > 100 || p.GetSick() >= Sick.MAX) threw += 1000;
                }
                catch (Exception e) { if (threw++ < 3) log("team: a changed side threw " + e.GetType().Name + ": " + e.Message); }
            }
            Same(threw == 0, "changed sides threw or passed out of range: " + threw);

            // ---- the Tera type a Pokemon has of its own (TeraTypeRecord): it travels with the 328 bytes; four bytes that are not sound are no
            // reason to refuse it, they count as nothing stored, and no type comes out that a table does not have
            Same(Side(With(side, name + 15 + mine.Dex.Length, NatDex.TeraBattle.OwnType)), "a side with each Pokemon's own Tera type refused");
            {
                int last = side.Length - 3 - MpDeal.CoreBytes, wrong = 0, taken = 0, tried = 0;
                var record = new byte[MpDeal.CoreBytes];
                Buffer.BlockCopy(side, last, record, 0, record.Length);
                int plain = NatDex.TeraTypes.Of(mine.Party[mine.Party.Count - 1]);
                PokemonParam Trip(byte[] four)
                {
                    var b = (byte[])side.Clone();
                    Buffer.BlockCopy(NatDex.TeraTypeRecord.With(record, four), 0, b, last, record.Length);
                    return MpTeamData.Read(b, out MpTeamSide s, out _, out var l) && l == MpLack.None ? s.Party[s.Party.Count - 1] : null;
                }
                void Bad(params byte[] four)
                {
                    tried++;
                    if (NatDex.TeraTypeRecord.Read(four[0], four[1], four[2], four[3]).State == NatDex.TeraTypeRecord.State.Stored) return;
                    try { var p = Trip(four); if (p == null) wrong++; else if (NatDex.TeraTypes.Of(p) != NatDex.TeraTypes.Fallback(p)) taken++; }
                    catch (Exception) { wrong++; }
                }
                var good = new byte[4];
                foreach (int type in new[] { 0, 9, 17, NatDex.TeraBattle.Stellar })
                {
                    NatDex.TeraTypeRecord.Write(good, type, 3);
                    var p = Trip(good);
                    Same(p != null && NatDex.TeraTypes.Of(p) == (Lumi.LumiMode.On && NatDex.TeraTypes.CanChange(p) ? type : plain), "a Pokemon with the Tera type " + type + " came back with " + (p == null ? -2 : NatDex.TeraTypes.Of(p)));
                }
                for (int at = 0; at < 4; at++)
                    for (int v = 0; v < 256; v++) { var four = (byte[])good.Clone(); four[at] = (byte)v; Bad(four); }
                Bad(255, 255, 255, 255); Bad(1, 1, 0, 0); Bad(0, 0, 0, 1);
                Same(wrong == 0 && taken == 0, tried + " Pokemon with other bytes there: " + wrong + " refused or threw, " + taken + " with a type of theirs");
            }

            // ---- the foes
            var wild = new MpTeamSpec { Kind = MpTeam.FightKind.Wild, Arena = (byte)GameManager.arenaInfo.ArenaData[0].ArenaID };
            foreach (var foe in wild.Foes) foe.Add(new PokemonParam(MonsNo.BIPPA, 4, 0));
            var spec = MpTeamData.Write(wild);
            bool Spec(byte[] b) => MpTeamData.Read(b, out MpTeamSpec _, out _, out _);
            Same(MpTeamData.Read(spec, out MpTeamSpec got, out why, out lack) && lack == MpLack.None && got.Foes[1].Count == 1 && got.Foes[1][0].GetMonsNo() == MonsNo.BIPPA, "two wild Pokemon refused: " + why + " " + lack);
            accepted = threw = 0;
            for (int n = 0; n < spec.Length; n++) { var b = new byte[n]; Buffer.BlockCopy(spec, 0, b, 0, n); try { if (Spec(b)) accepted++; } catch (Exception) { threw++; } }
            Same(accepted == 0 && threw == 0, "cut-off foes: " + accepted + " taken, " + threw + " threw");
            foreach (var (at, value, what) in new[] { (0, 0, "kind 0"), (0, 3, "kind 3"), (1, 255, "arena 255"), (2, 255, "weather 255"), (4, 255, "effect 65280"), (6, 9, "battle effect 2304"), (8, 8, "a legendary's flag"),
                         (10, 1, "an unknown flag"), (13, 1, "more behaviour flags than there are"), (15, 5, "a Trainer in a wild battle"), (19, 0, "no foe"), (19, 2, "two foes on one side") })
                Same(!Spec(With(spec, at, value)), "foes with " + what + " taken");
            wild.Kind = MpTeam.FightKind.Trainer;
            Same(!Spec(MpTeamData.Write(wild)), "a Trainer battle without a Trainer taken");
            foreach (var (type, what) in new[] { (Dpr.Trainer.TrainerTypeGroup.LEADER, "a Gym Leader"), (Dpr.Trainer.TrainerTypeGroup.CHAMPION, "the Champion") })
            {
                int id = FindTrainer(type);
                if (id == 0) continue;
                wild.Trainer1 = wild.Trainer2 = (ushort)id;
                Same(!Spec(MpTeamData.Write(wild)), what + " taken as a shared battle");
            }
            wild.Kind = MpTeam.FightKind.Wild; wild.Trainer1 = wild.Trainer2 = 0;
            wild.Foes[0][0].SetHp(0);
            Same(!Spec(MpTeamData.Write(wild)), "a fainted foe taken");
            threw = 0;
            for (int k = 0; k < 4000; k++)
            {
                var b = (byte[])spec.Clone();
                for (int j = 1 + rnd.Next(4); j > 0; j--) b[rnd.Next(b.Length)] = (byte)rnd.Next(256);
                try { Spec(b); } catch (Exception e) { if (threw++ < 3) log("team: changed foes threw " + e.GetType().Name + ": " + e.Message); }
            }
            Same(threw == 0, "changed foes threw: " + threw);
            MpRaidSelfTest.Run(check, rnd, log);

            if (MpSession.Current != null) { log("team: data checked (in a session: no frames)"); return; }

            // ---- frames to a player
            threw = 0;
            void Player(byte[] b) { try { MpTeam.PlayerReceive(b); } catch (Exception e) { if (threw++ < 3) log("team: a player frame threw " + e.GetType().Name + ": " + e.Message); } }
            MpWriter F(int type, uint id = 7) => new MpWriter(8192).U8(type).U32(id);
            MpTeam.Reset();
            foreach (var bad in new[] { new byte[0], new byte[] { 20 }, new byte[] { 20, 1, 0, 0, 5, 0, 1, 2, 3, 4 }, new byte[] { 20, 1, 0, 0, 2, 0, 0 }, new byte[] { 20, 1, 0, 0, 2, 0, 255 }, new byte[] { 20, 9, 0, 0, 2, 0, 1 },
                         new byte[] { 20, 1, 0, 5, 2, 0, 1 }, new byte[] { 20, 1, 0, 0, 2, 0, 1, 0 } })
                Player(bad);
            Same(!MpTeam.InTeam, "a malformed member list taken");
            Player(new MpWriter(64).U8(22).U32(7).U8(1).U8(1).U16(0).U16(0).U8(1).U16(399).U8(3).ToArray());
            Same(MpTeam.Current == null, "asked by somebody outside the team");
            var f = MpTeam.TestHere(false, false); 
            foreach (var bad in new[] { F(23).ToArray(), F(23).Raw(new byte[] { 48, 48, 48, 48 }).U8(1).U8(1).ToArray(), F(23).Raw(new byte[] { 48, 48, 48, 48 }).U8(5).U8(0).U8(1).U8(2).U8(3).U8(4).ToArray(),
                         F(23).Raw(Letters()).U8(2).U8(1).U8(0).ToArray(), F(23).Raw(Digits()).U8(2).U8(1).U8(1).ToArray(), F(23).Raw(Digits()).U8(2).U8(0).U8(1).ToArray(), F(23).Raw(Digits()).U8(2).U8(1).U8(2).ToArray(),
                         F(23).Raw(Digits()).U8(2).U8(1).U8(0).U8(0).ToArray(), F(23, 8).Raw(Digits()).U8(2).U8(1).U8(0).ToArray(), F(26).ToArray(), F(27).ToArray(), F(28).U8(3).U8(0).ToArray(), F(24).U8(1).Bytes16(side).ToArray(), F(25).Bytes16(spec).ToArray() })
                Player(bad);
            Same(MpTeam.Current == f && f.Code == null && f.Sides == null && f.Spec == null && !f.Go && !f.Began, "a malformed or early frame changed the fight");
            f = MpTeam.TestHere(false, true);
            foreach (var bad in new[] { F(24).U8(9).Bytes16(side).ToArray(), F(24).U8(0).Bytes16(side).ToArray(), F(24).U8(1).Bytes16(side).U8(0).ToArray(), F(27).ToArray(), F(29).U8(1).U8(0).U16(1).U16(0).U16(0).U16(0).ToArray(), F(30).U16(17).ToArray(), F(30).U8(1).ToArray() })
                Player(bad);
            Same(MpTeam.Current == f && f.Sides[0] == null && f.Sides[1] == null && !f.Began, "a side of nobody, a begin before all is there, or an early item taken");
            Player(F(24).U8(1).Bytes16(With(side, name, 2)).ToArray());
            Same(MpTeam.Current == null, "a broken side did not stop the fight");
            f = MpTeam.TestHere(false, true);
            Player(F(25).Bytes16(With(spec, 0, 3)).ToArray());
            Same(MpTeam.Current == null, "broken foes did not stop the fight");
            f = MpTeam.TestHere(false, true);
            Player(F(24).U8(1).Bytes16(side).ToArray()); Player(F(25).Bytes16(spec).ToArray());
            Same(f.Sides[0] != null && f.Spec != null, "a sound side or sound foes refused");
            for (int k = 0; k < 4000; k++)
            {
                if (k % 50 == 0) MpTeam.TestHere(k % 100 == 0, k % 200 < 100);
                var b = new byte[rnd.Next(0, 60)]; rnd.NextBytes(b);
                if (b.Length > 0) { b[0] = (byte)(20 + rnd.Next(13)); if (b[0] == 23) b[0] = 24; }       // (a list that happened to be right would make a room)
                if (b.Length > 4 && rnd.Next(2) == 0) { b[1] = 7; b[2] = b[3] = b[4] = 0; }
                Player(b);
            }
            Same(threw == 0, "player frames threw: " + threw);
            MpTeam.Reset();

            // ---- frames to the host
            threw = 0;
            void Host(ulong c, byte[] b) { try { MpTeam.TestHost(c, b); } catch (Exception e) { if (threw++ < 3) log("team: a host frame threw " + e.GetType().Name + ": " + e.Message); } }
            const ulong leader = 71, other = 72, stranger = 73;
            int Strikes(ulong c, byte[] b) { MpTeam.TestRates(); Host(c, b); return MpTeam.TestStrikes(c); }
            uint id2 = MpTeam.TestFight(leader, other, 0, side);
            foreach (var (b, what) in new[] { (new byte[0], "empty"), (new byte[] { 1, 0 }, "leave with more"), (new byte[] { 2 }, "short offer"), (new MpWriter(64).U8(2).U8(1).U16(0).U16(0).U8(0).ToArray(), "offer without foes"),
                         (new MpWriter(8192).U8(2).U8(1).U16(0).U16(0).U8(1).U16(0).U8(3).Bytes16(side).ToArray(), "offer of species 0"), (new MpWriter(8192).U8(2).U8(1).U16(0).U16(0).U8(1).U16(399).U8(101).Bytes16(side).ToArray(), "offer of level 101"),
                         (new MpWriter(8192).U8(2).U8(1).U16(3).U16(3).U8(1).U16(399).U8(3).Bytes16(side).ToArray(), "wild offer with a Trainer"), (new MpWriter(8192).U8(2).U8(9).U16(0).U16(0).U8(1).U16(399).U8(3).Bytes16(side).ToArray(), "offer of kind 9"),
                         (new MpWriter(8192).U8(2).U8(1).U16(0).U16(0).U8(1).U16(399).U8(3).Bytes16(With(side, name, 2)).ToArray(), "offer with a broken side"), (F(3, id2).U8(9).ToArray(), "answer 9"), (F(3, id2).U8(1).ToArray(), "yes without a side"),
                         (F(3, id2).U8(0).U8(0).ToArray(), "answer with more"), (F(4, id2).U8(0).ToArray(), "short foes"), (F(5, id2).U8(0).ToArray(), "ready with more"), (F(6, id2).Bytes16(new byte[3]).ToArray(), "short sums"),
                         (F(7, id2).U8(99).ToArray(), "stop 99"), (F(8, id2).U8(6).Raw(new byte[8]).ToArray(), "learnt by Pokemon 6"), (F(8, id2).U8(0).Raw(new byte[7]).ToArray(), "learnt cut off"), (F(9, id2).U8(1).ToArray(), "short item"),
                         (F(10, id2).U8(0).ToArray(), "done with more"), (F(11, id2).U8(0).ToArray(), "begin with more"), (F(12, id2).ToArray(), "type 12"), (F(200, id2).ToArray(), "type 200") })
                Same(Strikes(other, b) == 1, "the host took: " + what);
            Same(MpTeam.HostFights == 1, "malformed frames ended a fight");
            // sound frames at the wrong time or from the wrong person: no strike, no effect
            foreach (var b in new[] { F(4, id2).Bytes16(spec).ToArray(), F(5, id2).ToArray(), F(8, id2).U8(0).Raw(new byte[8]).ToArray(), F(9, id2).U8(1).U16(17).ToArray(), F(10, id2).ToArray() })
                { Host(stranger, b); Host(leader, b); }
            foreach (var b in new[] { F(3, id2).U8(0).ToArray(), F(7, id2).U8(2).ToArray() }) Host(stranger, b);
            Same(MpTeam.HostFights == 1, "a stranger, or a frame out of its time, ended a fight");
            // a yes with a broken side counts as no: nobody joined
            MpTeam.TestRates();
            Host(other, F(3, id2).U8(1).Bytes16(With(side, name, 2)).ToArray());
            Same(MpTeam.HostFights == 0 && MpTeam.TestStrikes(other) == 1, "a broken side joined");
            uint id3 = MpTeam.TestFight(leader, other, 1, side);
            Host(other, F(4, id3).Bytes16(spec).ToArray());
            Same(MpTeam.HostFights == 1, "foes from somebody who does not lead ended the fight");
            Host(leader, F(4, id3).Bytes16(With(spec, 0, 3)).ToArray());
            Same(MpTeam.HostFights == 0, "broken foes did not stop the fight");
            uint id4 = MpTeam.TestFight(leader, other, 2, side);
            Host(other, F(7, id4).U8(2).ToArray()); Host(stranger, F(10, id4).ToArray()); Host(leader, F(10, id4).ToArray()); Host(leader, F(10, id4).ToArray());
            Same(MpTeam.HostFights == 1, "a running battle was stopped or finished by one person");
            Host(other, F(10, id4).ToArray());
            Same(MpTeam.HostFights == 0, "a finished battle stayed");
            // too fast
            MpTeam.TestRates();
            for (int k = 0; k < 130; k++) Host(other, new byte[] { 1 });
            Same(MpTeam.TestStrikes(other) == 10, "leaving 130 times: " + MpTeam.TestStrikes(other) + " strikes");
            for (int k = 0; k < 6000; k++)
            {
                if (k % 100 == 0) { MpTeam.Reset(); MpTeam.TestFight(leader, other, k / 100 % 3, side, k / 300 % 2 == 0 ? MpTeam.FightKind.Wild : MpTeam.FightKind.Raid); }
                var b = new byte[rnd.Next(0, 200)]; rnd.NextBytes(b);
                if (b.Length > 0) b[0] = (byte)(1 + rnd.Next(13));
                Host(rnd.Next(2) == 0 ? leader : other, b);
            }
            Same(threw == 0, "host frames threw: " + threw);
            MpTeam.Reset();
            MpRaidSelfTest.Frames(check, log);
            log("team: sides, foes and frames checked");
        }

        static byte[] Digits() { var b = new byte[MpDeal.CodeLength]; for (int i = 0; i < b.Length; i++) b[i] = 48; return b; }
        static byte[] Letters() { var b = Digits(); b[1] = 65; return b; }

        static int FindTrainer(Dpr.Trainer.TrainerTypeGroup group)
        {
            var t = GameData.DataManager.TrainerTable;
            for (int i = 1; i < t.TrainerData.Length; i++)
            {
                int type = (int)t.TrainerData[i].TypeID;
                if (type >= 0 && type < t.TrainerType.Length && t.TrainerType[type].Group == (int)group) return i;
            }
            return 0;
        }
    }
}
#endif
