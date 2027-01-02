#if !SWITCH
// -pcinput commands for the visible wild Pokemon a session shares (MpWild, PcRoamShared.cs).
//   wild log                                    each one the host told: number, what it is, owner, holder, place; and what stands here
//   wild wait <species> <state> [timeout s]     until one of that species is: here (on the field), own, puppet, held, free, gone
//   wild touch <species> [held]                 this player touches it, as walking into it does (held: somebody has it - no question goes out)
//   wild to <species> [cells]                   cheat: the player beside it, that many cells to the south (default 2)
//   wild count <min> <max>                      so many are known in this area
//   wild roll on|off                            whether this player's game rolls new ones (off: only those of `lively spawn`)
//   wild clear                                  this player's own go, for everybody
//   wild takeback                               (host) every held one goes back to the field, as if its holder had not begun in time
//   wild raw <byte...>                          a frame past this side's checks
using Udpr.Multiplayer;
using UnityEngine;

namespace PcPlatform
{
    public partial class PcRoaming
    {
        internal static Symbol TestShared(int species)
        {
            if (instance != null)
                foreach (var s in instance.symbols) if (s.share != null && s.go != null && (int)s.param.GetMonsNo() == species) return s;
            return null;
        }
        internal static Symbol TestShared(MpWild.Shared known)
        {
            if (instance != null)
                foreach (var s in instance.symbols) if (s.share == known && s.go != null) return s;
            return null;
        }
        internal static bool TestNoRoll;
        internal static void TestClear()
        {
            if (instance == null) return;
            for (int i = instance.symbols.Count - 1; i >= 0; i--)
            {
                var s = instance.symbols[i];
                if (s.puppet || instance.PassOn(s, true)) continue;
                instance.symbols.RemoveAt(i);
                instance.Leave(s, false);
            }
        }
        internal static bool TestAsk(Symbol s) { return instance.Ask(s); }
    }

    public static partial class PcTest
    {
        static MpWild.Shared WildOf(int species)
        {
            foreach (var s in MpWild.Known.Values) if (!s.Dropped && s.Param != null && (int)s.Param.GetMonsNo() == species) return s;
            return null;
        }

        static string WildText(MpWild.Shared s)
        {
            var p = s.Param;
            var on = p != null ? PcRoaming.TestShared(s) : null;
            return "#" + s.Id + " " + (p == null ? "not in this game" : (int)p.GetMonsNo() + "/" + p.GetFormNo() + " Lv " + p.GetLevel() + " " + p.GetSex() + (p.IsRare() ? " shiny" : "")
                + (PcAlphas.Shown(p) ? " alpha" : "") + " " + p.GetPersonalRnd().ToString("x8")) + " owner " + s.Owner + (s.Mine ? " (me)" : "") + " holder " + s.Holder
                + " at " + s.Pos.x.ToString("F1") + "," + s.Pos.z.ToString("F1")
                + (on != null ? (on.puppet ? ", puppet at " : ", own at ") + on.go.transform.position.x.ToString("F1") + "," + on.go.transform.position.z.ToString("F1") : ", not out here");
        }

        static bool WildStep(string[] a, float t)
        {
            switch (a.Length > 1 ? a[1] : "")
            {
                case "log":
                    Log("wild: " + MpWild.Known.Count + " known, sharing " + PcRoaming.Sharing + ", " + PcRoaming.TestSymbols().Count + " on the field");
                    foreach (var s in MpWild.Known.Values) Log("wild " + WildText(s));
                    return true;
                case "wait":
                {
                    var known = WildOf(I(a[2]));
                    var on = PcRoaming.TestShared(I(a[2]));
                    bool ok = a[3] == "gone" ? known == null && on == null
                        : a[3] == "here" ? on != null
                        : a[3] == "own" ? on != null && known != null && known.Mine && !on.puppet
                        : a[3] == "puppet" ? on != null && known != null && !known.Mine && on.puppet
                        : a[3] == "held" ? known != null && !known.Free
                        : a[3] == "free" && known != null && known.Free;
                    float limit = a.Length > 4 ? F(a[4]) : 20f;
                    if (ok || t >= limit) Log("wild " + a[2] + ": " + (known != null ? WildText(known) : "none") + " after " + t.ToString("F1") + " s");
                    return Wait(ok, t, limit, "wild wait " + a[2] + " " + a[3]);
                }
                case "touch":
                {
                    var on = PcRoaming.TestShared(I(a[2]));
                    bool asked = on != null && PcRoaming.TestAsk(on);
                    Check(on != null && asked != (a.Length > 3 && a[3] == "held"), "wild touch " + a[2] + (on == null ? ": not here" : ""));
                    return true;
                }
                case "to":
                {
                    var known = WildOf(I(a[2]));
                    if (known == null) { Check(false, "wild to " + a[2]); return true; }
                    var player = EntityManager.activeFieldPlayer;
                    player.SetPositionDirect(new Vector3(known.Pos.x, player.worldPosition.y, known.Pos.z - (a.Length > 3 ? F(a[3]) : 2f)));
                    return true;
                }
                case "count":
                    Check(MpWild.Known.Count >= I(a[2]) && MpWild.Known.Count <= I(a[3]), "wild count " + a[2] + ".." + a[3] + " (" + MpWild.Known.Count + ")");
                    return true;
                case "roll": PcRoaming.TestNoRoll = a[2] == "off"; return true;
                case "takeback": MpWild.TestTakeBack(); return true;
                case "clear": PcRoaming.TestClear(); return true;
                case "raw":
                {
                    var frame = new byte[a.Length - 2];
                    for (int i = 0; i < frame.Length; i++) frame[i] = (byte)I(a[i + 2]);
                    MpWild.TestSendRaw(frame);
                    return true;
                }
            }
            Check(false, "unknown: " + string.Join(" ", a));
            return true;
        }
    }
}
#endif
