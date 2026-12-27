#if !SWITCH
// -pcinput commands for the Mega Evolution tests. Our own (2026-12-12).
//   partyhp <slot 1..6> <hp>             set a reserve's HP before a battle (0 = fainted; not for slot 1)
//   holditem <slot 1..6> <item>           the party member holds the item
//   enemymoves <move>...                  the first enemy Pokémon of the battle just set up (wildbattle / trainerbattle) knows only
//                                         these moves (before the battle scene copies the parties)
//   enemypoke <species> <level> [item] [form] [sex=m|f] [shiny]   the first enemy Pokémon becomes this one (sex: that sex, not shiny)
//   enemyitem <item>                      the first enemy Pokémon holds the item
//   mega moves [timeout s]                wait for the action menu, tap A (FIGHT) while it has the focus, then wait for the move
//                                         list (default 90 s)
//   mega arm | force | state              arm the move list's toggle (FAIL when it is not offered) | write the request even when it is
//                                         not offered (the host must refuse it) | log every battler: species, form, item, HP, gimmick flag
//   assert mega pp <client|*> <species> <move> <value>   remaining battle PP
//   assert mega model <species> <form> yes|no    the imported battle mesh has played a motion
//   assert mega offered yes|no            the move list offers the toggle now
//   assert mega form|item <client|*> <species> <value>   the client's first battler of that species: its form / held item (the
//                                                      client's view of the battle)
//   assert mega hurt <client> <species> yes|no         it has lost HP
//   assert mega doll <client> <species> <sender>       Shed Tail: its substitute = the sender's max HP / 4, the sender paid half
//   assert mega used <client> yes|no      the client has spent its Mega charge (PermFlag 7)
//   assert mega teraused <client> yes|no  the client has spent its separate Tera charge
//   (mega turn / foe / set / calc and their checks: PcTestRules.cs)
//   assert partyability <slot 1..6> <ability> [no]   what its record holds
//   assert partyitem <slot 1..6> <item>              the item it holds (0: none)
//   assert partymove <slot 1..6> <move> [no]     one of its moves
//   assert partyform <slot 1..6> <form>   the player's party member after the battle (what the save gets)
//   capfps <n>                            Time.captureFramerate = n: every frame advances game time by exactly 1/n (frame-locked runs)
//   seqshots <prefix> <step s> <count>    deterministic Mega-scene pictures for image comparisons between runs and builds. The first
//                                         frame a Mega scene plays (PcMegaSequence.Playing) is the sync point: from it, shader time
//                                         (_Time, _TimeParameters ...) is 100 s + the frames since it / capfps, UnityEngine.Random is
//                                         seeded, every Unity particle system restarts with a seed of its hierarchy path, and the
//                                         idle clocks that ran before the scene (Animator / Animation states, the clips of the game's
//                                         PlayableGraphs, PcBattleModel) restart;
//                                         particle systems spawned later get path seeds the frame they appear. Shot i
//                                         (<prefix>s_<ii>) is taken the first frame the scene's own clock reaches i x step. Needs capfps.
//                                         A 5th word "diag" logs the state behind each picture ("seqdiag" lines) for diffing runs.
using System;
using Dpr.Battle.Logic;
using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Playables;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.Universal;

namespace PcPlatform
{
    public static partial class PcTest
    {
        internal static DateTime? BondTime;

        static MainModule MegaMain()
        {
            var core = global::Dpr.Battle.View.BattleViewCore.Instance;
            var vs = core != null ? core.ViewSystem as global::Dpr.Battle.Logic.BattleViewBase : null;
            return vs != null ? vs.m_pMainModule : null;
        }

        /// <summary>The battler of that species in that client's party (client "*": any client - a link battle numbers the sides
        /// differently on each machine).</summary>
        static BTL_POKEPARAM MegaMember(string client, int species)
        {
            var pokecon = MegaMain()?.m_battleEnvForClient?.m_pokecon;
            if (pokecon == null) return null;
            for (int c = 0; c < 5; c++)
            {
                if (client != "*" && c != I(client)) continue;
                var party = pokecon.GetPartyData((uint)c);
                if (party == null) continue;
                for (byte m = 0; m < party.GetMemberCount(); m++)
                {
                    var b = party.GetMemberData(m);
                    if (b != null && b.GetMonsNo() == species) return b;
                }
            }
            return null;
        }

        // enemymoves / enemypoke take a last argument party=<n> for another opponent's party (3: the second trainer of a double).
        static int EnemyParty(ref string[] a)
        {
            if (a.Length < 2 || !a[a.Length - 1].StartsWith("party=", StringComparison.Ordinal)) return 1;
            int n = I(a[a.Length - 1].Substring(6));
            Array.Resize(ref a, a.Length - 1);
            return n;
        }

        static global::Pml.PokePara.PokemonParam EnemyFirst(int index = 1)
        {
            var party = PlayerWork.battleSetupParam != null ? PlayerWork.battleSetupParam.party[index] : null;
            return party != null && party.GetMemberCount() > 0 ? party.GetMemberPointer(0) : null;
        }

        static int megaStartsAt = -1;

        /// <summary>The Mega tests' steps; done = false keeps a step running next frame (mega moves). op = the step's operation as
        /// PcTest normalised it (Run.op, lower case: HOLDITEM is holditem); the arguments are as written.</summary>
        static bool MegaStep(string op, string[] a, float t, ref global::nn.hid.NpadButton buttons, out bool done)
        {
            done = true;
            if (op == "mega" && a.Length > 1 && a[1] is ("turn" or "ready"))
            {
                done = RulesTurn(a, t, ref buttons);
                return true;
            }
            if (op == "mega" && a.Length > 1 && a[1] == "walk")
            {
                done = LinesWalk(a, t, ref buttons);      // (PcTestLines.cs)
                return true;
            }
            if (op == "mega" && a.Length > 1 && a[1] == "moves")
            {
                if (t == 0f || megaStartsAt < 0)
                    megaStartsAt = global::Mega.MegaUi.SelectStarts;
                float limit = a.Length > 2 ? (float)I(a[2]) : 90f;
                if (global::Mega.MegaUi.ListOpen && global::Mega.MegaUi.SelectStarts > megaStartsAt)
                {
                    Log("mega moves: the move list is open after " + t.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) + " s");
                    megaStartsAt = -1;
                    return true;
                }
                if (t >= limit)
                {
                    Check(false, "mega moves: no move list after " + limit + " s");
                    megaStartsAt = -1;
                    return true;
                }
                // A (FIGHT) only while the action menu has the focus: a tap on its way out landed in the move list and chose the
                // first move before the test could arm the toggle (2026-12-13)
                var ui = global::Dpr.Battle.View.BattleViewCore.Instance != null ? global::Dpr.Battle.View.BattleViewCore.Instance.UISystem : null;
                bool menu = ui != null && ui.ActionList != null && ui.ActionList.IsFocus;
                if (global::Mega.MegaUi.SelectStarts == megaStartsAt && menu && t % 0.5f < 0.1f)
                    buttons |= global::nn.hid.NpadButton.A;
                done = false;
                return true;
            }
            switch (op)
            {
                case "capfps":
                    Time.captureFramerate = I(a[1]);
                    Log("capfps: Time.captureFramerate = " + Time.captureFramerate);
                    return true;
                case "seqshots":
                    seqShotPrefix = a[1];
                    seqShotStep = float.Parse(a[2], System.Globalization.CultureInfo.InvariantCulture);
                    seqShotCount = I(a[3]);
                    seqShotNext = 0;
                    seqSyncFrame = -1;
                    seqDiag = a.Length > 4 && a[4] == "diag";
                    Log("seqshots: " + seqShotCount + " pictures of the next Mega scene every " + a[2] + " s of its clock");
                    return true;
                case "partyhp":
                {
                    // Move setup restores the party. Apply the injury last so a
                    // switch-in heal cannot pass with an untouched reserve.
                    int slot = a.Length == 3 ? I(a[1]) - 1 : -1;
                    var pp = slot >= 0 && slot < PlayerWork.playerParty.GetMemberCount() ? PlayerWork.playerParty.GetMemberPointer((uint)slot) : null;
                    int hp = pp == null ? 0 : I(a[2]);
                    if (pp == null || hp < (a[1] == "1" ? 1 : 0) || hp > pp.GetMaxHp()) { Check(false, "partyhp requires a party slot and HP in 1..max (0 = fainted, not the lead)"); return true; }
                    pp.SetHp((uint)hp);
                    Log("partyhp slot " + a[1] + " HP " + hp);
                    return true;
                }
                case "holditem":
                {
                    int slot = a.Length > 2 ? I(a[1]) - 1 : -1;
                    var pp = slot >= 0 && slot < PlayerWork.playerParty.GetMemberCount() ? PlayerWork.playerParty.GetMemberPointer((uint)slot) : null;
                    if (pp == null) { Check(false, "holditem: no party slot " + (a.Length > 1 ? a[1] : "-")); return true; }
                    pp.SetItem((ushort)I(a[2]));
                    Log("holditem party " + a[1] + ": item " + a[2]);
                    return true;
                }
                case "enemymoves":
                {
                    var pp = EnemyFirst(EnemyParty(ref a));
                    Check(pp != null, "enemymoves: a battle is set up");
                    if (pp == null) return true;
                    for (int k = 0; k < 4; k++)
                        pp.SetWaza((byte)k, 1 + k < a.Length ? (global::Pml.WazaNo)I(a[1 + k]) : global::Pml.WazaNo.NULL);
                    pp.RecoverWazaPPAll();
                    Log("enemymoves: " + string.Join(" ", a, 1, a.Length - 1));
                    return true;
                }
                case "enemyitem":
                {
                    var pp = EnemyFirst();
                    Check(pp != null, "enemyitem: a battle is set up");
                    pp?.SetItem((ushort)I(a[1]));
                    Log("enemyitem " + a[1]);
                    return true;
                }
                case "enemypoke":
                {
                    int index = EnemyParty(ref a);
                    // sex=m|f (last word): that sex and never shiny, so the model is the same in every run (seqshots comparisons)
                    string sex = null;
                    bool shiny = a[a.Length - 1] == "shiny";
                    if (shiny) Array.Resize(ref a, a.Length - 1);
                    if (a.Length > 3 && a[a.Length - 1].StartsWith("sex=", StringComparison.Ordinal))
                    {
                        sex = a[a.Length - 1].Substring(4);
                        Array.Resize(ref a, a.Length - 1);
                    }
                    var party = PlayerWork.battleSetupParam != null ? PlayerWork.battleSetupParam.party[index] : null;
                    Check(party != null && party.GetMemberCount() > 0, "enemypoke: a battle is set up");
                    if (party == null || party.GetMemberCount() == 0) return true;
                    var pp = new global::Pml.PokePara.PokemonParam((global::Pml.MonsNo)I(a[1]), (ushort)I(a[2]), (ulong)UnityEngine.Random.Range(1, int.MaxValue));
                    if (sex != null)
                    {
                        pp.ChangeSex(sex == "f" ? global::Pml.Sex.FEMALE : global::Pml.Sex.MALE);
                        pp.SetNotRare();
                    }
                    if (shiny) pp.SetRare();
                    if (a.Length > 4)
                        pp.ChangeFormNo((ushort)I(a[4]));
                    if (a.Length > 3)
                        pp.SetItem((ushort)I(a[3]));
                    party.ReplaceMember(0, pp);
                    Log("enemypoke " + string.Join(" ", a, 1, a.Length - 1));
                    return true;
                }
                case "enemysolo":
                {
                    // enemysolo [party=<n>]: the trainer keeps only its first Pokemon (tests of a trainer's last Pokemon); party=3 the
                    // second opponent of a tag battle, party=2 the player's partner
                    int index = EnemyParty(ref a);
                    var party = PlayerWork.battleSetupParam != null ? PlayerWork.battleSetupParam.party[index] : null;
                    Check(party != null && party.GetMemberCount() > 0, "enemysolo: a battle is set up");
                    while (party != null && party.GetMemberCount() > 1) party.RemoveMember(party.GetMemberCount() - 1);
                    Log("enemysolo: party " + index + ": " + (party != null ? party.GetMemberCount() : 0) + " left");
                    return true;
                }
                case "mega":
                    switch (a.Length > 1 ? a[1] : "")
                    {
                        case "rock":
                        {
                            int last = global::Mega.BondEncounter.LastDay;
                            int maxDay = DateTime.MaxValue.Subtract(DateTime.MinValue).Days;
                            int day = Math.Max(730000, Math.Min(last, maxDay) + 1);
                            int limit = Math.Min(maxDay + 1, day + 100);
                            while (day < limit && !global::Mega.BondEncounter.Appears(day,PlayerWork.playerID,21)) day++;
                            Check(day < limit, "mega rock: a future encounter is available");
                            if (day >= limit) return true;
                            BondTime = DateTime.MinValue.AddDays(day).AddHours(21);
                            PlayerWork.SetFormSwim();
                            Log("rock player " + Player.worldPosition + " swim " + Player.IsSwim());
                            return true;
                        }
                        case "bond":
                        {
                            global::Mega.BondEncounter.Start(FieldManager.Instance,12345,global::Mega.BondEncounter.Create(12345));
                            var p = EnemyFirst();
                            Check(p != null && (int)p.GetMonsNo()==658 && p.GetFormNo()==1 && p.GetLevel()==36 &&
                                p.GetSex()==global::Pml.Sex.MALE, "Battle Bond encounter");
                            return true;
                        }
                        case "bondsave":
                        {
                            int old = global::Mega.BondEncounter.LastDay;
                            var save = new byte[128];
                            global::Mega.BondEncounter.Load(12345);
                            var record = global::ZukanFormEx.BuildSaveFile(save);
                            global::Mega.BondEncounter.Load(0);
                            Check(global::ZukanFormEx.ApplyLoaded(record,global::ZukanWorkEx.SaveHashOf(save)) &&
                                global::Mega.BondEncounter.LastDay==12345,"Bond encounter save");
                            int day = 12346;
                            while (day < 12446 && !global::Mega.BondEncounter.Appears(day,1,20)) day++;
                            Check(day < 12446 && global::Mega.BondEncounter.Appears(day,1,3) &&
                                !global::Mega.BondEncounter.Appears(day,1,4) &&
                                !global::Mega.BondEncounter.Appears(day,1,19),"Bond encounter night window");
                            global::Mega.BondEncounter.Load(day);
                            Check(!global::Mega.BondEncounter.Appears(day,1,20),"Bond encounter once per day");
                            global::Mega.BondEncounter.Load(-1);
                            record = global::ZukanFormEx.BuildSaveFile(save);
                            Check(global::ZukanFormEx.ApplyLoaded(record,global::ZukanWorkEx.SaveHashOf(save)) &&
                                !global::Mega.BondEncounter.Appears(day,1,20) &&
                                global::Mega.BondEncounter.LastDay == -1,"Bond capture retires encounter");
                            global::Mega.BondEncounter.Load(old);
                            return true;
                        }
                        case "arm": Check(global::Mega.MegaUi.Arm(a.Length > 2 ? a[2] : null), "mega arm: " + (a.Length > 2 ? a[2] : "the toggle") + " is offered"); return true;
                        case "point":           // mega point <-1 = the bar | symbol> [down]: the scripted mouse there (then click L), or finger 9 down there (then touch 9 up)
                        {
                            bool there = global::Mega.MegaUi.Where(I(a[2]), out var at);
                            Check(there, "mega point: the bar is shown");
                            if (there && a.Length > 3) global::PcPlatform.PcTouchControls.ScriptTouch(9, "down", at.x, Screen.height - at.y);
                            else if (there) global::PcPlatform.PcMouseUi.ScriptMove(at.x, Screen.height - at.y);
                            return true;
                        }
                        case "trainer":         // the opponents' Mega Stones, Z-Crystals and Terastallization chosen again, after enemypoke / enemymoves
                            global::Mega.TrainerGimmicks.Apply(PlayerWork.battleSetupParam);
                            return true;
                        case "force": global::Mega.MegaUi.Force(); Log("mega force: the next move carries the request"); return true;
                        case "state":
                        {
                            var pokecon = MegaMain()?.m_battleEnvForClient?.m_pokecon;
                            if (pokecon == null) { Log("mega state: no battle"); return true; }
                            for (uint c = 0; c < 5; c++)
                            {
                                var party = pokecon.GetPartyData(c);
                                if (party == null) continue;
                                for (byte m = 0; m < party.GetMemberCount(); m++)
                                {
                                    var b = party.GetMemberData(m);
                                    if (b == null) continue;
                                    Log("mega state: client " + c + " member " + m + " mons " + b.GetMonsNo() + " form " + b.GetFormNo() + " item " + b.GetItem()
                                        + " ability " + b.GetValue(BTL_POKEPARAM.ValueID.BPP_TOKUSEI)
                                        + " hp " + b.GetValue(BTL_POKEPARAM.ValueID.BPP_HP) + "/" + b.GetValue(BTL_POKEPARAM.ValueID.BPP_MAX_HP)
                                        + (b.PERMFLAG_Get(global::Mega.MegaBattle.GIMMICK_DONE) ? " gimmick-used" : ""));
                                }
                            }
                            return true;
                        }
                    }
                    if (a.Length > 1 && (LinesStep(a) || RulesStep(a))) return true;       // (PcTestRules.cs)
                    Check(false, "mega: what is " + (a.Length > 1 ? a[1] : "(nothing)"));
                    return true;
            }
            return false;
        }

        static bool MegaAssert(string[] a)
        {
            switch (a[1])
            {
                case "partyability":
                {
                    int now = (int)PlayerWork.playerParty.GetMemberPointer((uint)(I(a[2]) - 1)).GetTokuseiNo();
                    bool not = a.Length > 4 && a[4] == "no";
                    Check(now == I(a[3]) != not, "party member " + a[2] + " ability " + now + ", expected " + (not ? "not " : "") + a[3]);
                    return true;
                }
                case "partyitem":
                {
                    var holder = I(a[2]) - 1 < PartyCount() ? PlayerWork.playerParty.GetMemberPointer((uint)(I(a[2]) - 1)) : null;
                    Check(holder?.GetItem() == I(a[3]), "party member " + a[2] + " holds item " + holder?.GetItem() + ", expected " + a[3]);
                    return true;
                }
                case "partymove":
                {
                    var pm = I(a[2]) - 1 < PartyCount() ? PlayerWork.playerParty.GetMemberPointer((uint)(I(a[2]) - 1)) : null;
                    bool has = pm != null && pm.GetWazaIndex((global::Pml.WazaNo)I(a[3])) < 4, want = a.Length < 5 || a[4] != "no";
                    Check(pm != null && has == want, "party slot " + a[2] + (want ? " knows move " : " does not know move ") + a[3]);
                    return true;
                }
                case "partyform":
                {
                    var pm = I(a[2]) - 1 < PartyCount() ? PlayerWork.playerParty.GetMemberPointer((uint)(I(a[2]) - 1)) : null;
                    int got = pm != null ? pm.GetFormNo() : -1;
                    Check(got == I(a[3]), "party slot " + a[2] + " is form " + a[3] + " (got " + got + ")");
                    return true;
                }
                case "mega":
                {
                    switch (a[2])
                    {
                        case "offered":
                            // (the toggle on screen now: Available keeps its last value after the list closed)
                            Check((global::Mega.MegaUi.ListOpen && global::Mega.MegaUi.Available) == (a[3] == "yes"), "mega toggle offered: " + a[3]);
                            return true;
                        case "offers":          // assert mega offers <Mega+Z+Tera | none>
                        {
                            string now = global::Mega.MegaUi.ListOpen ? global::Mega.MegaUi.Offered.Replace(' ', '+') : "";
                            Check(now == (a[3] == "none" ? "" : a[3]), "mega offers " + a[3] + " (got " + now + ")");
                            return true;
                        }
                        case "chosen":
                            Check(global::Mega.MegaUi.Chosen == a[3], "mega chosen " + a[3] + " (got " + global::Mega.MegaUi.Chosen + ")");
                            return true;
                        case "teraused":
                        case "used":
                        {
                            var pokecon = MegaMain()?.m_battleEnvForClient?.m_pokecon;
                            byte client = (byte)I(a[3]);
                            bool tera = a[2] == "teraused";
                            bool used = tera ? global::NatDex.TeraCommands.TeraUsed(pokecon, client)
                                             : global::Mega.MegaBattle.GimmickUsed(pokecon, client);
                            Check(pokecon?.GetPartyData(client) != null && used == (a[4] == "yes"), (tera ? "Tera" : "Mega") + " used by client " + a[3] + ": " + a[4] + " (got " + used + ")");
                            return true;
                        }
                        case "fieldmodel":
                        {
                            bool playing = PcBattleModel.IsPlaying(I(a[3]), I(a[4]), true);
                            Check(playing == (a[5] == "yes"), "animated field model " + a[3] + " form " + a[4] + " playing=" + playing);
                            return true;
                        }
                        case "model":
                        {
                            bool playing = PcBattleModel.IsPlaying(I(a[3]), I(a[4]));
                            Check(playing == (a[5] == "yes"), "animated battle model " + a[3] + " form " + a[4] + " playing=" + playing);
                            return true;
                        }
                        case "weather":
                        {
                            // assert mega weather <n>: the battle's weather on the server (BtlWeather: 5 heavy rain, 6 extreme sun, 7 strong
                            // winds); check the client too once its battle commands have caught up
                            var main = MegaMain();
                            var fs = main?.m_battleEnvForServer?.m_fieldStatus;
                            var fc = main?.m_battleEnvForClient?.m_fieldStatus;
                            int got = fs != null ? (int)fs.GetWeather() : -1, client = fc != null ? (int)fc.GetWeather() : -1;
                            Check(got == I(a[3]) && client == got, "battle weather " + a[3] + " (got " + got + " on the server, " + client + " on this client)");
                            return true;
                        }
                        case "ground":
                        {
                            // assert mega ground <n>: the battle's terrain on the server and this client (BtlGround: 0 none, 4 Psychic)
                            var main = MegaMain();
                            var fs = main?.m_battleEnvForServer?.m_fieldStatus;
                            var fc = main?.m_battleEnvForClient?.m_fieldStatus;
                            int got = fs != null ? (int)fs.GetGround() : -1, client = fc != null ? (int)fc.GetGround() : -1;
                            Check(got == I(a[3]) && client == got, "battle terrain " + a[3] + " (got " + got + " on the server, " + client + " on this client)");
                            return true;
                        }
                        case "hpcut":
                        case "hpcutgt":
                        {
                            // assert mega hpcut <client> <species> <num> <den>: from full HP the battler lost max(1, max * num / den)
                            var b = MegaMember(a[3], I(a[4]));
                            if (b == null) { Check(false, "mega hpcut: missing battler " + a[4]); return true; }
                            int max = b.GetValue(BTL_POKEPARAM.ValueID.BPP_MAX_HP), hp = b.GetValue(BTL_POKEPARAM.ValueID.BPP_HP);
                            int cut = Math.Max(1, max * I(a[5]) / I(a[6]));
                            // A sound move can hit the owner after it pays for Substitute.
                            bool extra = a[2] == "hpcutgt";
                            Check(extra ? max - hp > cut : max - hp == cut,
                                "species " + a[4] + " lost " + (max - hp) + " of " + max +
                                (extra ? ", expected more than " : ", expected ") + cut);
                            return true;
                        }
                        case "ranks":
                        {
                            var member = MegaMember(a[3], I(a[4]));
                            if (member == null) { Check(false, "mega ranks: missing battler " + a[4]); return true; }
                            var stats = new[] { BTL_POKEPARAM.ValueID.BPP_ATTACK_RANK, BTL_POKEPARAM.ValueID.BPP_DEFENCE_RANK,
                                BTL_POKEPARAM.ValueID.BPP_SP_ATTACK_RANK, BTL_POKEPARAM.ValueID.BPP_SP_DEFENCE_RANK,
                                BTL_POKEPARAM.ValueID.BPP_AGILITY_RANK, BTL_POKEPARAM.ValueID.BPP_HIT_RATIO };
                            if (a.Length != stats.Length + 5) { Check(false, "expected six stages"); return true; }
                            for (int i = 0; i < stats.Length; i++)
                            {
                                int stage = member.GetValue(stats[i]) - BTL_POKEPARAM.RANK_STATUS_DEFAULT;
                                Check(stage == I(a[5 + i]), "species " + a[4] + " " + stats[i] + " stage " + stage);
                            }
                            return true;
                        }
                        case "contflag":
                        {
                            // mega contflag <client> <species> <flag no> yes|no: the client copy's continuous flag (9 = Focus Energy)
                            var member = MegaMember(a[3], I(a[4]));
                            if (member == null) { Check(false, "mega contflag: missing battler " + a[4]); return true; }
                            bool set = member.CONTFLAG_Get((ContFlag)I(a[5]));
                            Check(set == (a[6] == "yes"), "species " + a[4] + " contflag " + a[5] + " " + (set ? "set" : "clear"));
                            return true;
                        }
                        case "doll":
                        {
                            // mega doll <client> <species> <sender species>: the client copy's substitute on <species> has the sender's
                            // max HP / 4 (min 1) and the sender, at full HP before, paid round-half-up(max * 50 / 100) (Shed Tail)
                            var b = MegaMember(a[3], I(a[4]));
                            var sender = MegaMember(a[3], I(a[5]));
                            if (b == null || sender == null) { Check(false, "mega doll: missing battler " + a[4] + " or " + a[5]); return true; }
                            int max = sender.GetValue(BTL_POKEPARAM.ValueID.BPP_MAX_HP), doll = (int)b.MIGAWARI_GetHP();
                            int paid = max - sender.GetValue(BTL_POKEPARAM.ValueID.BPP_HP);
                            Check(doll == Math.Max(1, max / 4), "species " + a[4] + " substitute " + doll + " = max(1, " + max + " / 4)");
                            Check(paid == (max * 50 + 50) / 100, "species " + a[5] + " paid " + paid + " of " + max);
                            return true;
                        }
                        case "pp":
                        {
                            var member = MegaMember(a[3], I(a[4]));
                            if (member == null) { Check(false, "missing battler for PP check"); return true; }
                            byte slot = member.WAZA_SearchIdx((global::Pml.WazaNo)I(a[5]));
                            int remaining = slot < member.WAZA_GetCount() ? member.WAZA_GetPP(slot) : -1;
                            Check(remaining == I(a[6]), "move " + a[5] + " remaining PP " + remaining);
                            return true;
                        }
                        case "form":
                        case "item":
                        case "ability":
                        case "hurt":
                        {
                            var b = MegaMember(a[3], I(a[4]));
                            if (b == null) { Check(false, "mega " + a[2] + ": no battler client " + a[3] + " species " + a[4]); return true; }
                            if (a[2] == "hurt")
                            {
                                bool hurt = b.GetValue(BTL_POKEPARAM.ValueID.BPP_HP) < b.GetValue(BTL_POKEPARAM.ValueID.BPP_MAX_HP);
                                Check(hurt == (a[5] == "yes"), "client " + a[3] + " species " + a[4] + " hurt: " + a[5] + " (hp " + b.GetValue(BTL_POKEPARAM.ValueID.BPP_HP) + ")");
                            }
                            else
                            {
                                int got = a[2] == "form" ? b.GetFormNo() : a[2] == "item" ? b.GetItem() : b.GetValue(BTL_POKEPARAM.ValueID.BPP_TOKUSEI);
                                Check(got == I(a[5]), "client " + a[3] + " species " + a[4] + " " + a[2] + " " + a[5] + " (got " + got + ")");
                            }
                            return true;
                        }
                    }
                    if (LinesAssert(a)) return true;        // (PcTestLines.cs)
                    if (RulesAssert(a)) return true;        // (PcTestRules.cs)
                    Check(false, "assert mega: what is " + a[2]);
                    return true;
                }
            }
            return false;
        }

        // seqshots (see the top): the sync point, the scene clock (PcMegaSequence's private elapsed, read by reflection so the
        // same test build runs any Lustre.Player) and the fixed shader time PcTestTimePass applies
        static string seqShotPrefix;
        static float seqShotStep;
        static int seqShotCount, seqShotNext, seqSyncFrame = -1;
        static Type seqType;
        static System.Reflection.FieldInfo seqElapsed;
        static System.Reflection.PropertyInfo seqPlaying;

        /// <summary>The fixed shader time of a seqshots run after its sync point; null otherwise (URP's own time).</summary>
        internal static float? TestShaderTime =>
            seqSyncFrame >= 0 && Time.captureFramerate > 0 ? 100f + (float)((Time.frameCount - seqSyncFrame) / (double)Time.captureFramerate) : (float?)null;

        // every test frame (PcTest.RecordFrame)
        static void SeqShotsFrame()
        {
            if (seqShotPrefix == null || seqShotNext >= seqShotCount) return;
            if (seqType == null)
            {
                seqType = Type.GetType("PcPlatform.PcMegaSequence, Lustre.Player");
                seqElapsed = seqType?.GetField("elapsed", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
                seqPlaying = seqType?.GetProperty("Playing");
                if (seqElapsed == null || seqPlaying == null) { Check(false, "seqshots: no PcMegaSequence clock in Lustre.Player"); seqShotPrefix = null; return; }
            }
            foreach (var o in UnityEngine.Object.FindObjectsByType(seqType))
            {
                if (!(bool)seqPlaying.GetValue(o)) continue;
                if (seqSyncFrame < 0) SeqSync();
                ReseedNewParticles();
                float clock = (float)seqElapsed.GetValue(o);
                if (clock < seqShotNext * seqShotStep) return;
                string name = seqShotPrefix + "s_" + seqShotNext.ToString("00", System.Globalization.CultureInfo.InvariantCulture);
                PcInput.Shot(name);
                if (seqDiag) SeqDiag(name);
                Log("seqshots: " + name + " at scene clock " + clock.ToString("R", System.Globalization.CultureInfo.InvariantCulture) +
                    ", frame " + (Time.frameCount - seqSyncFrame) + " after the sync point (" + seqReseeded + " later particle systems seeded)");
                seqShotNext++;
                return;
            }
        }

        static int seqReseeded;
        static bool seqDiag;

        // seqshots ... diag: the state behind each picture, one line per object, to find where two runs part (diff the logs):
        // game time, cameras, Animator states, particle systems and every visible renderer's bounds and mesh size
        static void SeqDiag(string shot)
        {
            var inv = System.Globalization.CultureInfo.InvariantCulture;
            string V(Vector3 v) => v.x.ToString("F4", inv) + "," + v.y.ToString("F4", inv) + "," + v.z.ToString("F4", inv);
            string V4(Vector4 v) => v.x.ToString("G6", inv) + "," + v.y.ToString("G6", inv) + "," + v.z.ToString("G6", inv) + "," + v.w.ToString("G6", inv);
            string P(Transform t) { var s = t.name; for (t = t.parent; t != null; t = t.parent) s = t.name + "/" + s; return s; }
            var lines = new System.Collections.Generic.List<string>();
            lines.Add("time " + Time.time.ToString("R", inv) + " frame+" + (Time.frameCount - seqSyncFrame) + " random " + UnityEngine.Random.state.GetHashCode());
            foreach (var c in Camera.allCameras)
                lines.Add("camera " + P(c.transform) + " " + V(c.transform.position) + " " + V(c.transform.eulerAngles) + " fov " + c.fieldOfView.ToString("F3", inv));
            foreach (var an in UnityEngine.Object.FindObjectsByType<Animator>())
                if (an.isActiveAndEnabled && an.runtimeAnimatorController != null)
                    for (int l = 0; l < an.layerCount; l++)
                    {
                        var st = an.GetCurrentAnimatorStateInfo(l);
                        lines.Add("animator " + P(an.transform) + " L" + l + " " + st.fullPathHash + " " + st.normalizedTime.ToString("F4", inv) + (an.IsInTransition(l) ? " transition" : ""));
                    }
            foreach (var ps in UnityEngine.Object.FindObjectsByType<ParticleSystem>())
                lines.Add("particles " + P(ps.transform) + " n " + ps.particleCount + " t " + ps.time.ToString("F4", inv) + " seed " + ps.randomSeed);
            foreach (var r in UnityEngine.Object.FindObjectsByType<Renderer>())
            {
                if (!r.enabled || !r.gameObject.activeInHierarchy) continue;
                var mesh = r is SkinnedMeshRenderer sk ? sk.sharedMesh : r.GetComponent<MeshFilter>()?.sharedMesh;
                lines.Add("renderer " + P(r.transform) + " " + r.GetType().Name + " " + V(r.bounds.center) + " " + V(r.bounds.extents) +
                    (mesh != null ? " v" + mesh.vertexCount : "") + " " + V(r.transform.position) + " " + (r.sharedMaterial != null ? r.sharedMaterial.name : "-"));
                // the material values a script may drive (UV scroll, colours): each float / vector that differs shows in the diff
                var block = new MaterialPropertyBlock();
                r.GetPropertyBlock(block);
                foreach (var m in r.sharedMaterials)
                {
                    if (m == null) continue;
                    foreach (var name in m.GetPropertyNames(MaterialPropertyType.Float))
                        lines.Add("material " + P(r.transform) + " " + m.name + " " + name + " " +
                            (block.HasFloat(name) ? block.GetFloat(name) : m.GetFloat(name)).ToString("G6", inv));
                    foreach (var name in m.GetPropertyNames(MaterialPropertyType.Vector))
                        lines.Add("material " + P(r.transform) + " " + m.name + " " + name + " " +
                            V4(block.HasVector(name) ? block.GetVector(name) : m.GetVector(name)));
                }
            }
            lines.Sort(StringComparer.Ordinal);
            foreach (var l in lines) UnityEngine.Debug.Log("[PcTest] seqdiag " + shot + " " + l);
        }

        // Particle systems the scene spawns after the sync point pick a random seed (useAutoRandomSeed): restart each one the
        // frame it is first seen with the seed of its hierarchy path, so both runs draw the same particles
        static void ReseedNewParticles()
        {
            foreach (var ps in UnityEngine.Object.FindObjectsByType<ParticleSystem>())
            {
                if (!ps.useAutoRandomSeed) continue;
                bool playing = ps.isPlaying;
                ps.Stop(false, ParticleSystemStopBehavior.StopEmittingAndClear);
                ps.useAutoRandomSeed = false;
                ps.randomSeed = PathSeed(ps.transform);
                if (playing) ps.Play(false);
                seqReseeded++;
            }
        }

        static void SeqSync()
        {
            seqSyncFrame = Time.frameCount;
            UnityEngine.Random.InitState(0x5eed);
            int restarted = 0;
            foreach (var ps in UnityEngine.Object.FindObjectsByType<ParticleSystem>())
            {
                bool playing = ps.isPlaying;
                ps.Stop(false, ParticleSystemStopBehavior.StopEmittingAndClear);
                ps.useAutoRandomSeed = false;
                ps.randomSeed = PathSeed(ps.transform);
                if (playing) ps.Play(false);
                restarted++;
            }
            // clocks that run from before the scene (battle idle loops: their phase depends on how many frames the battle took to
            // get here): every playing Animator state and legacy Animation state back to its start, and the imported battle models'
            // own clocks (PcBattleModel, by reflection as above) to 0
            int animators = 0, models = 0;
            foreach (var an in UnityEngine.Object.FindObjectsByType<Animator>())
            {
                if (!an.isActiveAndEnabled || an.runtimeAnimatorController == null) continue;
                for (int l = 0; l < an.layerCount; l++)
                    an.Play(an.GetCurrentAnimatorStateInfo(l).fullPathHash, l, 0f);
                animators++;
            }
            foreach (var legacy in UnityEngine.Object.FindObjectsByType<Animation>())
                foreach (AnimationState state in legacy)
                    if (legacy.IsPlaying(state.name)) { state.time = 0f; animators++; }
            // the game's own animation graphs (AnimationPlayer, PokemonPlayable, BattleAnimationPlayer ...: PlayableGraph fields, not
            // Animator controllers): every looping clip, and every one-shot clip still running, back to its start
            // (the graphs sit on the behaviours or one object below them: BattlePokemonEntity -> AnimationPlayer ...)
            int clips = 0, graphs = 0;
            var flags0 = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic;
            var fieldCache = new System.Collections.Generic.Dictionary<Type, System.Reflection.FieldInfo[]>();
            var seen = new System.Collections.Generic.HashSet<object>(SameObject.Instance);
            System.Reflection.FieldInfo[] Fields(Type type)
            {
                if (fieldCache.TryGetValue(type, out var cached)) return cached;
                var list = new System.Collections.Generic.List<System.Reflection.FieldInfo>();
                for (var t = type; t != null && t != typeof(MonoBehaviour) && t != typeof(object); t = t.BaseType)
                    foreach (var f in t.GetFields(flags0 | System.Reflection.BindingFlags.DeclaredOnly))
                        if (f.FieldType == typeof(PlayableGraph) || (f.FieldType.IsClass && f.FieldType != typeof(string) &&
                            !typeof(UnityEngine.Object).IsAssignableFrom(f.FieldType) && f.FieldType.Assembly == type.Assembly))
                            list.Add(f);
                return fieldCache[type] = list.ToArray();
            }
            void Visit(object o, int depth)
            {
                if (o == null || !seen.Add(o)) return;
                foreach (var f in Fields(o.GetType()))
                {
                    if (f.FieldType == typeof(PlayableGraph))
                    {
                        var graph = (PlayableGraph)f.GetValue(o);
                        if (!graph.IsValid()) continue;
                        graphs++;
                        for (int r = 0; r < graph.GetRootPlayableCount(); r++) clips += RestartClips(graph.GetRootPlayable(r));
                    }
                    else if (depth > 0)
                        Visit(f.GetValue(o), depth - 1);
                }
            }
            foreach (var mb in UnityEngine.Object.FindObjectsByType<MonoBehaviour>())
                if (mb != null) Visit(mb, 2);
            // the game's effect material controllers (Effect.MaterialController, on the battle background's particle systems) draw their
            // UV offsets from a System.Random seeded when they were made: reseed each with its path and set its properties again
            int controllers = 0;
            var controllerType = typeof(PcTest).Assembly.GetType("Effect.MaterialController");
            var flags = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic;
            var create = controllerType?.GetMethod("CreateRandom", flags, null, new[] { typeof(int) }, null);
            var setup = controllerType?.GetMethod("SetupProperty", flags, null, Type.EmptyTypes, null);
            if (create != null && setup != null)
                foreach (var o in UnityEngine.Object.FindObjectsByType(controllerType))
                {
                    create.Invoke(o, new object[] { unchecked((int)PathSeed(((Component)o).transform)) });
                    setup.Invoke(o, null);
                    controllers++;
                }
            var modelType = Type.GetType("PcPlatform.PcBattleModel, Lustre.Player");
            if (modelType != null)
                foreach (var model in UnityEngine.Object.FindObjectsByType(modelType))
                {
                    foreach (var name in new[] { "elapsed", "blinkTime", "moveTime", "panelTime", "flowTime", "flowOffset", "waterV" })
                    {
                        var field = modelType.GetField(name, System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
                        if (field != null) field.SetValue(model, Convert.ChangeType(0, field.FieldType));
                    }
                    models++;
                }
            Log("seqshots: sync point (frame " + seqSyncFrame + ", capture rate " + Time.captureFramerate + "): shader time fixed, Random seeded, " + restarted + " particle systems restarted, "
                + animators + " animation states, " + clips + " clips of " + graphs + " animation graphs, " + controllers + " effect material controllers and "
                + models + " battle model clocks reset");
        }

        sealed class SameObject : System.Collections.Generic.IEqualityComparer<object>
        {
            internal static readonly SameObject Instance = new SameObject();
            public new bool Equals(object a, object b) => ReferenceEquals(a, b);
            public int GetHashCode(object o) => System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(o);
        }

        static int RestartClips(UnityEngine.Playables.Playable p)
        {
            if (!p.IsValid()) return 0;
            int n = 0;
            if (p.IsPlayableOfType<UnityEngine.Animations.AnimationClipPlayable>())
            {
                var clip = ((UnityEngine.Animations.AnimationClipPlayable)p).GetAnimationClip();
                if (clip != null && (clip.isLooping || p.GetTime() < clip.length)) { p.SetTime(0); n++; }
            }
            for (int i = 0; i < p.GetInputCount(); i++) n += RestartClips(p.GetInput(i));
            return n;
        }

        static uint PathSeed(Transform t)
        {
            uint h = 2166136261;
            for (; t != null; t = t.parent)
                foreach (char c in t.name + "/" + t.GetSiblingIndex())
                    h = (h ^ c) * 16777619;
            return h;
        }
    }

    /// <summary>seqshots: the fixed shader time for every later pass of the camera (PcUrpCameraFeature enqueues it while
    /// PcTest.TestShaderTime is set; test runs only).</summary>
    public sealed class PcTestTimePass : ScriptableRenderPass
    {
        sealed class Data
        {
            public UniversalGlobalShaderData globals;
            public float time, delta;
        }

        static bool logged, enqueued;
        static readonly System.Collections.Generic.HashSet<string> recordedFor = new System.Collections.Generic.HashSet<string>();

        internal static void Enqueue(ScriptableRenderer renderer, PcTestTimePass first, PcTestTimePass second)
        {
            if (!enqueued) { enqueued = true; UnityEngine.Debug.Log("[PcTest] seqshots: fixed shader time passes enqueued"); }
            renderer.EnqueuePass(first);
            renderer.EnqueuePass(second);
        }

        public override void RecordRenderGraph(RenderGraph renderGraph, ContextContainer frameData)
        {
            if (!(PcTest.TestShaderTime is float time)) return;
            var cam = frameData.Get<UniversalCameraData>().camera;
            if (cam != null && recordedFor.Add(cam.name + " " + renderPassEvent))
                UnityEngine.Debug.Log("[PcTest] seqshots: fixed shader time pass recorded (" + renderPassEvent + ", camera " + cam.name + ")");
            using (var builder = renderGraph.AddUnsafePass<Data>("Test: fixed shader time", out var data))
            {
                data.globals = frameData.Get<UniversalGlobalShaderData>();
                data.time = time;
                data.delta = 1f / Mathf.Max(1, Time.captureFramerate);
                builder.AllowGlobalStateModification(true);
                builder.AllowPassCulling(false);        // it writes no texture: the graph would cull it
                builder.SetRenderFunc(static (Data d, UnsafeGraphContext context) =>
                {
                    var g = d.globals.GetGlobal();
                    float t = d.time, last = t - d.delta;
                    g._Time = t * new Vector4(1f / 20f, 1f, 2f, 3f);
                    g._SinTime = new Vector4(Mathf.Sin(t / 8f), Mathf.Sin(t / 4f), Mathf.Sin(t / 2f), Mathf.Sin(t));
                    g._CosTime = new Vector4(Mathf.Cos(t / 8f), Mathf.Cos(t / 4f), Mathf.Cos(t / 2f), Mathf.Cos(t));
                    g.unity_DeltaTime = new Vector4(d.delta, 1f / d.delta, d.delta, 1f / d.delta);
                    g._TimeParameters = new Vector4(t, Mathf.Sin(t), Mathf.Cos(t), 0f);
                    g._LastTimeParameters = new Vector4(last, Mathf.Sin(last), Mathf.Cos(last), 0f);
                    g.Push(context.cmd);
                    // also as plain globals, for draws outside URP's constant buffer (command-buffer blits of the image effects)
                    context.cmd.SetGlobalVector("_Time", g._Time);
                    context.cmd.SetGlobalVector("_TimeParameters", g._TimeParameters);
                    if (!logged) { logged = true; UnityEngine.Debug.Log("[PcTest] seqshots: shader time fixed from here (t = " + t + ")"); }
                });
            }
        }
    }
}
#endif
