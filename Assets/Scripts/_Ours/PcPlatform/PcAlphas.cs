#if !SWITCH
// PC platform layer: Alpha Pokemon - rare, big, red-eyed wild Pokemon as in Legends: Arceus and Legends: Z-A, by Lustre's own rules
// (AlphaRules). A Lustre extension, off by default (PcGameOptions "alpha"); off, nothing here rolls, changes or shows anything.
//
// Where: with Visible wild Pokemon on, among those walking about (PcRoaming asks before it makes one's data); with it off, in the
// encounters of walking and surfing (and Sweet Scent); and on the hook of any rod, either way (Fished). The first two go through FieldManager.ResultSetUpWildBattle (edit layer m221: BeforeWild /
// AfterWild), so vanilla's, Luminescent's, the National Dex's and the randomizer's species all count. Never: legendary Pokemon, roaming
// ones, the Great Marsh, walks with a partner (doubles), the Poke Radar, scripted and gift Pokemon.
// What: AlphaRules' level, three perfect IVs, one move from an egg or a tutor (else a TM), the mark (a ribbon bit in the Pokemon's own data, so box,
// trade, save and export keep it without a word from us).
// Shown: a wild one is bigger, with glowing red eyes, on the field and in battle. Caught, it stays big in battle and as a follower (also another
// player's) but has its own eyes again, normal or shiny; the summary shows its mark in the name bar and on the ribbon page.
using System;
using System.Collections.Generic;
using Pml;
using Pml.PokePara;
using Pml.WazaData;
using UnityEngine;

namespace PcPlatform
{
    public static class PcAlphas
    {
        public const string Key = "alpha";

        public static bool On => PcGameOptions.On(Key);

        /// <summary>It carries the mark (whatever the option).</summary>
        public static bool Marked(CoreParam p) => p != null && !p.IsNull() && p.HaveRibbon(AlphaRules.MarkRibbon);

        /// <summary>It is shown as an Alpha.</summary>
        public static bool Shown(CoreParam p) => On && Marked(p);

        /// <summary>Tests: the next wild Pokemon that can be an Alpha is one.</summary>
        internal static bool Force;

        // ---- making one ------------------------------------------------------------------------------------------------------------

        static bool visible, room;
        static global::Dpr.Field.EncountResult made;

        /// <summary>The wild party of a visible wild Pokemon: an Alpha there only where one has room, and one at a time.</summary>
        internal static PokeParty VisibleParty(global::Dpr.Field.EncountResult result, bool hasRoom)
        {
            visible = true;
            room = hasRoom;
            try { return FieldManager.Instance.PcSymbolParty(result); }
            finally { visible = room = false; }
        }

        /// <summary>Before the encounter's Pokemon is made (m221): the chance, and the level.</summary>
        public static void BeforeWild(global::Dpr.Field.EncountResult result)
        {
            made = null;
            if (!On || result == null || result.Type != global::Dpr.Field.EncountResult.BtlType.Single) return;
            if (visible ? !room && !Force : PcRoaming.Mode != 0 || global::Dpr.Field.SwayGrass.SwayGrass_CheckValid()) return;
            if (result.Enemy == null || result.Enemy.Length == 0 || result.Level == null || result.Level.Length == 0) return;
            if (!Rolled((int)result.Enemy[0], visible ? AlphaRules.VisibleOdds : AlphaRules.EncounterOdds, ref result.Level[0])) return;
            made = result;
        }

        // The chance, and the level it gets.
        static bool Rolled(int monsNo, int odds, ref int level)
        {
            if (!Allowed(monsNo) || !Force && UnityEngine.Random.Range(0, odds) != 0) return false;
            Force = false;
            level = AlphaRules.Level(level, UnityEngine.Random.Range(0, AlphaRules.MaxBonus - AlphaRules.MinBonus + 1), Cap());
            return true;
        }

        /// <summary>... and after: the rest.</summary>
        public static void AfterWild(global::Dpr.Field.EncountResult result, PokeParty party)
        {
            if (made == null || made != result) return;
            made = null;
            Finish(party, visible ? "visible" : "encounter");
        }

        /// <summary>A Pokemon on the hook (m221, the fishing step of FieldManager.update; any rod, the Feebas tiles too): the hidden
        /// encounters' chance, whether or not others walk about - a fish never does. Its species and level are the game's own roll, with
        /// Repel, abilities, Luminescent's tables and the randomizer already in it. In place of EncountTools.CreateSimpleParty.</summary>
        public static PokeParty Fished(MonsNo monsNo, int level, MonsNo monsNo1, int level1, PokeParty party, ushort sex, ushort seikaku,
            ushort sex1, ushort seikaku1, ushort form, ushort form1, byte talents)
        {
            bool alpha = On && !PlayerWork.GetSytemFlag(global::Dpr.EvScript.EvWork.SYSFLAG_INDEX.SYS_FLAG_SAFARI_MODE)
                && !PlayerWork.GetSytemFlag(global::Dpr.EvScript.EvWork.SYSFLAG_INDEX.SYS_FLAG_PAIR)
                && Rolled((int)monsNo, AlphaRules.EncounterOdds, ref level);
            party = global::Dpr.EncountTools.CreateSimpleParty(monsNo, level, monsNo1, level1, party, sex, seikaku, sex1, seikaku1, form, form1, talents);
            if (alpha) Finish(party, "fishing");
            return party;
        }

        static void Finish(PokeParty party, string where)
        {
            var p = party != null && party.GetMemberCount() > 0 ? party.GetMemberPointer(0) : null;
            if (p == null || p.IsNull() || p.IsEgg(EggCheckType.BOTH_EGG)) return;
            Make(p);
            PcConfig.Log("ALPHA: " + p.GetMonsNo() + " Lv " + p.GetLevel() + ", " + where);
            PcTest.Probe("alpha_" + where);
        }

        static bool Allowed(int monsNo)
        {
            int species = monsNo & 0xffff;
            return species > 0 && species != (int)MonsLimit.TamagoNo && !global::PcRandomizer.IsLegendary(species);
        }

        // The level caps in force: the difficulty option's or Luminescent's, and the Nuzlocke's. 0: none.
        internal static int Cap()
        {
            int cap = global::Lumi.Toggles.LevelCap ? global::Lumi.Toggles.MaxLevel : 0;
            int run = global::Nuzlocke.NzRules.Cap();
            return cap <= 0 ? run : run <= 0 ? cap : Math.Min(cap, run);
        }

        /// <summary>Three perfect IVs, the special move, the mark. The level is the caller's.</summary>
        internal static void Make(PokemonParam p)
        {
            int Pick(int n) => UnityEngine.Random.Range(0, n);
            var ivs = new int[6];
            for (int i = 0; i < 6; i++) ivs[i] = (int)p.GetNativeTalentPower((PowerID)i);
            foreach (int i in AlphaRules.Raise(ivs, Pick)) p.ChangeTalentPower((PowerID)i, AlphaRules.MaxIV);
            var known = new HashSet<int>();
            for (byte i = 0; i < 4; i++) known.Add((int)p.GetWazaNo(i));
            int move = AlphaRules.Special(Moves(p, false), known, Pick);
            if (move == 0) move = AlphaRules.Special(Moves(p, true), known, Pick);      // (no egg moves, no tutor: a TM it can learn)
            if (move != 0) p.PushWaza((WazaNo)move);    // (a full set loses its oldest move)
            p.SetRibbon(AlphaRules.MarkRibbon);
            p.RecoverAll();
        }

        // The moves its line can hatch with and the ones a tutor in this game teaches it; or (machines) its TMs'.
        static IEnumerable<AlphaRules.Move> Moves(PokemonParam p, bool machines)
        {
            var found = new List<AlphaRules.Move>();
            var self = global::Pml.Personal.PersonalSystem.GetPersonalData(p.GetMonsNo(), p.GetFormNo());
            if (self == null) return found;
            void Add(WazaNo id)
            {
                if (id == WazaNo.NULL || !WazaDataSystem.IsValid(id)) return;
                byte type = WazaDataSystem.GetType(id);
                found.Add(new AlphaRules.Move { Id = (int)id, Power = (int)WazaDataSystem.GetPower(id), Damages = WazaDataSystem.IsDamage(id),
                    OwnType = type == self.type1 || type == self.type2 });
            }
            if (machines)
            {
                foreach (var machine in PmlUse.Instance.Lumi_itemPrmTotal.WazaMachine)
                    if (machine.itemNo > 0 && machine.wazaNo > 0 && p.CheckWazaMachine(global::Pml.Item.ItemData.GetWazaMashineNo((ushort)machine.itemNo)))
                        Add((WazaNo)machine.wazaNo);
                return found;
            }
            var table = PmlUse.Instance.TamagoWazaTable?.Data;
            var first = (mons: (int)self.egg_monsno, form: (int)self.egg_formno);
            foreach (var (mons, form) in new[] { ((int)p.GetMonsNo(), (int)p.GetFormNo()), first })
            {
                if (table == null || mons <= 0) continue;
                XLSXContent.TamagoWazaTable.SheetData row = null;
                // (a row per species in order, then rows for the forms; a table shorter than the National Dex has none for the rest)
                if (form == 0 && mons < table.Length && table[mons].no == mons && table[mons].formNo == 0) row = table[mons];
                else
                    foreach (var r in table) if (r != null && r.no == mons && r.formNo == form) { row = r; break; }
                if (row?.wazaNo == null) continue;
                foreach (var id in row.wazaNo) Add((WazaNo)id);
                if (row.wazaNo.Length > 0) break;
            }
            for (int i = 0; i < global::Pml.Personal.PersonalSystem.GetOshieWazaNum(); i++)
            {
                var id = global::Pml.Personal.PersonalSystem.GetOshieWazaNo(i);
                if (p.CheckWazaOshie(id)) Add(id);
            }
            return found;
        }

        // ---- showing one -----------------------------------------------------------------------------------------------------------

        /// <summary>The species' height in metres as it is drawn there: its height in the game's data times the size column in use
        /// (scale; Luminescent's are all 1, the real size). The one place Alphas read a size from.</summary>
        internal static float Height(int species, int form, float scale)
        {
            var data = global::Pml.Personal.PersonalSystem.GetPersonalData((MonsNo)species, (ushort)form);
            return (data != null && data.height > 0 ? data.height * .01f : 1f) * scale;
        }

        /// <summary>A Pokemon walking behind the player (m221, FureaiHiroba_PokeFactory.SetPokeScale: its size was just set).</summary>
        public static void Follower(Transform model, CoreParam p)
        {
            if (model == null || !Shown(p)) return;
            Big(model.gameObject, (int)p.GetMonsNo(), p.GetFormNo());
            PcTest.Probe("alpha_follower");
        }

        /// <summary>The option was switched: the Pokemon already there - the visible wild ones, the one walking behind the player - look as it says
        /// now. The mark stays. (Not in a multiplayer session: its row is locked there.)</summary>
        internal static void OptionChanged()
        {
            PcRoaming.AlphasChanged();
            var fw = FieldManager.fwMng;
            var controller = fw?.GetPartnerPokeController();
            if (controller == null || controller.model == null || controller.model.entity == null || !Marked(fw.PartnerPokeParam)) return;
            var body = controller.model.entity.transform;
            bool hidden = body.localScale.y <= 0f && global::DG.Tweening.DOTween.Kill(body) == 0;       // (in its ball; else coming out or there)
            global::DG.Tweening.DOTween.Kill(body);
            global::Dpr.FureaiHiroba.FureaiHiroba_PokeFactory.SetPokeScale(body, fw.PartnerPokeParam);
            controller.model.PokeDefaultScale = body.localScale;        // (what it grows to when it comes out again)
            if (hidden) body.localScale = Vector3.zero;
            controller.model.SetPokemonParam(fw.PartnerPokeParam);
        }

        /// <summary>Bigger, from its size now.</summary>
        internal static float Big(GameObject model, int species, int form)
        {
            float growth = AlphaRules.Growth(Height(species, form, model.transform.localScale.y));
            model.transform.localScale *= growth;
            return growth;
        }

        /// <summary>A walking Pokemon's data was just read (m221, WalkingCharacterModel.SetPokemonParam): an Alpha takes more room.</summary>
        public static void Walker(global::Dpr.Field.Walking.WalkingCharacterModel model, PokemonParam p)
        {
            var controller = model?.controller;
            if (controller == null || !Shown(p)) return;
            var catalog = global::Dpr.SubContents.Utils.GetPokemonCatalog(p);
            float scale = catalog == null ? 1f : catalog.FieldWalkingScale > 0f ? catalog.FieldWalkingScale : catalog.FieldScale > 0f ? catalog.FieldScale : 1f;
            controller.bodySize = AlphaRules.Body(controller.bodySize, AlphaRules.Growth(Height((int)p.GetMonsNo(), p.GetFormNo(), scale)));
        }

        /// <summary>A battler (m221, BOPokemon.Initialize): how much bigger. Its size there is a scale the entity keeps writing. The red
        /// eyes are a wild Alpha's only, as in the Legends games: a caught one has its own again.</summary>
        public static float Battler(GameObject model, CoreParam p, float scale, bool contest, bool foe)
        {
            var battle = PlayerWork.battleSetupParam;
            bool wild = foe && !contest && Shown(p) && battle != null && battle.competitor == global::Dpr.Battle.Logic.BtlCompetitor.BTL_COMPETITOR_WILD;
            if (wild) PcAlphaLook.Attach(model);
            else PcAlphaLook.Detach(model);
            if (contest || !Shown(p)) return 1f;
            PcTest.Probe("alpha_battler");
            float height = Height((int)p.GetMonsNo(), p.GetFormNo(), scale);
            // (Luminescent draws real sizes and frames them; BDSP's battle table keeps everything small for its cameras)
            float growth = AlphaRules.Growth(height, global::Lumi.LumiMode.On ? AlphaRules.Tallest : AlphaRules.TallestStaged);
            PcConfig.Log("ALPHA: battler " + p.GetMonsNo() + (wild ? " (wild) " : " ") + height.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture)
                + " m x " + growth.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture));
            return growth;
        }

        // ---- the mark on the summary's ribbon page ---------------------------------------------------------------------------------

        static Sprite icon;

        /// <summary>The mark's picture (m221, PokemonStatusRibbonItem.Setup), our own.</summary>
        public static Sprite Icon()
        {
            if (icon != null) return icon;
            const int size = 128;
            var texture = new Texture2D(size, size, TextureFormat.RGBA32, true, false) { name = "Alpha Mark", wrapMode = TextureWrapMode.Clamp };
            texture.SetPixelData(AlphaIcon.Draw(size), 0);
            texture.Apply(true, true);
            return icon = Sprite.Create(texture, new Rect(0f, 0f, size, size), new Vector2(.5f, .5f), 100f, 0, SpriteMeshType.FullRect);
        }

        /// <summary>The same picture, small, in the summary's name bar left of the gender (m221, UIPokeStatusSelectPanel.Setup): the ribbon page
        /// only opens later in the story.</summary>
        public static void NameBar(UnityEngine.UI.Image sex, UnityEngine.UI.Image language, CoreParam p)
        {
            if (sex == null) return;
            var bar = sex.transform.parent;
            var at = bar.Find("AlphaMark") as RectTransform;
            bool show = Shown(p);
            if (at == null)
            {
                if (!show) return;
                var go = new GameObject("AlphaMark", typeof(RectTransform)) { layer = sex.gameObject.layer };
                at = (RectTransform)go.transform;
                at.SetParent(bar, false);
                var image = go.AddComponent<UnityEngine.UI.Image>();
                image.sprite = Icon();
                image.raycastTarget = false;
            }
            at.gameObject.SetActive(show);
            if (!show) return;
            var own = sex.rectTransform;
            float size = Mathf.Max(own.rect.height, 24f) * 1.15f;
            float left = own.localPosition.x + own.rect.xMin;
            var tongue = language != null && language.gameObject.activeSelf ? language.rectTransform : null;
            if (tongue != null && tongue.parent == bar)
            {
                float other = tongue.localPosition.x + tongue.rect.xMin;
                if (other < left && left - other < size * 3f) left = other;
            }
            at.anchorMin = at.anchorMax = own.anchorMin;
            at.pivot = new Vector2(1f, .5f);
            at.sizeDelta = new Vector2(size, size);
            at.localPosition = new Vector3(left - size * .2f, own.localPosition.y + own.rect.center.y, own.localPosition.z);
            PcTest.Probe("alpha_mark_bar");
        }

        public static string MarkName => PcStartMenuWords.W("Alpha Mark");
        public static string MarkText => PcStartMenuWords.W("A mark for a Pokémon that was an Alpha in the wild.");

        /// <summary>Its appearance or its notice: the imported sound (none imported: only the cry), at the player's volume settings,
        /// fading with the distance.</summary>
        internal static void Call(PokemonParam p, bool noticed, float distance)
        {
            float near = Mathf.Clamp01(1.2f - distance / 24f);
            int volume = PlayerWork.config.se_volume;
            bool played = PcAlphaSound.Play(noticed ? "found" : "roar", near * volume / 10f);
            var ev = global::Dpr.EvScript.EvDataManager.Instanse;
            if (ev != null && !noticed) ev.PlayVoice((int)p.GetMonsNo(), p.GetFormNo(), 0);
            PcTest.Probe(noticed ? "alpha_noticed" : "alpha_roar");
            if (played) PcTest.Probe("alpha_sound");
        }
    }
}
#endif
