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
// player's) but has its own eyes again, normal or shiny, unless the option "Keep red eyes" says otherwise (Eyes: battles, followers, the pages
// with a model; only the look, nothing in its data); the summary shows its mark in the name bar and on the ribbon page.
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
        public const string Key = "alpha", EyesKey = "alpha.eyes";

        public static bool On => PcGameOptions.On(Key);

        /// <summary>It carries the mark (whatever the option).</summary>
        public static bool Marked(CoreParam p) => p != null && !p.IsNull() && p.HaveRibbon(AlphaRules.MarkRibbon);

        /// <summary>It is shown as an Alpha.</summary>
        public static bool Shown(CoreParam p) => On && Marked(p);

        /// <summary>Tests: the next wild Pokemon that can be an Alpha is one.</summary>
        internal static bool Force;

        // ---- making one ------------------------------------------------------------------------------------------------------------

        static bool visible, alone, room;
        static global::Dpr.Field.EncountResult made;
        static int madeTera = -1;       // the one being made is no Alpha but Terastallized (NatDex.TeraWild), into this type

        /// <summary>The wild party of a visible wild Pokemon: an Alpha or a Terastallized one only while there is none of either (free), an Alpha only
        /// where one has room.</summary>
        internal static PokeParty VisibleParty(global::Dpr.Field.EncountResult result, bool free, bool hasRoom)
        {
            visible = true;
            alone = free;
            room = hasRoom;
            try { return FieldManager.Instance.PcSymbolParty(result); }
            finally { visible = alone = room = false; }
        }

        /// <summary>Before the encounter's Pokemon is made (m221): the chance, and the level. An Alpha, else a Terastallized one; never both.</summary>
        public static void BeforeWild(global::Dpr.Field.EncountResult result)
        {
            made = null;
            if (!On && !global::NatDex.TeraWild.On || result == null || result.Type != global::Dpr.Field.EncountResult.BtlType.Single) return;
            if (visible ? !alone && !Forced : PcRoaming.Mode != 0 || global::Dpr.Field.SwayGrass.SwayGrass_CheckValid()) return;
            if (result.Enemy == null || result.Enemy.Length == 0 || result.Level == null || result.Level.Length == 0) return;
            if (Rolled((int)result.Enemy[0], visible, !visible || room || Force, ref result.Level[0], out madeTera)) made = result;
        }
        static bool Forced => Force || global::NatDex.TeraWild.Force;

        // The chance, and the level it gets. tera: the type of a Terastallized one, -1: an Alpha.
        static bool Rolled(int monsNo, bool seen, bool alphaFits, ref int level, out int tera)
        {
            tera = -1;
            if (!Allowed(monsNo)) return false;
            bool alpha = On && alphaFits && !global::NatDex.TeraWild.Force && (Force || Hit(AlphaRules.OneIn(PcGameOptions.Get(Key), seen)));
            if (!alpha)
            {
                if (Force || !global::NatDex.TeraWild.On || !global::NatDex.TeraWild.Force && !Hit(AlphaRules.OneIn(PcGameOptions.Get(global::NatDex.TeraWild.Key), seen))) return false;
                tera = global::NatDex.TeraWild.Type(monsNo);
                if (tera < 0) return false;
            }
            Force = global::NatDex.TeraWild.Force = false;
            level = AlphaRules.Level(level, UnityEngine.Random.Range(0, AlphaRules.MaxBonus - AlphaRules.MinBonus + 1), Cap());
            return true;
        }
        static bool Hit(int oneIn) => oneIn > 0 && UnityEngine.Random.Range(0, oneIn) == 0;

        /// <summary>... and after: the rest.</summary>
        public static void AfterWild(global::Dpr.Field.EncountResult result, PokeParty party)
        {
            if (made == null || made != result) return;
            made = null;
            Finish(party, visible ? "visible" : "encounter", madeTera);
        }

        /// <summary>A Pokemon on the hook (m221, the fishing step of FieldManager.update; any rod, the Feebas tiles too): the hidden
        /// encounters' chance, whether or not others walk about - a fish never does. Its species and level are the game's own roll, with
        /// Repel, abilities, Luminescent's tables and the randomizer already in it. In place of EncountTools.CreateSimpleParty.</summary>
        public static PokeParty Fished(MonsNo monsNo, int level, MonsNo monsNo1, int level1, PokeParty party, ushort sex, ushort seikaku,
            ushort sex1, ushort seikaku1, ushort form, ushort form1, byte talents)
        {
            int tera = -1;
            bool rare = (On || global::NatDex.TeraWild.On) && !PlayerWork.GetSytemFlag(global::Dpr.EvScript.EvWork.SYSFLAG_INDEX.SYS_FLAG_SAFARI_MODE)
                && !PlayerWork.GetSytemFlag(global::Dpr.EvScript.EvWork.SYSFLAG_INDEX.SYS_FLAG_PAIR)
                && Rolled((int)monsNo, false, true, ref level, out tera);
            party = global::Dpr.EncountTools.CreateSimpleParty(monsNo, level, monsNo1, level1, party, sex, seikaku, sex1, seikaku1, form, form1, talents);
            if (rare) Finish(party, "fishing", tera);
            return party;
        }

        static void Finish(PokeParty party, string where, int tera)
        {
            var p = party != null && party.GetMemberCount() > 0 ? party.GetMemberPointer(0) : null;
            if (p == null || p.IsNull() || p.IsEgg(EggCheckType.BOTH_EGG)) return;
            if (tera >= 0) { global::NatDex.TeraWild.Make(p, tera, where); return; }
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
            Perfect(p);
            var known = Known(p);
            int move = AlphaRules.Special(Moves(p, false), known, Pick);
            if (move == 0) move = AlphaRules.Special(Moves(p, true), known, Pick);      // (no egg moves, no tutor: a TM it can learn)
            if (move != 0) p.PushWaza((WazaNo)move);    // (a full set loses its oldest move)
            p.SetRibbon(AlphaRules.MarkRibbon);
            p.RecoverAll();
        }

        static int Pick(int n) => UnityEngine.Random.Range(0, n);

        /// <summary>Three perfect IVs at least.</summary>
        internal static void Perfect(PokemonParam p)
        {
            var ivs = new int[6];
            for (int i = 0; i < 6; i++) ivs[i] = (int)p.GetNativeTalentPower((PowerID)i);
            foreach (int i in AlphaRules.Raise(ivs, Pick)) p.ChangeTalentPower((PowerID)i, AlphaRules.MaxIV);
        }

        static HashSet<int> Known(PokemonParam p)
        {
            var known = new HashSet<int>();
            for (byte i = 0; i < 4; i++) known.Add((int)p.GetWazaNo(i));
            return known;
        }

        /// <summary>An attack of this type, unless it knows one or its species cannot have one: like an Alpha's special move.</summary>
        internal static void MoveOf(PokemonParam p, int type)
        {
            var known = Known(p);
            foreach (int id in known)
                if (id != 0 && WazaDataSystem.IsDamage((WazaNo)id) && WazaDataSystem.GetType((WazaNo)id) == type) return;
            foreach (bool machines in new[] { false, true })
            {
                var fits = new List<AlphaRules.Move>();
                foreach (var m in Moves(p, machines, type)) if (m.Damages && m.OwnType) fits.Add(m);
                int move = AlphaRules.Special(fits, known, Pick);
                if (move == 0) continue;
                p.PushWaza((WazaNo)move);
                return;
            }
        }

        // The moves its line can hatch with and the ones a tutor in this game teaches it; or (machines) its TMs'. type: the one that counts as its own.
        static IEnumerable<AlphaRules.Move> Moves(PokemonParam p, bool machines, int own = -1)
        {
            var found = new List<AlphaRules.Move>();
            var self = global::Pml.Personal.PersonalSystem.GetPersonalData(p.GetMonsNo(), p.GetFormNo());
            if (self == null) return found;
            void Add(WazaNo id)
            {
                if (id == WazaNo.NULL || !WazaDataSystem.IsValid(id)) return;
                byte type = WazaDataSystem.GetType(id);
                found.Add(new AlphaRules.Move { Id = (int)id, Power = (int)WazaDataSystem.GetPower(id), Damages = WazaDataSystem.IsDamage(id),
                    OwnType = own >= 0 ? type == own : type == self.type1 || type == self.type2 });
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
            if (model == null) return;
            followers.RemoveAll(f => f.model == null || f.model == model.gameObject);
            if (Marked(p)) followers.Add((model.gameObject, p));
            Eyes(model.gameObject, p, false);
            if (!Shown(p)) return;
            Big(model.gameObject, (int)p.GetMonsNo(), p.GetFormNo());
            PcTest.Probe("alpha_follower");
        }

        /// <summary>Another player's Alpha behind them (their profile says that it is one): as big here, and with the eyes this player chose.</summary>
        public static void OthersFollower(GameObject model, int mons, int form)
        {
            if (!On) return;
            Big(model, mons, form);
            followers.RemoveAll(f => f.model == null);
            followers.Add((model, null));
            Eyes(model, true, false);
        }

        static readonly List<(GameObject model, CoreParam p)> followers = new();       // (Alphas behind the players; p null: another player's)

        /// <summary>The red eyes: a wild Alpha's; a caught one's too while the option says so. Each player's own choice, also for what others have.</summary>
        static void Eyes(GameObject model, CoreParam p, bool wild) => Eyes(model, Shown(p), wild);

        static void Eyes(GameObject model, bool alpha, bool wild)
        {
            if (alpha && (wild || PcGameOptions.On(EyesKey))) PcAlphaLook.Attach(model);
            else PcAlphaLook.Detach(model);
        }

        /// <summary>A page shows this Pokemon's model (m191: summary, party, Boxes and the others). Pages share one model for a species, so the next
        /// one's own eyes come back here.</summary>
        public static void View(GameObject model, CoreParam p)
        {
            if (model != null) Eyes(model, p, false);
        }

        /// <summary>"Keep red eyes" was switched: the ones behind the players.</summary>
        internal static void EyesChanged()
        {
            foreach (var (model, p) in followers) if (model != null) Eyes(model, p == null ? On : Shown(p), false);
        }

        /// <summary>The option was switched: the Pokemon already there - the visible wild ones, the one walking behind the player - look as it says
        /// now. The mark stays. (Not in a multiplayer session: its row is locked there.)</summary>
        internal static void OptionChanged()
        {
            PcRoaming.RareChanged();
            EyesChanged();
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
        /// eyes are a wild Alpha's only, as in the Legends games: a caught one has its own again, unless the option keeps them.</summary>
        public static float Battler(GameObject model, CoreParam p, float scale, bool contest, bool foe)
        {
            var battle = PlayerWork.battleSetupParam;
            bool wild = foe && !contest && Shown(p) && battle != null && battle.competitor == global::Dpr.Battle.Logic.BtlCompetitor.BTL_COMPETITOR_WILD;
            Eyes(model, p, wild);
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
