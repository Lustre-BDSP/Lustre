#if !SWITCH
// Multiplayer stage 3: other players' REAL outfits in the game's own link play - Union Room, Colosseum, Underground.
//
// The rooms' OPC managers build each other player from its join data: the Union Room from its trainer-class avatar
// (UnionCharacterTable), the Colosseum and Underground from the dress index - read through THIS game's character slots, so a
// player whose slot holds a mod character showed up as whatever this game's slot holds. Here the station's session slot
// (MpRooms) gives the player's world-presence profile (MpWorld: a wardrobe position, colour, story parts - checked when it
// came) and the model is that character, loaded as MpWorldAvatars loads it. No profile yet (it comes when the session
// starts, so rarely): the game's own choice stands. Departure from the original in the Union Room (the trainer class model
// is replaced).
using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using File = PcConvert.PackFiles;                 // (also files inside Lustre data files)

namespace Udpr.Multiplayer
{
    public static class MpLooks
    {
        public struct Look
        {
            public string Bundle;          // "persons/field/<prefab>" - the prefab is named as the bundle's last part
            public string Prefab;
            public int Color;
            public byte Parts;
            public int Sex;                // 0 male, 1 female (the dress's)
            public PcPlatform.PcCharacters.PackChar Pack;    // a pack character no slot holds here: LoadPack, not Bundle
        }

        static void Log(string s) { UnityEngine.Debug.Log("[MpLooks] " + s); }

        /// <summary>The look of the player at a station of the current room; false = use the game's own choice.</summary>
        public static bool OfStation(int stationIndex, out Look look)
        {
            look = default;
            if (MpSession.Current == null) return false;
            int slot = MpRooms.SlotOfStation(stationIndex);
            if (slot < 0 || !MpWorld.Peers.TryGetValue((byte)slot, out var p) || !p.HasProfile) return false;
            string character = MpWardrobe.At(p.Profile.Look);
            string bundle = MpWardrobe.FieldBundle(character);
            int dress = MpWardrobe.DressOf(character);
            var pack = bundle == null ? PcPlatform.PcCharacters.FindPackChar(character) : null;
            if (pack != null)
            {
                // (the rooms match the loaded model by name: LoadPack names it after the character's folder)
                look.Pack = pack; look.Prefab = pack.Char; look.Color = p.Profile.Color; look.Parts = p.Profile.Parts; look.Sex = 0;
                return true;
            }
            if (bundle == null)
            {
                bundle = MpWardrobe.DefaultBundle(true);
                Log("station " + stationIndex + ": character " + character + " has no slot in this game's character choice - the default outfit stands in");
                dress = 0;
            }
            if (bundle == null) return false;
            look.Bundle = bundle;
            look.Prefab = bundle.Substring(bundle.LastIndexOf('/') + 1);
            look.Color = p.Profile.Color;
            look.Parts = p.Profile.Parts;
            look.Sex = dress >= 100 ? 1 : 0;
            return true;
        }

        // ------------------------------------------------------------------ link battles (the VS screen and the battle's trainers)

        static readonly HashSet<string> battleLogged = new HashSet<string>();

        /// <summary>(BattleMatchingManager.FinishMatching) The matching is over: borrowed dresses go back.</summary>
        public static void EndBattle() => PcPlatform.PcCharacters.ReturnBorrowed();

        /// <summary>A link battle's player at a station, as the game took it (dress number, colour, sex 0 male) -> that player's
        /// real look here: the dress this game shows their character with (a slot of this game), or a spare dress borrowed for
        /// a pack character no slot holds (PcCharacters.Borrow). This player's own station and players without a profile keep
        /// the game's values. (UIBattleMatching.LoadCharacterModel, BattleMatchingManager.GoBattle)</summary>
        public static void ForBattle(int stationIndex, ref int avatarId, ref int colorId, ref int sexId)
        {
            try
            {
                if (MpSession.Current == null || stationIndex == global::Dpr.BattleMatching.BattleMatchingWork.stationIndex) return;
                int slot = MpRooms.SlotOfStation(stationIndex);
                if (slot < 0 || !MpWorld.Peers.TryGetValue((byte)slot, out var p) || !p.HasProfile) return;
                string character = MpWardrobe.At(p.Profile.Look);
                int dress = MpWardrobe.DressOf(character);
                if (dress < 0)
                {
                    var pack = PcPlatform.PcCharacters.FindPackChar(character);
                    if (pack != null) dress = PcPlatform.PcCharacters.Borrow(pack, sexId != 0, avatarId);
                    if (dress < 0)
                    {
                        if (battleLogged.Add(character ?? "?")) Log("battle: character " + character + " cannot be shown here - the game's own outfit stands in");
                        return;
                    }
                    avatarId = dress; colorId = p.Profile.Color;          // (sex: the sender's - the borrowed dress is of that sex)
                    return;
                }
                avatarId = dress; colorId = p.Profile.Color; sexId = dress >= 100 ? 1 : 0;
            }
            catch (Exception e) { Log("battle look: " + e.GetType().Name); }
        }

        // ------------------------------------------------------------------ pack characters no slot holds here

        // read from their files (AssetBundle.LoadFromFileAsync, as the start menu's preview - PcCharacterPreview; the shared
        // protagonist bundles they need are open wherever players are drawn), one bundle per file for the whole session (Unity
        // refuses a second load of a file; loads of one file wait for each other) - closed when it ends (Reset). The game never
        // asks for these files itself: its slots do not change while it runs.
        static readonly HashSet<string> packLoading = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        static readonly Dictionary<string, (AssetBundle bundle, GameObject prefab)> packModels = new Dictionary<string, (AssetBundle, GameObject)>(StringComparer.OrdinalIgnoreCase);

        /// <summary>A pack character's field model (done(null) when it cannot be read).</summary>
        public static IEnumerator LoadPack(PcPlatform.PcCharacters.PackChar pack, Action<GameObject> done)
        {
            string path = PcPlatform.PcMods.Resolve(System.IO.Path.Combine(PcPlatform.PcData.Root, pack.Rel("field")));
            for (int w = 0; w < 1200 && packLoading.Contains(path); w++) yield return null;
            if (!packModels.TryGetValue(path, out var have))
            {
                if (!File.Exists(path)) { Log("no model file for " + pack.Id); done(null); yield break; }
                packLoading.Add(path);
                AssetBundleCreateRequest req = null;
                try { req = global::PcPlatform.PcBundles.LoadAsync(path); }
                catch (Exception e) { packLoading.Remove(path); Log(pack.Id + ": " + e.GetType().Name); done(null); yield break; }
                while (!req.isDone) yield return null;
                if (req.assetBundle == null) { packLoading.Remove(path); Log(pack.Id + ": the model did not load"); done(null); yield break; }
                var all = req.assetBundle.LoadAllAssetsAsync();
                while (!all.isDone) yield return null;
                GameObject prefab = null;
                foreach (var a in all.allAssets)
                    if (a is GameObject g && g.transform.parent == null && g.GetComponent<BaseEntity>() != null
                        && (prefab == null || g.GetComponentInChildren<SkinnedMeshRenderer>(true) != null)) prefab = g;
                if (prefab != null && prefab.name != pack.Char) prefab.name = pack.Char;
                have = (req.assetBundle, prefab);
                packModels[path] = have;
                packLoading.Remove(path);
                if (prefab == null) Log(pack.Id + ": no field model in its bundle");
            }
            done(have.prefab);
        }

        /// <summary>(MpSession) The session ended: the pack models read for it close.</summary>
        internal static void Reset()
        {
            PcPlatform.PcCharacters.ReturnBorrowed();
            battleLogged.Clear();
            foreach (var m in packModels.Values) if (m.bundle != null) m.bundle.Unload(true);
            packModels.Clear();
            packLoading.Clear();
        }

        /// <summary>The story parts (cap, shoes, Poketch) on a protagonist model, as the sender's game shows them.</summary>
        public static void ApplyParts(GameObject go, byte parts)
        {
            var player = go != null ? go.GetComponent<FieldPlayerEntity>() : null;
            if (player == null) return;
            player.hatVariation = (parts & (byte)MpWorld.Part.Cap) != 0 ? 0 : 1;
            player.shoesVariation = (parts & (byte)MpWorld.Part.Shoes) != 0 ? 0 : 1;
            player.watchVisibility = (parts & (byte)MpWorld.Part.Watch) != 0;
        }
    }
}
#endif
