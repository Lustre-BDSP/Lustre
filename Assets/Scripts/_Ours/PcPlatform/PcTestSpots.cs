#if !SWITCH
// -pcinput command for Spinda's spots (Dpr.PatcheelPattern). Our own (2026-12-23).
//   spots                    log every Spinda there is: the personality value its four spots stand for, and whether they are drawn there
//   spots <slot 1..6>|enemy|wild    ... one of them is drawn with that Pokemon's own spots (party, wild or enemy battler, visible wild one)
//   spots keep <slot>|enemy|wild    remembers that value
//   spots kept <slot>|enemy|wild    it still is the same Pokemon's value
//   spots kept seen          one of those drawn has the remembered value
using System.Collections.Generic;
using UnityEngine;

namespace PcPlatform
{
    public static partial class PcTest
    {
        static uint spotsKept;

        static uint SpotsOf(string who)
        {
            global::Pml.PokePara.PokemonParam p = null;
            if (who == "enemy") p = EnemyFirst();
            else if (who == "wild")
            {
                foreach (var s in PcRoaming.TestSymbols()) if (s.param.GetMonsNo() == global::Pml.MonsNo.PATTIIRU) p = s.param;
            }
            else p = PlayerWork.playerParty.GetMemberPointer((uint)(I(who) - 1));
            return p != null && !p.IsNull() && p.GetMonsNo() == global::Pml.MonsNo.PATTIIRU ? p.GetPersonalRnd() : 0u;
        }

        /// <summary>The values of the Spinda drawn now; one whose materials do not show its own four spots counts as none.</summary>
        static List<uint> SpotsSeen()
        {
            var seen = new List<uint>();
            foreach (var pattern in Object.FindObjectsByType<global::Dpr.PatcheelPattern>())
            {
                uint value = 0;
                string wrong = "";
                foreach (var spot in pattern.UVDatas)
                {
                    value = value << 8 | (uint)spot.value;
                    var uv = spot.UVs[spot.value];
                    var want = new Vector2(uv.x * -8f, uv.y * -8f);
                    var material = spot.renderer != null ? spot.renderer.sharedMaterial : null;
                    if (material == null || !material.HasProperty("_Col0Tex")) { wrong += " no material"; continue; }
                    var at = material.GetTextureOffset("_Col0Tex");
                    if ((at - want).sqrMagnitude > 1e-6f) wrong += " " + at.ToString("F3") + " instead of " + want.ToString("F3") + " (" + material.shader.name + ")";
                }
                Log("spots " + value.ToString("x8") + " " + pattern.transform.root.name + "/" + pattern.name + (wrong == "" ? " drawn right" : " WRONG:" + wrong));
                if (wrong == "") seen.Add(value);
            }
            return seen;
        }

        static bool SpotsStep(string[] a)
        {
            if (a.Length > 2 && a[1] == "keep")
            {
                spotsKept = SpotsOf(a[2]);
                Check(spotsKept != 0, "spots keep " + a[2] + " " + spotsKept.ToString("x8"));
                return true;
            }
            if (a.Length > 2 && a[1] == "kept" && a[2] != "seen")
            {
                uint now = SpotsOf(a[2]);
                Check(now == spotsKept && now != 0, "spots kept " + a[2] + " " + now.ToString("x8") + " (was " + spotsKept.ToString("x8") + ")");
                return true;
            }
            var seen = SpotsSeen();
            if (a.Length < 2) return true;
            uint want = a[1] == "kept" ? spotsKept : SpotsOf(a[1]);
            Check(want != 0 && seen.Contains(want), "spots " + a[1] + " " + want.ToString("x8") + " drawn");
            return true;
        }
    }
}
#endif
