// PC platform layer: Violet's scenes of a Tera Raid (shield, cheers, the boss's actions, its fall, the defeat), converted and played like the scene of a
// move: each has a number past every move's. With them the one in which a wild Terastallized Pokemon's crystal breaks and it stays. Only names of files are written here; the files come from the player's own copy of the game.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using File = PcConvert.PackFiles;
using Directory = PcConvert.PackFolders;

namespace PcConvert
{
    internal static class RaidScenes
    {
        internal const int ShieldUp=9001, ShieldDown=9002, CheerAttack=9003, CheerDefence=9004, CheerHeal=9005,
            ResetBoss=9006, Drain=9007, ResetPlayers=9008, Down=9009, Lost=9010, First=ShieldUp, Last=Lost,
            WildBreaks=9011, End=WildBreaks;                // (not a raid's: a game without it has raids all the same)

        const string Effects="effect/battle_ej/", Cheers=Effects+"ej_raid_cheer/ej_raid_cheer_";
        // The bank that stays on the boss while its shield is up. The timeline emits it once and Violet's battle keeps it
        // (ResidentEffectVisible); the player here does the same (PcRaidShield).
        internal const string Loop="raid_powercharge_loop", LoopBank=Effects+"ej_raid_powercharge/ej_raid_powercharge_loop_shield.ptcl";

        internal static bool Is(int id)=>id is >=First and <=End;

        // A scene's folder of effects, or a cheer's word in the names of the cheers' shared folder.
        static string Name(int id)=>id switch
        {
            ShieldUp=>"ej_raid_powercharge", ShieldDown=>"ej_raid_powercharge_success",
            CheerAttack=>"cheerful", CheerDefence=>"powerful", CheerHeal=>"soft",
            ResetBoss=>"ej_raid_special01", Drain=>"ej_raid_special02", ResetPlayers=>"ej_raid_special03",
            Down=>"ej_raid_down", Lost=>"ej_raid_lose01", WildBreaks=>"ej_transform_down_wild", _=>null
        };
        // The names in the files are those of the trainer's pose. What each is for shows in its light on the team: red, blue, green, in the order of Violet's menu.
        static string Cheer(int id)=>id switch { CheerAttack=>"ej_raid_cheer01", CheerDefence=>"ej_raid_cheer02", CheerHeal=>"ej_raid_cheer03", _=>null };

        internal static string Timeline(int id)=>!Is(id) ? null : Cheer(id) is string cheer ? $"demo/ej/{cheer}/{cheer}.trtml" : $"{Effects}{Name(id)}/{Name(id)}.trtml";

        // An archive names a pack by its first file's path without the slashes.
        internal static int Pack(string pack)
        {
            const string arc="arc/", effect=arc+"effectbattle_ej", demo=arc+"demoej";
            for (int id=First;id<=End;id++)
                if (Cheer(id) is string cheer ? pack.StartsWith(demo+cheer+cheer,StringComparison.Ordinal) ||
                        pack.StartsWith(effect+"ej_raid_cheerej_raid_cheer_"+Name(id),StringComparison.Ordinal)
                    : pack.StartsWith(effect+Name(id)+Name(id),StringComparison.Ordinal)) return id;
            return -1;
        }

        // A cheer's scene object is not in the archive: Violet binds its effects by name in its code. Each is bound to the bank of its name;
        // "_TR03" has none and is left out.
        internal static List<(string target,string resource)> CheerBindings(int id)
        {
            var found=new List<(string,string)>();
            if (Cheer(id)==null) return found;
            for (int n=1;n<=2;n++) found.Add(($"ef_raid_cheer_{Name(id)}_TR0{n}",$"{Cheers}{Name(id)}_TR0{n}.ptcl"));
            for (int n=1;n<=4;n++) found.Add(($"ef_cheer_{Name(id)}_{n}",$"{Cheers}{Name(id)}.ptcl"));
            return found;
        }

        // A raid scene borrows effects of the Terastallization's end. They are copied beside it, as the player looks for a scene's banks in its own
        // folder. Three that ej_raid_down names are in no archive of the game: their bindings go.
        internal static List<(string target,string resource)> Borrow(TrinityArchive archive,string folder,List<(string target,string resource)> bindings)
        {
            var kept=new List<(string,string)>();
            foreach (var (target,resource) in bindings)
            {
                string file=Path.Combine(folder,TrinityArchive.Hash(resource).ToString("x16")+Path.GetExtension(resource));
                if (!File.Exists(file))
                {
                    if (!resource.EndsWith(".ptcl",StringComparison.Ordinal) || !archive.Has(resource)) continue;
                    File.WriteAllBytes(file,archive.Read(resource));
                }
                kept.Add((target,resource));
            }
            return kept;
        }

        // ---- playback

        /// <summary>Which of a scene's tracks belong to our raid: four on one side, everybody at once.</summary>
        internal static bool Condition(string field,string value)=>field switch
        {
            "Mode"=>value!="NoRaid",
            "Rule"=>value is "Raid" or "NoSingle" or "NoDouble",
            "TargetMulti"=>value is "DEF01" or "DEF02" or "DEF03" or "DEF04",
            "SelfOther"=>value=="Self",
            "BattleMode"=>value=="CommandBattle",
            "Camera"=>value=="BattleCamera",
            "PokeNushi"=>value=="DefNoNushi",
            _=>false
        };

        // What has no counterpart in this battle: the picture's own camera of the cheers (BDSP's stays), the game's message window (the battle prints our
        // line), its music, and tracks of effects that are not there.
        internal static bool Plays(TrinityTimeline.Cue cue,ISet<string> bound,ISet<string> emitted)=>
            !(cue.Target is "CAM" or "CAM_POS" or "CAM_TRG" or "BGM") && !cue.Command.StartsWith("Title/Battle/Message",StringComparison.Ordinal) &&
            !(emitted.Contains(cue.Target) && !bound.Contains(cue.Target)) && cue.Target!=Loop &&
            !(cue.Command.StartsWith("GameObject/",StringComparison.Ordinal) && Loose(cue,emitted));

        static bool Loose(TrinityTimeline.Cue cue,ISet<string> emitted)=>
            !emitted.Contains(cue.Target) && !TrinityTimeline.ActorNode(cue.Target) && cue.Command is "GameObject/SetScale" or "GameObject/Attach" or "GameObject/Detach" or "GameObject/AttachTransform";
    }
}
