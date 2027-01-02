#if !SWITCH
// PC platform layer: whether a mod (the National Dex, a character pack) was converted for a system like this one. Its mod.json says for which: "platform"
// (Unity's number), "astc" and "bc" (which textures were kept). The game's own file says the same in its fact "source" (PcPreparedFile).
using System;
using System.Collections.Generic;
using System.IO;
using PcConvert;
using UnityEngine;

namespace PcPlatform
{
    public static class PcFits
    {
        static int platform = -1;
        static bool astc, bc, card;

        // (asked once: SystemInfo answers on the main thread only)
        static void Look()
        {
            if (platform >= 0) return;
            PcPrepare.Target(out int p, out astc, out _, out _, out bc);
            // without a graphics card (--prepare) nothing is known of the one the mod will be shown with
            card = PcTarget.Other || SystemInfo.graphicsDeviceType != UnityEngine.Rendering.GraphicsDeviceType.Null && !PcPrepare.SoftwareRenderer();
            platform = p;
        }

        static bool Desktop(int p) => p == 19 || p == 24;

        /// <summary>Why a mod with this mod.json cannot be shown here, or null. What it does not say counts as right: the imports of the first versions.
        /// strict: a file that is only now being taken in. An installed one from Windows on Linux, or the other way round (one Lustre folder used from
        /// both), stays: the two have the same shaders and the same textures, and it may have worked for a long time.</summary>
        public static string Why(Dictionary<string, object> mod, bool strict, string name = null)
        {
            Look();
            if (mod != null && Text(mod, "id") != DataPlaces.NationalId && !PcData.BuiltIn && (Text(mod, "dotween") ?? Lustre.Graft.EditLayer.Pro) != PcGenerate.Tweens)
                return PcTarget.Phone ? PcSaid.Of("{0} was made by an older version of Lustre. Make it again on the computer: Options, Prepare for a phone.", name ?? Text(mod, "title") ?? "")
                    : "please import it again, this version of Lustre needs it in another form.";          // (a player with the other DOTween made it)
            if (mod == null || !mod.TryGetValue("platform", out var v) || v == null) return null;
            int made = Convert.ToInt32(v);
            bool Has(string key, bool without) => mod.TryGetValue(key, out var b) && b is bool yes ? yes : without;
            string source = DataSource.Of(PcData.Format, made, Has("astc", false), Has("bc", true)), other = DataSource.OtherSystem(source, platform);
            if (other == null && made != platform) other = "another system";
            if (other != null && (strict || !Desktop(made) || !Desktop(platform)))
                return PcTarget.Phone ? PcSaid.Of("{0} was made for {1}. Make it for this phone on the computer: Options, Prepare for a phone.", name ?? Text(mod, "title") ?? "", other) : "it was made for " + other + ". Please import it here from its download.";
            // (an installed mod's word only says what the card could show when it was imported, not that such textures are in it: one that worked goes on)
            if (card && (strict || PcTarget.Phone) && DataSource.ForAnotherCard(source, astc, bc, PcTarget.Phone || PcTarget.Ios || PcTarget.Android))
                return PcTarget.Phone ? PcSaid.Of("{0} was made for another kind of graphics card, and this phone cannot show its textures. Make it for this phone on the computer: Options, Prepare for a phone.", name ?? Text(mod, "title") ?? "")
                    : "it was made for another kind of graphics card, and this one cannot show its textures. Please import it here from its download.";
            return null;
        }

        /// <summary>The mod.json of a mod's folder or data file, or null.</summary>
        public static Dictionary<string, object> Manifest(string place)
        {
            string file = Path.Combine(place, "Lustre", "mod.json");
            try { return PackFiles.Exists(file) ? Json.Parse(PackFiles.ReadAllText(file)) as Dictionary<string, object> : null; }
            catch (Exception) { return null; }
        }

        internal static string Text(Dictionary<string, object> j, string key) => j != null && j.TryGetValue(key, out var v) && v != null ? Convert.ToString(v) : null;
    }
}
#endif
