#if !SWITCH
// Test commands for the wild Tera Pokemon (NatDex.TeraWild) and how rare they and the Alphas are.
//   wildtera sample <n> [all] [hidden | rod=<1-3>]     n rolls of this area's visible Pokemon (hidden: its encounters without them, rod: on that hook): how many
//                                                      Alphas and Tera Pokemon the two options give, each within its rules (all: every one a Tera Pokemon)
//   wildtera next [<type>]                             the next wild Pokemon that can be one is one
//   wildtera spawn <species> <form> [near=<n>] [still] [type=<t>]    one beside the player
//   wildtera count | counted                           counts the visible ones from now on; says how many came in how long, and how long a rare one was about
//   wildtera today                                     the type of every place today
//   assert wildtera visible <n> | party <slot> <type>
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using NatDex;
using Pml;
using Pml.PokePara;
using Pml.WazaData;

namespace PcPlatform
{
    public static partial class PcTest
    {
        static bool WildTeraStep(string[] a, float t)
        {
            string what = string.Join(" ", a);
            switch (a.Length > 1 ? a[1] : "")
            {
                case "next":
                    TeraWild.Force = true;
                    TeraWild.ForcedType = a.Length > 2 ? I(a[2]) : -1;
                    Check(TeraWild.On, what + ": the option is on");
                    return true;
                case "today":
                {
                    var zones = GameManager.mapInfo.ZoneData;
                    var types = zones.Where(z => !string.IsNullOrEmpty(z.PokePlaceName)).Select(z => z.PokePlaceName).Distinct().Select(p => TeraWildRules.TypeOf(p, DateTime.Now)).ToList();
                    Log(what + ": " + types.Count + " places, " + types.Distinct().Count() + " types; here " + TeraWild.Today());
                    return true;
                }
                case "count":
                    new UnityEngine.GameObject("PcTestWildCount").AddComponent<WildCount>();
                    return true;
                case "counted":
                {
                    var c = UnityEngine.Object.FindAnyObjectByType<WildCount>();
                    Check(c != null && c.All.Count > 0, what);
                    if (c == null) return true;
                    Log(string.Format(CultureInfo.InvariantCulture, "wildtera counted: {0:0} s of play, {1} wild ones came = {2:0} an hour, {3} Alphas, {4} Tera; one of these was about {5:0} % of the time, at most {6} at once",
                        c.Time, c.All.Count, c.All.Count * 3600f / c.Time, c.All.Count(s => s.alpha), c.All.Count(s => s.tera >= 0), 100f * c.RareTime / c.Time, c.Most));
                    Check(c.Most <= 1, "one rare one at a time");
                    UnityEngine.Object.Destroy(c.gameObject);
                    return true;
                }
                case "sample":
                    WildTeraSample(I(a[2]), Array.IndexOf(a, "all") > 0, Array.IndexOf(a, "hidden") > 0, Opt(a, "rod=") != null ? I(Opt(a, "rod=")) : 0);
                    return true;
                case "spawn":
                {
                    TeraWild.ForcedType = Opt(a, "type=") != null ? I(Opt(a, "type=")) : -1;
                    string why = PcRoaming.TestSpawn(I(a[2]), I(a[3]), Opt(a, "near=") != null ? I(Opt(a, "near=")) : 4, Array.IndexOf(a, "still") > 0, false, false, true);
                    if (why != null && t < 10f) return false;
                    Check(why == null, what + (why == null ? "" : ": " + why));
                    return true;
                }
            }
            Check(false, what + ": unknown");
            return true;
        }

        sealed class WildCount : UnityEngine.MonoBehaviour
        {
            internal readonly HashSet<PcRoaming.Symbol> All = new HashSet<PcRoaming.Symbol>();
            internal float Time, RareTime;
            internal int Most;
            void Update()
            {
                Time += UnityEngine.Time.deltaTime;
                int rare = 0;
                foreach (var s in PcRoaming.TestSymbols()) { All.Add(s); if (s.Rare) rare++; }
                if (rare > 0) RareTime += UnityEngine.Time.deltaTime;
                Most = Math.Max(Most, rare);
            }
        }

        static void WildTeraAssert(string[] a)
        {
            string what = string.Join(" ", a);
            if (a[2] == "visible") { int n = PcRoaming.TestSymbols().Count(s => s.tera >= 0); Check(n == I(a[3]), what + ": " + n); }
            else { int now = TeraTypes.Of(PlayerWork.playerParty.GetMemberPointer((uint)(I(a[3]) - 1))); Check(now == I(a[4]), what + ": " + now); }
        }

        static void WildTeraSample(int n, bool all, bool hidden, int rod)
        {
            if (hidden && PcRoaming.Mode != 0) { Check(false, "wildtera sample: visible wild Pokemon are on"); return; }
            var player = EntityManager.activeFieldPlayer;
            bool seen = !hidden && rod == 0;
            int alphas = 0, teras = 0, bad = 0, stellar = 0, moves = 0, legends = 0;
            string first = null;
            int today = TeraWild.Today();
            for (int i = 0; i < n; i++)
            {
                var result = rod == 0 ? global::Dpr.Field.FieldEncount.PcRollSymbol(player != null && player.IsSwim()) : Bite((global::FishingRod)rod, default);
                if (result == null) { Check(false, "wildtera sample: no wild Pokemon here"); return; }
                int level = result.Level[0];
                TeraWild.Force = all;
                var party = rod > 0 ? PcAlphas.Fished(result.Enemy[0], level, MonsNo.NULL, 1, null, 255, 65535, 255, 65535, 0, 0, 0)
                    : seen ? PcAlphas.VisibleParty(result, true, true) : FieldManager.Instance.PcSymbolParty(result);
                TeraWild.Force = false;
                var p = party.GetMemberPointer(0);
                bool legend = global::PcRandomizer.IsLegendary((int)p.GetMonsNo()), alpha = PcAlphas.Marked(p);
                if (legend) legends++;
                var stored = TeraTypes.Stored(p);
                bool tera = stored.State == TeraTypeRecord.State.Stored;
                if (alpha) alphas++;
                if (tera) teras++;
                bool ok = !(alpha && tera) && !(legend && (alpha || tera)) && (!all || tera || legend) && (alpha || tera || p.GetLevel() == level);
                if (tera)
                {
                    int type = stored.Type, perfect = 0, bonus = (int)p.GetLevel() - level;
                    if (type == TeraBattle.Stellar) stellar++;
                    for (int s = 0; s < 6; s++) if (p.GetNativeTalentPower((PowerID)s) == AlphaRules.MaxIV) perfect++;
                    for (byte s = 0; s < 4; s++)
                        if (p.GetWazaNo(s) != WazaNo.NULL && WazaDataSystem.IsDamage(p.GetWazaNo(s)) && WazaDataSystem.GetType(p.GetWazaNo(s)) == type) { moves++; break; }
                    p.SetItem(0);
                    var bytes = new byte[CoreParam.DATASIZE];
                    p.Serialize_Core(bytes);
                    var again = global::Udpr.Multiplayer.MpPeerData.Pokemon(bytes, out string why);
                    ok &= perfect >= AlphaRules.PerfectIVs && bonus >= 0 && bonus <= AlphaRules.MaxBonus && p.GetHp() == p.GetMaxHp() && TeraWild.Of(p) == type
                        && (type == today || type == TeraBattle.Stellar && Rifts.Champion) && (PcAlphas.Cap() == 0 || p.GetLevel() <= Math.Max(level, PcAlphas.Cap()))
                        && again != null && TeraWild.Of(again) == type;
                    if (!ok) first ??= why;
                }
                if (!ok) { bad++; first ??= AlphaText(p) + " type " + stored.Type + " rolled at " + level; }
            }
            // (a legendary one in the area's list can be neither)
            double can = n - legends, wantA = PcAlphas.On && !all ? can / Math.Max(1, AlphaRules.OneIn(PcGameOptions.Get(PcAlphas.Key), seen)) : 0;
            double wantT = all ? can : TeraWild.On && PcMegaSequence.HasTeraMedia(today) ? (can - wantA) / Math.Max(1, AlphaRules.OneIn(PcGameOptions.Get(TeraWild.Key), seen)) : 0;
            bool near(int got, double want) => want == 0 ? got == 0 : Math.Abs(got - want) <= 4.5 * Math.Sqrt(want) + 1;
            bool champion = Rifts.Champion && PcMegaSequence.HasTeraMedia(TeraBattle.Stellar);
            Check(bad == 0 && near(alphas, wantA) && near(teras, wantT) && near(stellar, champion ? teras / (double)TeraWildRules.StellarOneIn : 0),
                string.Format(CultureInfo.InvariantCulture, "wildtera sample{0}: {1} rolls, {2} Alphas (expected {3:0}), {4} Tera (expected {5:0}), {6} of them Stellar, {7} with an attack of their type {8}, cap {9}{10}",
                    rod > 0 ? " rod " + rod : hidden ? " hidden" : "", n, alphas, wantA, teras, wantT, stellar, moves, today, PcAlphas.Cap(), bad > 0 ? "; " + bad + " wrong, first: " + first : ""));
        }
    }
}
#endif
