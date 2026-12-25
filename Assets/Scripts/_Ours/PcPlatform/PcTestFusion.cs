#if !SWITCH
// Tests of fused Pokemon (PcTest op "fusion", and "assert fusion").
//   fusion keep <name> <slot 1-6>        the party member's 344 save bytes, kept in a file of the test's own save folder
//   fusion same <name> <slot 1-6>        PASS when the member there has exactly the kept bytes
//   fusion stored <name> <record 0-3>    PASS when the partner in that record has exactly the kept bytes
//   fusion damage <record 0-3> <byte>    one bit of that record's byte is flipped in the loaded save (byte -1: the block's mark)
//   fusion forget                        the loaded save's block is emptied
//   fusion hold <slot 1-6> <item>        the party member gets the item and takes the form it gives, as the menus do
//   fusion egg <slot 1-6>                the party member becomes an Egg
//   fusion peer                          what another player's game may send: real fusions pass for a battle, never for a trade,
//                                        impossible ones do not pass
//   fusion keepblock <name>, fusion block <name>     the block's bytes: kept, compared with the kept ones
//   assert fusion <record 0-3> empty|stored|damaged
using System;
using System.IO;

namespace PcPlatform
{
    public static partial class PcTest
    {
        static string KeptFile(string name) => Path.Combine(UnityEngine.Application.persistentDataPath, "test_fusion_" + name + ".bin");

        static byte[] Member(int slot)
        {
            if (slot < 1 || slot > PartyCount()) return Array.Empty<byte>();
            var b = new byte[global::Pml.PokePara.PokemonParam.DATASIZE];
            PlayerWork.playerParty.GetMemberPointer((uint)(slot - 1)).Serialize_Full(b);
            return b;
        }

        static void Same(string what, string name, byte[] now)
        {
            var kept = File.Exists(KeptFile(name)) ? File.ReadAllBytes(KeptFile(name)) : Array.Empty<byte>();
            int first = -1, n = 0;
            for (int i = 0; i < Math.Min(kept.Length, now.Length); i++)
                if (kept[i] != now[i]) { if (first < 0) first = i; n++; }
            Check(now.Length > 0 && kept.Length == now.Length && n == 0, "fusion: " + what + " has the bytes kept as " + name + " (" + now.Length + " of " + kept.Length +
                (n > 0 ? ", " + n + " differ from byte " + first : "") + ")");
        }

        static bool FusionStep(string[] a)
        {
            var save = PlayerWork.instance._saveData;
            switch (a[1])
            {
                case "keep":
                    var b = Member(I(a[3]));
                    if (b.Length > 0) File.WriteAllBytes(KeptFile(a[2]), b);
                    Check(b.Length > 0, "fusion keep: party member " + a[3] + " as " + a[2]);
                    return true;
                case "same":
                    Same("party member " + a[3], a[2], Member(I(a[3])));
                    return true;
                case "stored":
                {
                    var part = new byte[global::Pml.PokePara.PokemonParam.DATASIZE];
                    if (save.tvDataOld != null) Buffer.BlockCopy(save.tvDataOld, 16 + I(a[3]) * 364 + 16, part, 0, part.Length);
                    Same("record " + a[3], a[2], part);
                    return true;
                }
                case "damage":
                    save.tvDataOld[a[3] == "-1" ? 0 : 16 + I(a[2]) * 364 + I(a[3])] ^= 1;
                    Log("fusion damage: record " + a[2] + " byte " + a[3]);
                    return true;
                case "hold":
                {
                    var p = PlayerWork.playerParty.GetMemberPointer((uint)(I(a[2]) - 1));
                    p.SetItem((ushort)I(a[3]));
                    ushort next = p.GetNextFormNoFromHoldItem(p.GetItem());
                    p.ChangeFormNo(next, null);
                    Log("fusion hold: party member " + a[2] + " holds " + a[3] + ": form " + p.GetFormNo() + ", types " + p.GetType1() + " " + p.GetType2() + ", ability " + (int)p.GetTokuseiNo());
                    return true;
                }
                case "egg":
                    PlayerWork.playerParty.GetMemberPointer((uint)(I(a[2]) - 1)).ChangeEgg();
                    Log("fusion egg: party member " + a[2]);
                    return true;
                case "peer":
                    foreach (var rule in global::NatDex.Fusion.Rules)
                    {
                        Peer(rule.Host, rule.Form, rule.Move, true, "a real fusion");
                        Peer(rule.Host, 0, 0, true, "the Pokemon alone", true);
                        Peer(rule.Host, rule.Form == 1 ? 2 : 1, rule.Host == 646 ? (rule.Form == 1 ? 558 : 559) : rule.Move, false, "with the other form's move");
                    }
                    Peer(800, 3, 0, false, "Ultra Necrozma outside a battle");
                    Peer(646, 0, 554, false, "Kyurem alone with Ice Burn");
                    Peer(483, 1, 0, true, "Origin Dialga with its crystal", true, 1777);
                    Peer(483, 1, 0, false, "Origin Dialga with the Adamant Orb", false, 135);
                    Peer(483, 0, 0, true, "Dialga with the Adamant Orb", true, 135);
                    Peer(1017, 2, 0, true, "Ogerpon with its mask", true, 2408);
                    Peer(773, 9, 0, false, "Silvally without a Memory");
                    Peer(718, 4, 0, false, "Complete Zygarde outside a battle");
                    Peer(720, 1, 0, true, "Hoopa Unbound", true);
                    return true;
                case "forget":
                    Array.Clear(save.tvDataOld, 0, save.tvDataOld.Length);
                    Log("fusion forget");
                    return true;
                case "keepblock":
                    File.WriteAllBytes(KeptFile(a[2]), save.tvDataOld ?? Array.Empty<byte>());
                    Log("fusion keepblock " + a[2]);
                    return true;
                case "block":
                    Same("the save's block", a[2], save.tvDataOld ?? Array.Empty<byte>());
                    return true;
            }
            Check(false, "fusion: what is " + a[1]);
            return true;
        }

        static void Peer(int species, int form, int move, bool good, string what, bool trade = false, int item = 0)
        {
            var p = new global::Pml.PokePara.PokemonParam((global::Pml.MonsNo)species, 60, 12345UL);
            p.ChangeFormNo((ushort)form, null);
            if (move != 0) p.SetWaza(0, (global::Pml.WazaNo)move);
            if (item != 0) p.SetItem((ushort)item);
            var core = new byte[global::Pml.PokePara.CoreParam.DATASIZE];
            p.Serialize_Core(core);
            bool battle = global::Udpr.Multiplayer.MpPeerData.Pokemon(core, out string why) != null;
            bool traded = global::Udpr.Multiplayer.MpPeerData.Traded(core, out string whyNot) != null;
            Check(battle == good && traded == trade, "fusion peer: " + species + " form " + form + " move " + move + " (" + what + "): battle " + battle + (battle ? "" : " [" + why + "]") +
                ", trade " + traded + (traded ? "" : " [" + whyNot + "]"));
        }

        static void FusionAssert(string[] a)
        {
            var now = global::NatDex.Fusion.Look(I(a[2]));
            Check(string.Equals(now.ToString(), a[3], StringComparison.OrdinalIgnoreCase), "fusion record " + a[2] + " is " + a[3] + " (is " + now + ")");
        }
    }
}
#endif
