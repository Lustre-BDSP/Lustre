// Editor self-test of the Nuzlocke settings parser and run file (no game data needed).
//   python -I setup/lib/unity.py --method BdspNuzlockeTest.Run --marker "nuzlocke selftest OK" --quit
using System;
using System.Collections.Generic;
using System.Text;
using Nuzlocke;
using UnityEngine;

public static class BdspNuzlockeTest
{
    static int _fail;
    static readonly StringBuilder _log = new StringBuilder();

    static void Check(bool ok, string what)
    {
        if (!ok)
        {
            _fail++;
            _log.AppendLine("FAILED: " + what);
            UnityEngine.Debug.LogError("nuzlocke selftest FAILED: " + what);
        }
    }

    public static void Run()
    {
        _fail = 0;
        _log.Length = 0;
        var warn = NzConfig.Apply(new[] {
            "# comment", "", "enabled=1", "Permadeath = release", "dupes=species", "trades=gifts", "gifts=banned",
            "battle_items=balls_only", "level_cap=hard", "cap_offset=150", "sacrifice=9", "revives=2", "free_species=1, 4;7",
            "underground=hideaway", "methods=separate", "stages=single_or_nfe", "bogus=1", "no equals sign" });
        Check(NzConfig.On, "enabled");
        Check(NzConfig.Death == Permadeath.Release, "permadeath");
        Check(NzConfig.Dupes == DupesRule.Species, "dupes");
        Check(NzConfig.Trades == KindRule.Own && NzConfig.Gifts == KindRule.Banned, "trades/gifts");
        Check(NzConfig.Items == BattleItems.BallsOnly && NzConfig.LevelCap, "items/cap");
        Check(NzConfig.CapOffset == 99 && NzConfig.Sacrifice == 6 && NzConfig.Revives == 2, "int clamps");
        Check(NzConfig.FreeSpecies.Count == 3 && NzConfig.FreeSpecies.Contains(7), "number list");
        Check(NzConfig.Underground == UgRule.Hideaway && NzConfig.SeparateMethods, "underground/methods");
        Check(NzConfig.Stages == StageRule.SingleOrNfe, "stages");
        Check(warn.Count == 2, "warnings " + warn.Count + ": " + string.Join(" | ", warn));

        // run file round trip (no areas / deaths: their rows name the species through the game's message files)
        byte[] save = Encoding.ASCII.GetBytes("pretend save data");
        NzRun.Reset();
        NzRun.State = RunState.Active;
        NzRun.StartBadges = 2; NzRun.RevivesUsed = 1; NzRun.RevivesEarned = 3; NzRun.Sacrificed = 4; NzRun.LastCap = 17;
        NzRun.FirstCatchDone = true; NzRun.Graveyard = 39; NzRun.Starter = 0x1234567889abcdefUL;
        NzRun.Owned.Add(25); NzRun.PcUsed.Add(5); NzRun.Order.Add(0xdeadbeef00000001UL); NzRun.NeedNickname.Add(42);
        NzRun.Say("hello\tworld");
        byte[] file = NzRun.BuildSaveFile(save);
        string text = Encoding.UTF8.GetString(file);
        Check(text.StartsWith("NZLK\t1\n", StringComparison.Ordinal), "header");
        Check(text.Contains("\nstate\tactive\n") && text.Contains("\nmsg\thello world\n"), "rows: " + text);
        // crc32 of "123456789" is cbf43926
        Check(NzRun.Crc32(Encoding.ASCII.GetBytes("123456789"), 9) == 0xcbf43926u, "crc32");
        uint crc = NzRun.Crc32(save, save.Length);
        NzRun.Reset();
        NzRun.ApplyLoaded(file, crc, save.Length);
        Check(NzRun.State == RunState.Active && NzRun.StartBadges == 2 && NzRun.RevivesUsed == 1 && NzRun.RevivesEarned == 3
            && NzRun.Sacrificed == 4 && NzRun.LastCap == 17 && NzRun.FirstCatchDone && !NzRun.StartedAfterClear
            && NzRun.Graveyard == 39 && NzRun.Starter == 0x1234567889abcdefUL, "info/starter after load");
        Check(NzRun.Owned.Contains(25) && NzRun.PcUsed.Contains(5) && NzRun.Order.Count == 1 && NzRun.Order[0] == 0xdeadbeef00000001UL
            && NzRun.NeedNickname.Count == 1 && NzRun.NeedNickname[0] == 42 && NzRun.Messages.Count == 1, "lists after load");
        Check(NzRun.RevivesLeft == 4, "revives left " + NzRun.RevivesLeft);
        // another save's run file and a damaged one are dropped
        NzRun.ApplyLoaded(file, crc ^ 1, save.Length);
        Check(NzRun.State == RunState.None, "other save");
        // the damaged file must drop an ACTIVE run (after "other save" the state is already None)
        NzRun.ApplyLoaded(file, crc, save.Length);
        Check(NzRun.State == RunState.Active, "reloaded before damage");
        file[10] ^= 1;
        NzRun.ApplyLoaded(file, crc, save.Length);
        Check(NzRun.State == RunState.None, "damaged file");
        NzRun.Reset();
        NzConfig.Apply(new[] { "enabled=0" });
        Check(NzRun.BuildSaveFile(save) == null, "off + no run writes nothing");
        string result = _fail == 0 ? "nuzlocke selftest OK" : "nuzlocke selftest: " + _fail + " failed";
        _log.AppendLine(result);
        System.IO.File.WriteAllText("SetupWork/logs/nuzlocke_selftest.txt", _log.ToString());
        UnityEngine.Debug.Log(result);
        UnityEditor.EditorApplication.Exit(_fail == 0 ? 0 : 1);
    }
}
