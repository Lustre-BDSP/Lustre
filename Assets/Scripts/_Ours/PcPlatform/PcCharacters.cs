#if !SWITCH
// PC platform layer: who wears which outfit - the protagonist's outfit slots filled with other characters.
//
// Dechibified Platinum's "Character Replacement App" (a Windows program) fills the 24 outfit slots of the protagonists (Lucas
// fc0001_00, _12.._22 and Dawn fc0002_.., field "persons/field/<graphic>", battle "persons/battle/<graphic>") with characters of
// the player's choice: it copies each one's field and battle bundles into the slot, renaming only the model's root object to the
// slot's name, and writes its pictures into the slot's battle-intro cut-ins (encseq/tex|tex_b/p{colour}{outfit:D3}), then the
// player copies 273 files into the mod. Here the choice is made in the start menu (Play restarts the player
// anyway) and nothing is copied: a slot's files are read from the chosen character's (PcMods.Resolve -> Redirect), and the model's
// root object gets the slot's name as it loads (AssetBundleCache.loadedAssets -> Loaded). A character is in one slot at a time:
// choosing one swaps the two slots (two slots reading the same bundle would load its files twice - Unity refuses that).
//
// The choice: settings.ini outfits_<game> = <slot>:<character>,... (field graphics, e.g. fc0001_12:fc0002_15), one per game.
// The characters are the outfits' own models (the mod's, or the game's), and the characters of the imported Playable Characters
// packs (any pack imported, the Characters page grouped by pack): a character pack is a mod with
// base "characters" (ModImport converted its <c>/field/<c> and <c>/battle/<c>, kept icons/ and name.txt), chosen as
// "<pack id>/<c>". Its cut-in pictures are PNGs, not bundles: the slot's own cut-in loads and its texture is swapped (Loaded).
using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using File = PcConvert.PackFiles;                 // (also files inside Lustre data files)
using Directory = PcConvert.PackFolders;

namespace PcPlatform
{
    public static class PcCharacters
    {
        // PcMods (the player's own assembly, no game code) calls in through these
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void PlugIntoMods()
        {
            PcMods.CharacterPacksChanged = ForgetPacks;
            PcMods.CharactersActive = () => Any || Borrowing;
            PcMods.CharacterRedirect = Redirect;
        }

        public sealed class Outfit
        {
            public int Index;                         // CharacterDressData Index = PlayerWork.playerFashion
            public string Field, Battle, Label;       // graphics (fc0001_12, pc0001_12), the style name's message label
        }

        static Dictionary<string, string> choice;                    // slot field graphic -> character field graphic
        static Dictionary<string, string> files;                     // rel path (lower) -> what to read instead: another rel path, or the whole path of a pack's file
        static Dictionary<string, (string from, string to)> renames; // bundle name (lower) -> root object rename
        static string builtFor;
        static readonly Dictionary<string, (string own, string put)> own = new Dictionary<string, (string, string)>(StringComparer.OrdinalIgnoreCase);
        static Dpr.Message.LabelData[] styleLabels;                   // the style name file as it loaded (before MessageManager is ready) // style label -> texts
        static int logged, renamesLogged;

        static string Key => "outfits_" + PcMods.Game;

        // ---- the character packs

        public sealed class PackChar
        {
            public string Id, Char, Name, Dir;          // "<pack id>/<c>", the folder name, name.txt, its folder in the data
            /// <summary>Its model's bundle, "field" or "battle": a whole path, as the mods are not in the game's data (PcMods.Resolve takes it as it is).</summary>
            public string Model(string kind) => Path.Combine(Dir, kind, Char);
            /// <summary>The cut-in picture for a skin colour (icons/<c>_<kind>_<colour>.png, else icons/<c>_<kind>.png), null without.</summary>
            public string Icon(string kind, int colour)
            {
                string a = Path.Combine(Dir, "icons", Char + "_" + kind + "_" + colour + ".png"), b = Path.Combine(Dir, "icons", Char + "_" + kind + ".png");
                return File.Exists(a) ? a : File.Exists(b) ? b : null;
            }
        }

        public sealed class Pack
        {
            public PcMods.Mod Mod;
            public List<PackChar> Chars = new List<PackChar>();
            /// <summary>Its title without the series name every Dechibified pack carries ("Playable Characters G01" -> "G01").</summary>
            public string Name => Mod.Title.StartsWith("Playable Characters ", StringComparison.OrdinalIgnoreCase)
                ? Mod.Title.Substring("Playable Characters ".Length) : Mod.Title;
        }

        static List<Pack> packs;

        /// <summary>The imported character packs that are on, their characters by folder.</summary>
        public static List<Pack> Packs()
        {
            if (packs != null) return packs;
            packs = new List<Pack>();
            foreach (var m in PcMods.Installed)
            {
                if (m.Base != PcConvert.ModImport.CharacterPacks || !PcMods.IsOn(m)) continue;
                var p = new Pack { Mod = m };
                string aa = Path.Combine(m.Dir, "AssetAssistant");
                if (!Directory.Exists(aa)) continue;
                var dirs = new List<string>(Directory.GetDirectories(aa));
                dirs.Sort(StringComparer.OrdinalIgnoreCase);
                foreach (var d in dirs)
                {
                    string c = Path.GetFileName(d);
                    if (!File.Exists(Path.Combine(d, "field", c)) || !File.Exists(Path.Combine(d, "battle", c))) continue;
                    string name = c;
                    try { string n = File.ReadAllText(Path.Combine(d, "name.txt")).Trim(); if (n.Length > 0) name = n; } catch (Exception) { }
                    p.Chars.Add(new PackChar { Id = m.Id + "/" + c, Char = c, Name = name, Dir = d });
                }
                if (p.Chars.Count > 0) packs.Add(p);
            }
            packs.Sort((a, b) => string.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase));    // (BDSP, G00, G01 ... NPCs)
            return packs;
        }

        public static void ForgetPacks() { packs = null; files = null; builtFor = null; }

        public static PackChar FindPackChar(string id)
        {
            if (id == null || id.IndexOf('/') < 0) return null;
            foreach (var p in Packs()) foreach (var c in p.Chars) if (string.Equals(c.Id, id, StringComparison.OrdinalIgnoreCase)) return c;
            return null;
        }

        /// <summary>A character's name: an outfit's (Called), a pack character's (name.txt).</summary>
        public static string NameOf(string who)
        {
            var pc = FindPackChar(who);
            if (pc != null) return pc.Name;
            foreach (var o in Outfits()) if (string.Equals(o.Field, who, StringComparison.OrdinalIgnoreCase)) return Called(o);
            return who;
        }

        static readonly Dictionary<string, string> texSwap = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);   // cut-in bundle -> PNG
        static readonly Dictionary<string, Texture2D> pictures = new Dictionary<string, Texture2D>(StringComparer.OrdinalIgnoreCase);

        /// <summary>A mod with replaceable characters is in use with the loaded game (one that came with Dechibified Platinum's
        /// Character Replacement App): only then is the Characters page offered and a saved choice used - with the mod off the
        /// outfits are the game's own again.</summary>
        public static bool Available
        {
            get
            {
                foreach (var m in PcMods.DataModsOf(PcMods.Game)) if (m.Characters) return true;
                var g = PcMods.GameMod;
                return g != null && g.Characters;
            }
        }

        /// <summary>The characters in use are full-size models (a mod that came with the Character Replacement App - Dechibified
        /// Platinum - is on): PcFurniture raises work surfaces for them.</summary>
        public static bool FullSize => Available;

        /// <summary>Some outfit slot has another character (PcMods.Resolve looks then even without mod layers).</summary>
        public static bool Any => Choice.Count > 0 && Available;

        /// <summary>The outfits that can take another character: those with a field and a battle model of their own.</summary>
        public static List<Outfit> Outfits()
        {
            var l = new List<Outfit>();
            var data = GameData.DataManager.CharacterDressData?.Data;
            if (data == null) return l;
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var d in data)
            {
                if (string.IsNullOrEmpty(d.FieldGraphic) || string.IsNullOrEmpty(d.BattleGraphic) || !seen.Add(d.FieldGraphic)) continue;
                l.Add(new Outfit { Index = d.Index, Field = d.FieldGraphic, Battle = d.BattleGraphic, Label = d.MSLabel });
            }
            return l;
        }

        /// <summary>The outfit's name in the game's language (its style name, the slot's protagonist's half), else its graphic.</summary>
        public static bool NamedWithWho(Outfit o)
        {
            string s = StyleText(o.Label);
            return s != null && s.Split(new[] { " / ", "／", "/" }, StringSplitOptions.RemoveEmptyEntries).Length == 2;
        }

        /// <summary>The style name's own text (as the game's or the mod's message file has it, before Rename put the wearers' in).</summary>
        static string StyleText(string label)
        {
            if (label != null && own.TryGetValue(label, out var t)) return t.own;
            try { return Dpr.Message.MessageManager.Instance?.GetSimpleMessage(Dpr.Message.MessageDataConstants.STYLE_NAME_MSBT_FILE, label); }
            catch (Exception) { return null; }
        }

        /// <summary>"Lucas Everyday" (the style name's half already says who), else "Contest Style (Lucas)". The one for the Bicycle
        /// (fc0001_11, fc0002_11) has the everyday one's name in the game's data.</summary>
        public static string Called(Outfit o) => o.Field.EndsWith("_11", StringComparison.Ordinal) ? PcStartMenuWords.W("Bicycle") + " (" + Who(o.Field) + ")" : NamedWithWho(o) ? Name(o) : Name(o) + " (" + Who(o.Field) + ")";

        public static string Who(string field) =>
            field.StartsWith("fc0001", StringComparison.OrdinalIgnoreCase) ? PcStartMenuWords.W("Lucas")
            : field.StartsWith("fc0002", StringComparison.OrdinalIgnoreCase) ? PcStartMenuWords.W("Dawn") : field;
        /// <summary>The outfit's name in the game's language (its style name), else its graphic.</summary>
        public static string Name(Outfit o)
        {
            string s = StyleText(o.Label);
            if (!string.IsNullOrEmpty(s))
            {
                // Dechibified's style names hold both protagonists' ("Lucas Everyday / Dawn Everyday"): the slot's own half
                var halves = s.Split(new[] { " / ", "／", "/" }, StringSplitOptions.RemoveEmptyEntries);
                if (halves.Length == 2) return halves[o.Field.StartsWith("fc0002", StringComparison.OrdinalIgnoreCase) ? 1 : 0].Trim();
                return s.Trim();
            }
            return o.Field;
        }

        static Dictionary<string, string> Choice
        {
            get
            {
                if (choice != null) return choice;
                choice = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                string raw = PcSettingsIni.Get(Key) ?? "";
                bool escaped = raw.StartsWith(Escaped, StringComparison.Ordinal);   // (older settings: names taken literally)
                if (escaped) raw = raw.Substring(Escaped.Length);
                foreach (var pair in raw.Split(','))
                {
                    int c = pair.IndexOf(':');
                    if (c > 0 && c < pair.Length - 1)
                    {
                        string slot = pair.Substring(0, c).Trim(), who = pair.Substring(c + 1).Trim();
                        choice[escaped ? Unescape(slot) : slot] = escaped ? Unescape(who) : who;
                    }
                }
                return choice;
            }
        }

        /// <summary>The character in an outfit slot (its own when none was chosen).</summary>
        public static string In(string slot) => Choice.TryGetValue(slot, out var c) ? c : slot;

        /// <summary>Puts a character into a slot; the slot it was in gets the slot's character (a swap). Saved at once; the game
        /// uses it from its next start (the start menu's Play starts it again).</summary>
        public static void Put(string slot, string character)
        {
            string had = In(slot);
            if (string.Equals(had, character, StringComparison.OrdinalIgnoreCase)) return;
            string other = null;
            foreach (var o in Outfits())
                if (string.Equals(In(o.Field), character, StringComparison.OrdinalIgnoreCase)) { other = o.Field; break; }
            Set(slot, character);
            if (other != null) Set(other, had);
            Save();
        }

        /// <summary>Every slot back to its own character.</summary>
        public static void Reset() { Choice.Clear(); Save(); }

        static void Set(string slot, string character)
        {
            if (string.Equals(slot, character, StringComparison.OrdinalIgnoreCase)) Choice.Remove(slot);
            else Choice[slot] = character;
        }

        /// <summary>The choice changed since this run started (PcStartMenu's Play starts the game again).</summary>
        public static bool Changed { get; private set; }

        static void Save()
        {
            Changed = true;
            var parts = new List<string>();
            foreach (var kv in Choice) parts.Add(Escape(kv.Key) + ":" + Escape(kv.Value));
            parts.Sort(StringComparer.Ordinal);
            PcSettingsIni.Set("# the characters in the protagonists' outfit slots, per game (the start menu's Characters page)",
                Key + "=" + (parts.Count > 0 ? Escaped + string.Join(",", parts) : ""));
            files = null; builtFor = null;
            UnityEngine.Debug.Log("[PcCharacters] " + Key + " = " + string.Join(",", parts));
        }

        // a pack's folder name may hold the list's own separators: ',' and ':' written as %2C / %3A (and '%' as %25). Such a
        // setting starts with this marker; one without it (written before) is read literally, so a folder named "a%2Cb" stays
        const string Escaped = "%;";
        static string Escape(string s) => s.Replace("%", "%25").Replace(",", "%2C").Replace(":", "%3A");

        static string Unescape(string s)
        {
            if (s.IndexOf('%') < 0) return s;
            var sb = new System.Text.StringBuilder(s.Length);
            for (int i = 0; i < s.Length; i++)
            {
                if (s[i] == '%' && i + 2 < s.Length)
                {
                    string code = s.Substring(i + 1, 2).ToUpperInvariant();
                    char c = code == "25" ? '%' : code == "2C" ? ',' : code == "3A" ? ':' : '\0';
                    if (c != '\0') { sb.Append(c); i += 2; continue; }
                }
                sb.Append(s[i]);
            }
            return sb.ToString();
        }

        // ---- the redirects, built once the game's outfit table is there

        static bool Build()
        {
            if (files != null && builtFor == PcMods.Game) return true;
            if (Choice.Count == 0 || !Available) return false;
            var outfits = Outfits();
            if (outfits.Count == 0) return false;                      // (before the game data: nothing to redirect yet)
            files = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            renames = new Dictionary<string, (string, string)>(StringComparer.OrdinalIgnoreCase);
            builtFor = PcMods.Game;
            var byField = new Dictionary<string, Outfit>(StringComparer.OrdinalIgnoreCase);
            foreach (var o in outfits) byField[o.Field] = o;
            texSwap.Clear();
            foreach (var kv in Choice)
            {
                var pc = FindPackChar(kv.Value);
                if (pc != null && byField.TryGetValue(kv.Key, out var into))
                {
                    // a pack's character: its converted bundles, its pictures over the slot's cut-ins
                    files["AssetAssistant/Characters/persons/field/" + into.Field] = pc.Model("field");
                    files["AssetAssistant/Characters/persons/battle/" + into.Battle] = pc.Model("battle");
                    renames["persons/field/" + into.Field] = (pc.Char, into.Field);
                    renames["persons/battle/" + into.Battle] = (pc.Char, into.Battle);
                    for (int colour = 0; colour < 4; colour++)
                        foreach (var kind in new[] { "tex", "tex_b" })
                        {
                            string png = pc.Icon(kind, colour);
                            if (png != null) texSwap[$"encseq/{kind}/p{colour}{into.Index:D3}"] = png;
                        }
                    continue;
                }
                if (!byField.TryGetValue(kv.Key, out var slot) || !byField.TryGetValue(kv.Value, out var who)) continue;
                Map("Characters/persons/field/" + slot.Field, "Characters/persons/field/" + who.Field);
                Map("Characters/persons/battle/" + slot.Battle, "Characters/persons/battle/" + who.Battle);
                renames["persons/field/" + slot.Field] = (who.Field, slot.Field);
                renames["persons/battle/" + slot.Battle] = (who.Battle, slot.Battle);
                for (int colour = 0; colour < 4; colour++)
                    foreach (var kind in new[] { "tex", "tex_b" })
                        Map($"Effects/encseq/{kind}/p{colour}{slot.Index:D3}", $"Effects/encseq/{kind}/p{colour}{who.Index:D3}");
            }
            UnityEngine.Debug.Log($"[PcCharacters] {Choice.Count} outfit slot(s) with another character ({files.Count} files read from theirs)");
            Rename();
            return true;
        }

        /// <summary>MessageManager, the style name file loaded (the game's start, a language change): the style names again. Its
        /// labels come along: MessageManager.GetMsgFile answers only once every file is in.</summary>
        public static void MessagesLoaded(Dpr.Message.LabelData[] labels)
        {
            if (labels != null) styleLabels = labels;
            if (files != null) Rename();
        }

        /// <summary>The outfits' style names (wardrobe, boutique, messages) name the characters wearing them, as the Character
        /// Replacement App writes them into the mod's message file: "Lucas Everyday / Dawn Everyday" with Dawn's everyday outfit
        /// in Lucas's slot reads "Dawn Everyday / Lucas Everyday". Only the loaded file's text changes (its width is kept, as the
        /// app keeps it); a style name left alone keeps its own.</summary>
        static void Rename()
        {
            Dpr.Message.LabelData[] labels;
            try { labels = Dpr.Message.MessageManager.Instance?.GetMsgFile(Dpr.Message.MessageDataConstants.STYLE_NAME_MSBT_FILE)?.GetAllLabelDataArray(); }
            catch (Exception) { labels = null; }
            if (labels == null) labels = styleLabels;
            if (labels == null) { UnityEngine.Debug.Log("[PcCharacters] style names: the message file is not loaded yet"); return; }
            var outfits = Outfits();
            var byField = new Dictionary<string, Outfit>(StringComparer.OrdinalIgnoreCase);
            foreach (var o in outfits) byField[o.Field] = o;
            var byLabel = new Dictionary<string, List<Outfit>>(StringComparer.OrdinalIgnoreCase);
            foreach (var o in outfits)
            {
                if (string.IsNullOrEmpty(o.Label)) continue;
                if (!byLabel.TryGetValue(o.Label, out var l)) byLabel[o.Label] = l = new List<Outfit>();
                l.Add(o);
            }
            // the texts as loaded first (a reloaded file brings its own again), so the names below read the style's own
            var words = new Dictionary<string, Dpr.Message.WordData>(StringComparer.OrdinalIgnoreCase);
            foreach (var ld in labels)
            {
                if (ld == null || ld.labelName == null || !byLabel.ContainsKey(ld.labelName)) continue;
                if (ld.wordDataArray == null || ld.wordDataArray.Length != 1 || (ld.tagDataArray != null && ld.tagDataArray.Length > 0)) continue;
                var w = ld.wordDataArray[0];
                words[ld.labelName] = w;
                if (!own.TryGetValue(ld.labelName, out var t) || w.str != t.put) own[ld.labelName] = (w.str, null);
            }
            int changed = 0;
            foreach (var kv in words)
            {
                // one half per protagonist (several outfits can share a style name): the first of its slots wearing another
                // character names that one, else the half stays the style's own
                string ownText = own[kv.Key].own ?? "";
                var halves = ownText.Split(new[] { " / ", "／", "/" }, StringSplitOptions.RemoveEmptyEntries);
                bool swapped = false;
                var parts = new List<string>();
                foreach (var prefix in new[] { "fc0001", "fc0002" })
                {
                    string part = null, first = null;
                    foreach (var o in byLabel[kv.Key])
                    {
                        if (!o.Field.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) continue;
                        if (first == null) first = Called(o);
                        string inIt = In(o.Field);
                        if (string.Equals(inIt, o.Field, StringComparison.OrdinalIgnoreCase)) continue;
                        bool outfit = byField.TryGetValue(inIt, out var who);
                        if (!outfit && FindPackChar(inIt) == null) continue;     // (its pack is off: Build left the slot its own)
                        part = outfit ? Called(who) : NameOf(inIt);
                        swapped = true;
                        break;
                    }
                    if (part == null) part = halves.Length == 2 ? halves[prefix == "fc0001" ? 0 : 1].Trim() : first;
                    if (part != null) parts.Add(part);
                }
                string text = swapped ? string.Join(" / ", parts) : own[kv.Key].own;
                if (kv.Value.str != text) { kv.Value.str = text; if (changed++ < 6) UnityEngine.Debug.Log("[PcCharacters] style " + kv.Key + ": " + text); }
                own[kv.Key] = (own[kv.Key].own, text);
            }
            if (renamesLogged++ < 4)
                UnityEngine.Debug.Log($"[PcCharacters] style names: {changed} changed ({words.Count} of {byLabel.Count} outfit labels found in {labels.Length})");
        }

        // a cut-in of a slot with a pack's character: the bundle's texture (EncEffectSequenceController takes loadedAssets[0]) is
        // the pack's picture instead
        static void SwapPicture(string bundleName, UnityEngine.Object[] assets)
        {
            string key = null;
            foreach (var k in texSwap.Keys) if (bundleName.EndsWith(k, StringComparison.OrdinalIgnoreCase)) { key = k; break; }
            if (key == null) return;
            string png = texSwap[key];
            if (!pictures.TryGetValue(png, out var tex) || tex == null)
            {
                tex = new Texture2D(2, 2, TextureFormat.RGBA32, false) { name = Path.GetFileNameWithoutExtension(png), wrapMode = TextureWrapMode.Clamp };
                bool ok;
                try { ok = ImageConversion.LoadImage(tex, File.ReadAllBytes(png), true); }
                catch (Exception e) { UnityEngine.Debug.LogWarning("[PcCharacters] " + png + ": " + e.Message); ok = false; }
                if (!ok)
                {
                    UnityEngine.Object.Destroy(tex);    // (the game's cut-in stays; a later load tries again)
                    UnityEngine.Debug.LogWarning("[PcCharacters] " + png + ": not a readable image - the original cut-in is kept");
                    return;
                }
                pictures[png] = tex;
            }
            for (int i = 0; i < assets.Length; i++)
                if (assets[i] is Texture)
                {
                    assets[i] = tex;
                    if (logged++ < 24) UnityEngine.Debug.Log("[PcCharacters] cut-in " + bundleName + " <- " + png);
                    return;
                }
        }

        static void Map(string slotRel, string whoRel) => files["AssetAssistant/" + slotRel] = "AssetAssistant/" + whoRel;

        // ---- borrowed dresses (multiplayer, MpLooks: another player's pack character that no slot here holds, in a link
        // battle - the VS screen and the battle load trainers by dress number). A spare dress of this game (not this player's
        // own, not one a slot gave to someone else) reads its BATTLE model from the pack while the battle matching runs;
        // returned when it ends. Field models are never borrowed.
        static readonly Dictionary<string, string> borrowFiles = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        static readonly Dictionary<string, (string from, string to)> borrowRenames = new Dictionary<string, (string, string)>(StringComparer.OrdinalIgnoreCase);
        static readonly Dictionary<string, int> borrowedBy = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);   // pack char id -> dress

        /// <summary>A dress number that shows this pack character in a battle here, -1 when none is spare.</summary>
        public static int Borrow(PackChar pc, bool female, int notThis)
        {
            if (pc == null) return -1;
            if (borrowedBy.TryGetValue(pc.Id, out var have)) return have;
            var taken = new HashSet<int>(borrowedBy.Values) { notThis, PlayerWork.playerFashion };
            foreach (var o in Outfits())
            {
                if ((o.Index >= 100) != female || taken.Contains(o.Index)) continue;
                if (!string.Equals(In(o.Field), o.Field, StringComparison.OrdinalIgnoreCase)) continue;      // (a slot already given to someone)
                borrowFiles["AssetAssistant/Characters/persons/battle/" + o.Battle] = pc.Model("battle");
                borrowRenames["persons/battle/" + o.Battle] = (pc.Char, o.Battle);
                borrowedBy[pc.Id] = o.Index;
                UnityEngine.Debug.Log("[PcCharacters] borrowed dress " + o.Index + " (" + o.Battle + ") for " + pc.Id + " in a link battle");
                return o.Index;
            }
            return -1;
        }

        public static bool Borrowing => borrowFiles.Count > 0;

        /// <summary>The borrowed dresses go back (the battle matching ended).</summary>
        public static void ReturnBorrowed()
        {
            if (borrowedBy.Count == 0) return;
            borrowFiles.Clear(); borrowRenames.Clear(); borrowedBy.Clear();
            UnityEngine.Debug.Log("[PcCharacters] borrowed dresses returned");
        }

        /// <summary>PcMods.Resolve: a file of a slot with another character -> that character's (a path relative to the data root).</summary>
        public static string Redirect(string rel)
        {
            if (rel != null && borrowFiles.Count > 0 && borrowFiles.TryGetValue(rel, out var lent))
            {
                if (logged++ < 24) UnityEngine.Debug.Log("[PcCharacters] " + rel + " -> " + lent + " (borrowed)");
                return lent;
            }
            if (rel == null || !Build()) return rel;
            if (!files.TryGetValue(rel, out var to)) return rel;
            if (logged++ < 24) UnityEngine.Debug.Log("[PcCharacters] " + rel + " -> " + to);
            return to;
        }

        /// <summary>AssetBundleCache.loadedAssets: the model's root object of a redirected slot takes the slot's name (as the
        /// Character Replacement App renames it in the copied bundle).</summary>
        public static void Loaded(string bundleName, UnityEngine.Object[] assets)
        {
            if (assets == null || bundleName == null) return;
            if (texSwap.Count > 0) SwapPicture(bundleName, assets);
            if (!borrowRenames.TryGetValue(bundleName, out var r) && (renames == null || !renames.TryGetValue(bundleName, out r))) return;
            GameObject root = null;
            foreach (var a in assets)                                  // the root named as the character's slot, else the first root
                if (a is GameObject go && go.transform.parent == null)
                {
                    if (string.Equals(go.name, r.from, StringComparison.OrdinalIgnoreCase)) { root = go; break; }
                    if (root == null) root = go;
                }
            if (root != null && root.name != r.to) root.name = r.to;
        }
    }
}
#endif
