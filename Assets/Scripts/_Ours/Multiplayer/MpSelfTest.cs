#if !SWITCH
// Multiplayer: checks of the session layer's parsers and keys with bad input (docs/MULTIPLAYER_SECURITY.md rule 8), and the
// tampered join requests a test joiner can send (PcTest: mpselftest, mpjoin ... tamper=<kind>).
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace Udpr.Multiplayer
{
    public static class MpSelfTest
    {
        public static readonly string[] TamperKinds =
            { "garbage", "truncated", "oversize", "trailing", "version", "game", "badsig", "otherkey", "nonce", "nomac", "name", "empty" };

        /// <summary>The join request made wrong in one way (a test joiner; every one must be refused).</summary>
        public static byte[] Tamper(string kind, MpProtocol.Join j, byte[] certHash, MpIdentity me)
        {
            var rnd = new Random(1234);
            byte[] Resign(MpProtocol.Join x) { x.Signature = me.Sign(MpProtocol.SignedPart(x, certHash)); return MpProtocol.Write(x); }
            switch (kind)
            {
                case "garbage": { var b = new byte[300]; rnd.NextBytes(b); return b; }
                case "empty": return Array.Empty<byte>();
                case "truncated": { var b = MpProtocol.Write(j); Array.Resize(ref b, b.Length - 10); return b; }
                case "oversize": { var b = MpProtocol.Write(j); Array.Resize(ref b, MpProtocol.MaxJoinBytes + 100); return b; }
                case "trailing": { var b = MpProtocol.Write(j); Array.Resize(ref b, b.Length + 1); return b; }
                case "version": { var b = MpProtocol.Write(j); b[4] = 99; return b; }
                case "game": j.GameId = "other-game"; return Resign(j);
                case "badsig": { j.Signature[10] ^= 0x40; return MpProtocol.Write(j); }
                case "otherkey":
                    using (var other = MpIdentityForTests())
                    { j.Signature = other.Sign(MpProtocol.SignedPart(j, certHash)); return MpProtocol.Write(j); }
                case "nonce": { var n = new byte[MpProtocol.NonceSize]; rnd.NextBytes(n); j.Nonce = n; return Resign(j); }
                case "nomac":
                    // (only a password-protected host refuses a request without a MAC; a joiner with no MAC for an open host is a
                    // valid one, so the request is sent as it is and the test does not apply)
                    if (j.Mac == null) { UnityEngine.Debug.Log("[MpSelfTest] nomac does not apply: the host has no password"); return MpProtocol.Write(j); }
                    j.Mac = null; return Resign(j);
                case "name": j.Name = "Ev\u202Eil<b>"; return Resign(j);
                default: throw new ArgumentException("tamper kinds: " + string.Join(" ", TamperKinds));
            }
        }

        static MpIdentity MpIdentityForTests()
        {
            string dir = Path.Combine(Path.GetTempPath(), "lustre-mp-selftest-" + Guid.NewGuid().ToString("N"));
            string keep = null;
            try
            {
                // a second identity in a file of its own, then back to this player's
                MpIdentity.UseFile(Path.Combine(dir, "other.key"));
                var other = MpIdentity.Mine;
                MpIdentity.UseFile(keep);
                return other;
            }
            finally { try { Directory.Delete(dir, true); } catch (Exception) { } }
        }

        // ------------------------------------------------------------------ offline checks

        /// <summary>Runs every check; returns the failures (empty = all passed). log gets one line per check group.</summary>
        public static List<string> Run(Action<string> log)
        {
            var fails = new List<string>();
            void Check(bool ok, string what) { if (!ok) fails.Add(what); }
            var rnd = new Random(42);

            // text
            Check(MpText.Clean("Ash\u0000\u0007 \u202Ekid", 12) == "Ash kid", "Clean: control + bidi");
            Check(MpText.Clean("abcdefghijklmnop", 12).Length == 12, "Clean: length");
            // (a pair is kept or dropped whole, and a lone half never survives; built from char codes: IL2CPP keeps string
            // literals as UTF-8, where a lone half cannot exist - it arrives as U+FFFD)
            string pair = MpText.Clean(new string(new[] { (char)0xD840, (char)0xDC00, (char)0xD83D }), 12);
            Check(pair == new string(new[] { (char)0xD840, (char)0xDC00 }) || pair == "", "Clean: pair whole or gone, lone half dropped (" + pair.Length + ")");
            Check(MpText.Clean("a\u200Bb\u2066c", 12) == "abc", "Clean: zero-width + isolates");
            Check(MpText.Clean("ABCDEFGHIJ K", 12) == "ABCDEFGHIJ K" && MpText.Clean("ABCDEFGHIJK L", 12) == "ABCDEFGHIJK", "Clean: separator and character fit together");
            Check(!MpText.Show("</noparse><b>x").Contains("</noparse><b>"), "Show: cannot close noparse");
            log("text ok so far: " + (fails.Count == 0));

            // join code
            var hash = new byte[32]; rnd.NextBytes(hash);
            string code = MpJoinCode.Make("192.168.1.20", 7777, hash);
            Check(MpJoinCode.TryParse(code, out var ad, out var pt, out var fp) && ad == "192.168.1.20" && pt == 7777 && MpJoinCode.Matches(fp, hash), "code round trip");
            Check(MpJoinCode.TryParse(code.ToLowerInvariant(), out _, out _, out _), "code: lower case");
            foreach (var bad in new[] { "", "x", "1.2.3.4:7777", "1.2.3.4:80/" + code.Split('/')[1], "1.2.3.4:7777/ABC", "a b:7777/" + code.Split('/')[1],
                     "1.2.3.4:7777/" + code.Split('/')[1] + "A", "-bad.host:7777/" + code.Split('/')[1], "1.2.3.4:99999/" + code.Split('/')[1],
                     "1.2.3.4:7777/" + code.Split('/')[1].Replace(code.Split('/')[1][0], 'I') })
                Check(!MpJoinCode.TryParse(bad, out _, out _, out _), "code refused: '" + bad + "'");
            var other = (byte[])hash.Clone(); other[3] ^= 1;
            Check(!MpJoinCode.Matches(fp, other), "code: other certificate refused");

            // identity
            string dir = Path.Combine(Path.GetTempPath(), "lustre-mp-selftest-" + Guid.NewGuid().ToString("N"));
            try
            {
                MpIdentity.UseFile(Path.Combine(dir, "identity.key"));
                var me = MpIdentity.Mine;
                var msg = Encoding.ASCII.GetBytes("hello");
                var sig = me.Sign(msg);
                Check(MpIdentity.Verify(me.KeyType, me.PublicKey, msg, sig), "identity: verify");
                var bad = (byte[])sig.Clone(); bad[0] ^= 1;
                Check(!MpIdentity.Verify(me.KeyType, me.PublicKey, msg, bad), "identity: tampered signature");
                Check(!MpIdentity.Verify(me.KeyType, me.PublicKey, Encoding.ASCII.GetBytes("hellO"), sig), "identity: tampered message");
                Check(!MpIdentity.Verify(3, me.PublicKey, msg, sig), "identity: unknown key type");
                var junkKey = new byte[65]; junkKey[0] = 4; rnd.NextBytes(junkKey); junkKey[0] = 4;
                Check(!MpIdentity.Verify(MpIdentity.P256, junkKey, msg, new byte[64]), "identity: off-curve key");
                string id = me.Id;
                MpIdentity.UseFile(Path.Combine(dir, "identity.key"));
                Check(MpIdentity.Mine.Id == id, "identity: same after reading back");
                File.WriteAllText(Path.Combine(dir, "identity.key"), "udpr-identity-v1 p256 AAAA BBBB CCCC\n");
                MpIdentity.UseFile(Path.Combine(dir, "identity.key"));
                Check(MpIdentity.Mine.Id != id, "identity: a broken file is replaced");
                log("identity " + MpIdentity.Short(id) + " type " + me.KeyType);

                // known players
                MpKnownPlayers.UseFile(Path.Combine(dir, "known.txt"));
                MpKnownPlayers.Allow(id, "Lucas");
                MpKnownPlayers.UseFile(Path.Combine(dir, "known.txt"));
                Check(MpKnownPlayers.IsAllowed(id) && !MpKnownPlayers.IsBlocked(id), "known: allowed after reading back");
                File.AppendAllText(Path.Combine(dir, "known.txt"), "allow nothex 2026-01-01 AAAA\nallow " + new string('a', 64) + " 2026-13-01 AAAA\nblock\n"
                    + "allow " + new string('b', 64) + " 2026-01-01 " + new string('A', 200) + "\n");
                MpKnownPlayers.UseFile(Path.Combine(dir, "known.txt"));
                Check(MpKnownPlayers.All.Count == 1, "known: bad lines skipped (" + MpKnownPlayers.All.Count + ")");
                MpKnownPlayers.Block(id, "Lucas");
                Check(MpKnownPlayers.IsBlocked(id) && !MpKnownPlayers.IsAllowed(id), "known: blocked");
                Check(MpKnownPlayers.Remove(id) && !MpKnownPlayers.IsBlocked(id), "known: removed");

                // profiles: settings round trip, the password never in the file, at most 10, names unique, bad lines skipped
                string pf = Path.Combine(dir, "profiles.txt");
                MpProfiles.UseFile(pf);
                var hs = new MpHostSettings { Name = "Room <b>", Port = 7900, Lan = false, Cheats = true, Boosts = false, MaxPlayers = 4 };
                hs.SetPassword("correct horse");
                MpProfiles.SaveCurrent(hs);
                for (int i = 0; i < 12; i++) MpProfiles.Add("P" + i, hs);
                Check(!MpProfiles.Add("P3", hs) && MpProfiles.All.Count == MpProfiles.MaxProfiles, "profiles: at most 10, names unique");
                Check(!File.ReadAllText(pf).Contains("correct horse"), "profiles: no password text in the file");
                File.AppendAllText(pf, "profile AAAA name=x port=1 lan=1 cheats=0 boosts=1 players=8 pw=-\ncurrent junk\nprofile\n");
                MpProfiles.UseFile(pf);
                var back = MpProfiles.Current;
                Check(back.SameAs(hs) && back.Name == "Room <b>" && back.Port == 7900 && !back.Lan && back.Cheats && !back.Boosts && back.MaxPlayers == 4,
                    "profiles: current read back");
                Check(MpProtocol.FixedTimeEquals(back.PasswordKey, MpHostSettings.KeyOf("correct horse", back.PasswordSalt)), "profiles: the key matches the password");
                Check(MpProfiles.All.Count == MpProfiles.MaxProfiles, "profiles: bad lines skipped (" + MpProfiles.All.Count + ")");
                Check(MpProfiles.Rename(0, "Renamed") && !MpProfiles.Rename(1, "Renamed"), "profiles: rename, not onto a taken name");
                MpProfiles.Delete(0);
                Check(MpProfiles.All.Count == MpProfiles.MaxProfiles - 1 && MpProfiles.Add("New", new MpHostSettings()), "profiles: delete makes room");
                Check(MpHostSettings.Parse("current name= port=80 lan=1 cheats=0 boosts=1 players=8 pw=-".Split(' '), 1) == null
                      && MpHostSettings.Parse("current name= port=7777 lan=1 cheats=0 boosts=1 players=17 pw=-".Split(' '), 1) == null
                      && MpHostSettings.Parse("current name= port=7777 lan=1 cheats=0 boosts=1 players=8 pw=-".Split(' '), 1) != null,
                    "profiles: port and player count ranges");
                log("profiles ok so far: " + (fails.Count == 0));
            }
            finally
            {
                MpIdentity.UseFile(null);
                MpKnownPlayers.UseFile(null);
                MpProfiles.UseFile(null);
                try { Directory.Delete(dir, true); } catch (Exception) { }
            }

            // parsers: a good message, then every truncation, extension and random corruption must parse or be refused - never
            // throw
            var j = new MpProtocol.Join
            {
                ProtocolVersion = MpProtocol.Version, GameId = "vanilla", Name = "Lucas", Look = new byte[4], KeyType = MpIdentity.P256,
                PublicKey = new byte[65], Nonce = new byte[32], Mac = new byte[32], Signature = new byte[64],
                UsedCheats = true, Rules = new List<MpRules.Value> { new MpRules.Value { Key = "cheat.catch", Index = 1 }, new MpRules.Value { Key = "roaming", Index = 2 } },
            };
            j.PublicKey[0] = 4;
            var good = MpProtocol.Write(j);
            Check(MpProtocol.ParseJoin(good, out _) != null, "join: good parses");
            var beacon = MpProtocol.Write(new MpProtocol.Beacon { GameId = "vanilla", SessionName = "Room", Players = 1, Max = 8, Port = 7777, CertSha256 = new byte[32] });
            Check(MpProtocol.ParseBeacon(beacon, beacon.Length) != null, "beacon: good parses");
            var reply = MpProtocol.Write(new MpProtocol.CertReply { Password = true, Nonce = new byte[32], Salt = new byte[16], Cert = new byte[700] });
            Check(MpProtocol.ParseCertReply(reply, reply.Length) != null, "cert reply: good parses");
            var info = MpProtocol.Write(new MpProtocol.Info
            {
                GameId = "vanilla", Content = new List<MpContent.Part> { new MpContent.Part { Id = "vanilla", Version = "" }, new MpContent.Part { Id = "music", Version = "1.0" } },
                Policy = new MpRules.Policy { Cheats = false, Boosts = true }, Match = new List<MpRules.Value> { new MpRules.Value { Key = "roaming", Index = 1 } },
            });
            Check(MpProtocol.ParseInfo(info, info.Length) != null, "info: good parses");
            var req = MpProtocol.CertRequest();
            Check(MpProtocol.IsCertRequest(req, req.Length), "cert request: good");
            int thrown = 0, accepted = 0, tries = 0;
            foreach (var (name, msg, parse) in new (string, byte[], Func<byte[], bool>)[]
            {
                ("join", good, b => MpProtocol.ParseJoin(b, out _) != null),
                ("beacon", beacon, b => MpProtocol.ParseBeacon(b, b.Length) != null),
                ("cert reply", reply, b => MpProtocol.ParseCertReply(b, b.Length) != null),
                ("cert request", req, b => MpProtocol.IsCertRequest(b, b.Length)),
                ("info", info, b => MpProtocol.ParseInfo(b, b.Length) != null),
            })
            {
                var variants = new List<byte[]>();
                for (int n = 0; n < msg.Length; n++) { var b = new byte[n]; Buffer.BlockCopy(msg, 0, b, 0, n); variants.Add(b); }
                for (int extra = 1; extra < 4; extra++) { var b = new byte[msg.Length + extra]; Buffer.BlockCopy(msg, 0, b, 0, msg.Length); variants.Add(b); }
                for (int k = 0; k < 3000; k++)
                {
                    var b = (byte[])msg.Clone();
                    int flips = 1 + rnd.Next(4);
                    for (int f = 0; f < flips; f++) b[rnd.Next(b.Length)] = (byte)rnd.Next(256);
                    variants.Add(b);
                }
                for (int k = 0; k < 500; k++) { var b = new byte[rnd.Next(1, 1500)]; rnd.NextBytes(b); variants.Add(b); }
                int ok = 0;
                foreach (var v in variants)
                {
                    tries++;
                    try { if (parse(v)) ok++; }
                    catch (Exception e) { thrown++; if (thrown < 5) fails.Add(name + " threw " + e.GetType().Name + ": " + e.Message); }
                }
                // (truncated or extended copies must never parse; corrupted ones may, when only a value inside a field changed)
                int lenBad = 0;
                for (int i = 0; i < msg.Length + 3; i++) { try { if (parse(variants[i])) lenBad++; } catch (Exception) { } }
                Check(lenBad == 0, name + ": " + lenBad + " truncated / extended copies parsed");
                accepted += ok;
            }
            Check(thrown == 0, "parsers threw " + thrown + " times");
            log("parsers: " + tries + " bad inputs, " + thrown + " threw, " + accepted + " parsed (value changes inside fields)");

            // rules: what a host refuses
            var noCheats = new MpRules.Policy { Cheats = false, Boosts = true };
            var hostMatch = new List<MpRules.Value> { new MpRules.Value { Key = "roaming", Index = 1 } };
            var clean = new List<MpRules.Value> { new MpRules.Value { Key = "roaming", Index = 1 } };
            Check(MpRules.Problems(noCheats, hostMatch, false, clean).Count == 0, "rules: within");
            var cheat = new List<MpRules.Value>(clean) { new MpRules.Value { Key = "cheat.catch", Index = 1 } };
            Check(MpRules.Problems(noCheats, hostMatch, false, cheat).Contains("cheat.catch"), "rules: a cheat on");
            Check(MpRules.Problems(new MpRules.Policy { Cheats = true }, hostMatch, true, cheat).Count == 0, "rules: cheats allowed");
            Check(MpRules.Problems(noCheats, hostMatch, true, clean).Contains(MpRules.UsedCheats), "rules: a cheat earlier in the run");
            var boost = new List<MpRules.Value>(clean) { new MpRules.Value { Key = "shiny", Index = 6 } };
            var noBoosts = new MpRules.Policy { Cheats = false, Boosts = false };
            Check(MpRules.Problems(noBoosts, hostMatch, false, boost).Contains("shiny") == !global::Lumi.LumiMode.On, "rules: a boost, not allowed (1 in 512 is Luminescent's own)");
            Check(!MpRules.Problems(noBoosts, hostMatch, false, new List<MpRules.Value>(clean) { new MpRules.Value { Key = "shiny", Index = 0 } }).Contains("shiny"), "rules: rarer than the game's own is no boost");
            Check(MpRules.Problems(noCheats, hostMatch, false, boost).Count == 0, "rules: a boost, allowed");
            Check(MpRules.Problems(noCheats, hostMatch, false, new List<MpRules.Value>()).Contains("roaming"), "rules: the shared world differs");
            var rw = new MpWriter(64); MpRules.Write(rw, false, new List<MpRules.Value> { new MpRules.Value { Key = "cheat.catch", Index = 9 } });
            Check(!MpRules.Read(new MpReader(rw.ToArray()), out _, out _), "rules: a value out of range");
            rw = new MpWriter(64); MpRules.Write(rw, false, new List<MpRules.Value> { new MpRules.Value { Key = "no.such", Index = 1 }, new MpRules.Value { Key = "nz.enabled", Index = 1 } });
            Check(MpRules.Read(new MpReader(rw.ToArray()), out _, out var skipped) && skipped.Count == 0, "rules: unknown and personal keys skipped");
            rw = new MpWriter(64); MpRules.Write(rw, false, new List<MpRules.Value> { new MpRules.Value { Key = "cheat.catch", Index = 1 }, new MpRules.Value { Key = "cheat.catch", Index = 0 } });
            Check(!MpRules.Read(new MpReader(rw.ToArray()), out _, out _), "rules: a key twice");

            // the host's time of day
            if (!MpSession.InSession)
            {
                Check(MpClock.Pack(86399, 1440).Length == MpClock.Frame && MpClock.Receive(MpClock.Pack(86399, 1440)), "clock: a time");
                Check(MpClock.Receive(MpClock.Pack(43200, 72)) && Math.Abs((PcPlatform.PcTime.Now.TimeOfDay.TotalSeconds - 43200)) < 60, "clock: the host's noon");
                foreach (var (second, day) in new[] { (86400, 72), (0xFFFFFF, 72), (0, 9), (0, 0), (0, 1441), (0, 0xFFFF) })
                    Check(!MpClock.Receive(MpClock.Pack(second, day)), "clock: out of range " + second + " / " + day);
                Check(Math.Abs((PcPlatform.PcTime.Now.TimeOfDay.TotalSeconds - 43200)) < 60, "clock: a refused time changes nothing");
                Check(!MpClock.Receive(new byte[5]) && !MpClock.Receive(new byte[7]) && !MpClock.Receive(new byte[6]), "clock: broken frames");
                MpClock.Reset();
                Check(!PcPlatform.PcGameClock.Guest, "clock: the player's own again");
            }
            log("rules ok so far: " + (fails.Count == 0));

            // the shared visible wild Pokemon (needs the game's data too)
            try { MpWildTest.Run(Check, rnd); }
            catch (Exception e) { fails.Add("wild threw " + e); }
            log("wild ok so far: " + (fails.Count == 0));

            // another player's Pokemon (MpPeerData; needs the game's data: the field is loaded when mpselftest runs)
            try
            {
                var real = new Pml.PokePara.PokemonParam(Pml.MonsNo.HUSIGIDANE, 12, 0x1234567890UL);
                var core = new byte[Pml.PokePara.CoreParam.DATASIZE];
                real.Serialize_Core(core);
                Check(MpPeerData.Pokemon(core, out var w0) != null, "pokemon: a real one passes (" + w0 + ")");
                var flipped = (byte[])core.Clone(); flipped[200] ^= 0x5A;
                Check(MpPeerData.Pokemon(flipped, out _) == null, "pokemon: a changed byte (checksum) refused");
                Check(MpPeerData.Pokemon(new byte[10], out _) == null, "pokemon: a short array refused");
                int passed = 0, threw = 0;
                for (int k = 0; k < 400; k++)
                {
                    var junk = new byte[Pml.PokePara.CoreParam.DATASIZE]; rnd.NextBytes(junk);
                    try { if (MpPeerData.Pokemon(junk, out _) != null) passed++; } catch (Exception) { threw++; }
                }
                Check(passed == 0 && threw == 0, "pokemon: random bytes refused (" + passed + " passed, " + threw + " threw)");
                var entry = new Dpr.NetworkUtils.BattleMatchingPokeData { pokeData = core, sealData = new Dpr.NetworkUtils.SealParam[20], index = 0, num = 3 };
                Check(MpPeerData.BattleTeamEntry(entry, out _, out var w1), "team entry: good (" + w1 + ")");
                entry.index = 6;
                Check(!MpPeerData.BattleTeamEntry(entry, out _, out _), "team entry: slot 6 refused");
                entry.index = 0; entry.affixSealCount = 0; entry.sealData[3].sealID = 208;
                Check(MpPeerData.BattleTeamEntry(entry, out _, out _) && entry.sealData[3].sealID == 0, "team entry: an unused sticker slot's leftover is cleared, not refused");
                entry.affixSealCount = 4; entry.sealData[3].sealID = 250;
                Check(!MpPeerData.BattleTeamEntry(entry, out _, out _), "team entry: sticker 250 in use refused");
                // games imported from different games: what this one lacks is told apart from broken data, and the same Pokemon gives the same sums
                // after a trip over the wire
                var there = MpPeerData.Pokemon(core, out _);
                Check(MpRuleRecords.TagOf(real) == MpRuleRecords.TagOf(there) && MpRuleRecords.Of(real).Compare(MpRuleRecords.Of(there)) == MpRulePart.None, "rules: the same Pokemon, the same sums");
                var row = Pml.Personal.PersonalSystem.GetPersonalData(Pml.MonsNo.HUSIGIDANE, 0);
                var before = MpRuleRecords.Of(real);
                byte attack = row.basic_atk; uint machine = row.machine4; ushort high = row.height;
                try
                {
                    row.machine4 ^= 1u << 7; row.height++;
                    Check(MpRuleRecords.Of(real).Compare(before) == MpRulePart.None, "rules: machines and height do not matter in a battle");
                    row.basic_atk++;
                    Check(MpRuleRecords.Of(real).Compare(before) == MpRulePart.Values, "rules: another Attack does");
                    row.valid_flag = false;
                    Check(MpPeerData.Pokemon(core, out _, out var lack, out var known) && lack == MpLack.Species && known != null && MpPeerData.Pokemon(core, out _) == null, "rules: a species this game lacks (" + lack + ")");
                    Check(MpPeerData.Traded(core, out _, out lack, out _) && lack == MpLack.Species, "rules: ... in a trade");
                }
                finally { row.basic_atk = attack; row.machine4 = machine; row.height = high; row.valid_flag = true; }
                // broken values are found whatever else is wrong with the Pokemon: a species this game lacks, a ball it lacks
                byte[] With(Action<Pml.PokePara.Accessor> change)
                {
                    var p = new Pml.PokePara.PokemonParam(Pml.MonsNo.HUSIGIDANE, 12, 0x1234567890UL);
                    var d = new byte[Pml.PokePara.CoreParam.DATASIZE];
                    change(p.GetAccessor());
                    p.Serialize_Core(d);
                    return d;
                }
                var broken = new (string what, byte[] data)[] {
                    ("move 8192", With(a => a.SetWazaNo(1, 8192))), ("experience", With(a => a.SetExp(1640001))), ("ball 64", With(a => a.SetGetBall(64))),
                    ("ability", With(a => a.SetTokuseiNo(60000))), ("language 6", With(a => a.SetLangId(6))), ("language 200", With(a => a.SetLangId(200))),
                    ("nature 25", With(a => a.SetSeikaku(25))), ("Mint nature 25", With(a => a.SetSeikakuHosei(25))), ("EV 253", With(a => a.SetEffortAtk(253))) };
                foreach (bool here in new[] { true, false })
                    try
                    {
                        row.valid_flag = here;
                        foreach (var (what, data) in broken)
                            Check(!MpPeerData.Pokemon(data, out _, out _, out _) && !MpPeerData.Traded(data, out _, out _, out _), "pokemon: " + what + (here ? "" : " of a species this game lacks") + " refused");
                    }
                    finally { row.valid_flag = true; }
                const int noBall = (int)Pml.BallId.MAX, noAbility = (int)Pml.TokuseiNo.MAX + 60;
                MpLack InTeam(byte[] data, out bool taken)
                {
                    var e = new Dpr.NetworkUtils.BattleMatchingPokeData { pokeData = data, sealData = new Dpr.NetworkUtils.SealParam[20], index = 0, num = 1 };
                    taken = MpPeerData.BattleTeamEntry(e, out _, out _, out var l) && l == MpLack.None;
                    return l;
                }
                InTeam(With(a => a.SetGetBall(noBall)), out bool ballOnly);
                Check(ballOnly, "team entry: a ball this game lacks alone is no obstacle");
                var both = InTeam(With(a => { a.SetGetBall(noBall); a.SetTokuseiNo(noAbility); }), out bool bothTaken);
                Check(!bothTaken && both == MpLack.Ability, "team entry: ... and hides no Ability this game lacks (" + both + ")");
                // the move a crowned Zacian or Zamazenta has in battle only
                foreach (var (mons, held, inBattle) in new[] { (888, 1103, 781), (889, 1104, 782) })
                {
                    var moves = Pml.WazaData.WazaDataSystem.s_wazaTable.Waza;
                    if (!global::ZukanFormEx.Active || !Pml.Personal.PersonalSystem.CheckPokeExist((Pml.MonsNo)mons, 1) || inBattle >= moves.Length) { log("rules: no crowned " + mons + " here"); continue; }
                    var hero = new Pml.PokePara.PokemonParam((Pml.MonsNo)mons, 70, 0x1234567890UL);
                    hero.SetWaza(0, (Pml.WazaNo)442);
                    MpPokeSums plain = MpRuleRecords.Of(hero);
                    hero.SetItem((ushort)held);
                    MpPokeSums crowned = MpRuleRecords.Of(hero);
                    byte power = moves[inBattle].power;
                    try
                    {
                        moves[inBattle].power++;
                        Check(MpRuleRecords.Of(hero).Compare(crowned) == MpRulePart.Moves, "rules: another power of move " + inBattle + " matters to a crowned " + mons);
                        hero.SetItem(0);
                        Check(MpRuleRecords.Of(hero).Compare(plain) == MpRulePart.None, "rules: ... and to no other");
                    }
                    finally { moves[inBattle].power = power; }
                }
                Check(MpPeerData.Traded(core, out var w2, out var none, out _) && none == MpLack.None, "rules: nothing lacking of an ordinary one (" + none + " " + w2 + ")");
                // every species' own abilities count as known here
                int nameless = 0;
                foreach (var d in Pml.Personal.PersonalSystem.Pc_AllPersonal.Personal)
                    if (d.valid_flag) foreach (ushort t in new[] { d.tokusei1, d.tokusei2, d.tokusei3 })
                        if (t != 0 && !NatDex.Missing.Named(Dpr.Message.MessageManager.Instance.GetSimpleMessage("ss_tokusei", t))) { nameless++; log("ability " + t + " of " + d.monsno + " has no name"); }
                Check(nameless == 0, "rules: " + nameless + " abilities without a name");
                log("peer data ok so far: " + (fails.Count == 0));
            }
            catch (Exception e) { fails.Add("peer data checks threw " + e.GetType().Name + ": " + e.Message); }

            // world presence (MpWorld): states and profiles in and out of range, junk frames to the player side
            try
            {
                const int zones = 700, looks = 40, mons = 493;
                var st = new MpWorld.State { Flags = 2, Form = 1, Anim = 7, Zone = 12, Pos = new UnityEngine.Vector3(10.5f, 0f, -3f), Yaw = 90f, Ms = 123456 };
                var stb = MpWorld.WriteState(new MpWriter(64), st).ToArray();
                Check(stb.Length == MpWorld.StateBytes, "world: state is " + stb.Length + " bytes");
                Check(MpWorld.ReadState(new MpReader(stb), zones, out var st2) && st2.Pos == st.Pos && st2.Zone == 12 && st2.Ms == 123456, "world: state round trip");
                bool StateOk(MpWorld.State x) { var rr = new MpReader(MpWorld.WriteState(new MpWriter(64), x).ToArray()); return MpWorld.ReadState(rr, zones, out _) && rr.End(); }
                var bad1 = st; bad1.Zone = zones; Check(!StateOk(bad1), "world: zone past the table");
                var away = bad1; away.Flags = 1; Check(StateOk(away), "world: away carries no zone");
                var bad2 = st; bad2.Form = 3; Check(!StateOk(bad2), "world: form 3");
                var bad3 = st; bad3.Flags = 0x80; Check(!StateOk(bad3), "world: unknown flag");
                bad3.Flags = 0x40; Check(!StateOk(bad3), "world: unknown flag 0x40");
                var door = st; door.Flags = (byte)MpWorld.Flag.Door; Check(StateOk(door), "world: a door");
                var bad4 = st; bad4.Pos.x = float.NaN; Check(!StateOk(bad4), "world: NaN");
                var bad5 = st; bad5.Pos.z = 1e9f; Check(!StateOk(bad5), "world: far coordinate");
                var bad6 = st; bad6.FFlags = 2; Check(!StateOk(bad6), "world: follower flag");
                var pr = new MpWorld.Profile { Look = 5, Color = 3, BikeColor = 2, Parts = 5 };
                var prb = MpWorld.WriteProfile(new MpWriter(32), pr).ToArray();
                Check(prb.Length == MpWorld.ProfileBytes, "world: profile is " + prb.Length + " bytes");
                bool ProfOk(MpWorld.Profile x) { var rr = new MpReader(MpWorld.WriteProfile(new MpWriter(32), x).ToArray()); return MpWorld.ReadProfile(rr, looks, mons, out _) && rr.End(); }
                Check(ProfOk(pr), "world: profile round trip");
                var pb1 = pr; pb1.Look = looks; Check(!ProfOk(pb1), "world: a look past the wardrobe");
                var pb2 = pr; pb2.Color = 16; Check(!ProfOk(pb2), "world: colour 16");
                var pb3 = pr; pb3.FMons = mons + 1; Check(!ProfOk(pb3), "world: follower species past the limit");
                var pb4 = pr; pb4.FSex = 3; Check(!ProfOk(pb4), "world: follower sex 3");
                var pa = pr; pa.FRare = 3; Check(ProfOk(pa) && pa.FShiny && pa.FAlpha, "world: a shiny Alpha follower");
                var pb6 = pr; pb6.FRare = 4; Check(!ProfOk(pb6), "world: unknown follower bit");
                var pb5 = pr; pb5.Parts = 8; Check(!ProfOk(pb5), "world: unknown part");
                Check(MpWorld.CellOk(33, 26) && MpWorld.CellOk(MpWorld.NoCell, MpWorld.NoCell) && !MpWorld.CellOk(34, 0) && !MpWorld.CellOk(0, 27) && !MpWorld.CellOk(MpWorld.NoCell, 3), "world: map cells");
                int wTries = 0, wThrown = 0, wLen = 0;
                foreach (var (name, msg, parse) in new (string, byte[], Func<byte[], bool>)[]
                {
                    ("state", stb, b => { var rr = new MpReader(b); return MpWorld.ReadState(rr, zones, out _) && rr.End(); }),
                    ("profile", prb, b => { var rr = new MpReader(b); return MpWorld.ReadProfile(rr, looks, mons, out _) && rr.End(); }),
                })
                {
                    for (int n = 0; n < msg.Length + 4; n++)
                    {
                        if (n == msg.Length) continue;
                        var b = new byte[n]; Buffer.BlockCopy(msg, 0, b, 0, Math.Min(n, msg.Length));
                        wTries++;
                        try { if (parse(b)) wLen++; } catch (Exception) { wThrown++; }
                    }
                    for (int k = 0; k < 3000; k++)
                    {
                        var b = (byte[])msg.Clone();
                        for (int f = 1 + rnd.Next(4); f > 0; f--) b[rnd.Next(b.Length)] = (byte)rnd.Next(256);
                        wTries++;
                        try { parse(b); } catch (Exception) { wThrown++; }
                    }
                }
                Check(wLen == 0, "world: " + wLen + " truncated / extended copies parsed");
                // the player side gets junk frames of every type (it must never throw; the peers it makes are cleared - so only
                // outside a session)
                for (int k = 0; k < (MpSession.Current == null ? 4000 : 0); k++)
                {
                    var b = new byte[rnd.Next(0, 70)]; rnd.NextBytes(b);
                    if (b.Length > 0) b[0] = (byte)(11 + rnd.Next(5));
                    wTries++;
                    try { MpWorld.PlayerReceive(b); } catch (Exception e) { wThrown++; if (wThrown < 5) fails.Add("world frame threw " + e.GetType().Name + ": " + e.Message); }
                }
                if (MpSession.Current == null) MpWorld.Reset();
                Check(wThrown == 0, "world: threw " + wThrown + " times");
                log("world: " + wTries + " bad inputs, " + wThrown + " threw");
            }
            catch (Exception e) { fails.Add("world checks threw " + e.GetType().Name + ": " + e.Message); }

            // chat (MpChat): event ranges, junk frames to the player side (outside a session only: lines would show)
            try
            {
                Check(MpChat.EventOk(1, 25) && MpChat.EventOk(3, 1) && !MpChat.EventOk(0, 25) && !MpChat.EventOk(4, 25) && !MpChat.EventOk(1, 0) && !MpChat.EventOk(2, 60000), "chat: event ranges");
                int cThrown = 0;
                if (MpSession.Current == null)
                {
                    int before = MpChat.Lines.Count;
                    for (int k = 0; k < 3000; k++)
                    {
                        var b = new byte[rnd.Next(0, 260)]; rnd.NextBytes(b);
                        if (b.Length > 0) b[0] = (byte)(11 + rnd.Next(2));
                        try { MpChat.PlayerReceive(b); } catch (Exception e) { cThrown++; if (cThrown < 5) fails.Add("chat frame threw " + e.GetType().Name + ": " + e.Message); }
                    }
                    // (no session = no member names: nothing may be shown)
                    Check(MpChat.Lines.Count == before, "chat: junk from no member shown (" + (MpChat.Lines.Count - before) + ")");
                }
                Check(cThrown == 0, "chat: threw " + cThrown + " times");
                log("chat: " + (MpSession.Current == null ? "3000 junk frames, " : "") + cThrown + " threw");
            }
            catch (Exception e) { fails.Add("chat checks threw " + e.GetType().Name + ": " + e.Message); }

            // deals (MpDeal, stage 4): junk frames to the player side and to the host side (outside a session only), random
            // Pokemon data refused (rule 8)
            try
            {
                int dThrown = 0;
                if (MpSession.Current == null)
                {
                    for (int k = 0; k < 3000; k++)
                    {
                        var b = new byte[rnd.Next(0, 360)]; rnd.NextBytes(b);
                        if (b.Length > 0) b[0] = (byte)(11 + rnd.Next(9));
                        try { MpDeal.PlayerReceive(b); } catch (Exception e) { dThrown++; if (dThrown < 5) fails.Add("deal frame threw " + e.GetType().Name + ": " + e.Message); }
                    }
                    // (no session = no member names: no invite may be taken, no deal may start)
                    Check(MpDeal.Invites.Count == 0 && MpDeal.Current == null, "deal: junk made an invite or a deal");
                    // a well-formed invite from a slot that is nobody
                    MpDeal.PlayerReceive(new MpWriter(16).U8(11).U32(77).U8(1).U8(9).U8(0).ToArray());
                    Check(MpDeal.Invites.Count == 0, "deal: an invite from nobody taken");
                    for (int k = 0; k < 2000; k++)
                    {
                        var b = new byte[rnd.Next(0, 360)]; rnd.NextBytes(b);
                        if (b.Length > 0) b[0] = (byte)(1 + rnd.Next(9));
                        try { MpDeal.TestHostReceive(5, b); } catch (Exception e) { dThrown++; if (dThrown < 5) fails.Add("deal host frame threw " + e.GetType().Name + ": " + e.Message); }
                    }
                    Check(MpDeal.HostDeals == 0, "deal: junk made a host deal");
                    MpDeal.Reset();
                }
                int taken = 0;
                for (int k = 0; k < 200; k++)
                {
                    var core = new byte[MpDeal.CoreBytes]; rnd.NextBytes(core);
                    if (MpPeerData.Pokemon(core, out _) != null) taken++;
                }
                Check(taken == 0, "deal: random Pokemon data taken " + taken + " times");
                Check(MpPeerData.Pokemon(new byte[10], out _) == null && MpPeerData.Pokemon(null, out _) == null, "deal: short Pokemon data taken");
                Check(dThrown == 0, "deal: threw " + dThrown + " times");
                log("deal: " + (MpSession.Current == null ? "5000 junk frames, " : "") + "200 random Pokemon refused, " + dThrown + " threw");
            }
            catch (Exception e) { fails.Add("deal checks threw " + e.GetType().Name + ": " + e.Message); }

            // healing shown (MpHeal): value ranges, junk frames to the player side (outside a session only)
            try
            {
                Check(MpHeal.ValueOk(1, 5, 4) && MpHeal.ValueOk(2, 0, 0) && !MpHeal.ValueOk(1, 6, 4) && !MpHeal.ValueOk(1, 0, 0) && !MpHeal.ValueOk(1, 0, 28)
                    && !MpHeal.ValueOk(5, 0, 0) && !MpHeal.ValueOk(2, 1, 0), "heal: value ranges");
                int hThrown = 0;
                if (MpSession.Current == null)
                {
                    int before = MpHeal.Shown;
                    for (int k = 0; k < 2000; k++)
                    {
                        var b = new byte[rnd.Next(0, 10)]; rnd.NextBytes(b);
                        if (b.Length > 0) b[0] = 11;
                        try { MpHeal.PlayerReceive(b); } catch (Exception e) { hThrown++; if (hThrown < 5) fails.Add("heal frame threw " + e.GetType().Name + ": " + e.Message); }
                    }
                    Check(MpHeal.Shown == before, "heal: junk from no member shown");
                }
                Check(hThrown == 0, "heal: threw " + hThrown + " times");
            }
            catch (Exception e) { fails.Add("heal checks threw " + e.GetType().Name + ": " + e.Message); }

            // team battles
            try { MpTeamSelfTest.Run(Check, rnd, log); }
            catch (Exception e) { fails.Add("team checks threw " + e.GetType().Name + ": " + e.Message); }
            // emotes (MpEmote): the numbers, junk frames to both sides (outside a session only)
            try
            {
                for (int e = 0; e < 256; e++) Check(MpEmote.Read(new byte[] { 1, (byte)e }) == (e < MpEmote.Count ? e : -1), "emote: number " + e);
                Check(MpEmote.Read(new byte[0]) < 0 && MpEmote.Read(new byte[] { 1 }) < 0 && MpEmote.Read(new byte[] { 1, 0, 0 }) < 0 && MpEmote.Read(new byte[] { 11, 0 }) < 0, "emote: broken frames");
                int eThrown = 0;
                if (MpSession.Current == null)
                {
                    int before = MpEmote.Shown;
                    for (int k = 0; k < 2000; k++)
                    {
                        var b = new byte[rnd.Next(0, 6)]; rnd.NextBytes(b);
                        if (b.Length > 0 && k % 2 == 0) b[0] = 11;
                        try { MpEmote.PlayerReceive(b); MpEmote.HostReceive(5, b); } catch (Exception e) { eThrown++; if (eThrown < 5) fails.Add("emote frame threw " + e.GetType().Name + ": " + e.Message); }
                    }
                    Check(MpEmote.Shown == before, "emote: junk from no member shown");
                    MpEmote.Reset();
                }
                Check(eThrown == 0, "emote: threw " + eThrown + " times");
            }
            catch (Exception e) { fails.Add("emote checks threw " + e.GetType().Name + ": " + e.Message); }

            // the reader itself
            var r = new MpReader(new byte[] { 5, 1, 2 });
            Check(!r.Bytes8(255, out _) && r.Failed, "reader: count past the end");
            r = new MpReader(new byte[] { 200 });
            Check(!r.Bytes(200, 100, out _), "reader: over the maximum");
            r = new MpReader(new byte[] { 2, 0xC3, 0x28 });
            Check(!r.Utf8(10, out _), "reader: bad UTF-8");
            return fails;
        }
    }
}
#endif
