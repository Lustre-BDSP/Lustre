// MANUAL (edit layer, OURS): Alpha Pokemon (Assets/Scripts/_Ours/PcPlatform/PcAlphas.cs). Off by default: with the option off
// the hooks return at once and nothing rolls.
// - FieldManager.ResultSetUpWildBattle (entry, exit): the one place a walked-into, surfed-into, Sweet Scent or visible wild Pokemon is
//   made. The chance and the level before, the rest after. Fishing, scripts, gifts, honey and roaming Pokemon do not come through it.
// - FieldManager.update, the fishing step's one lambda (its CreateSimpleParty call): the same for a Pokemon on the hook. Its item, the battle's
//   setup and the TV's fishing report follow as they do.
// - BOPokemon.Initialize (exit): size and eyes of a battler. The entity writes its size to its root every frame from _adjustScale; the
//   battle's cameras go by the size class (S, M, L).
// - FureaiHiroba_PokeFactory.SetPokeScale, SetFureaiPokeScale (exit): the walking partner's size, on the field and in Amity Square.
// - WalkingCharacterModel.SetPokemonParam (exit): the room it takes.
// - PokemonStatusPanelRibbon.Setup, SelectRibonMode, UpdateSelect, PokemonStatusRibbonItem.Setup (exit): the Alpha Mark on the summary's
//   ribbon page, after the game's own 0 to 99, with our picture and words. Not with the option off.
// - UIPokeStatusSelectPanel.Setup (exit): the same picture small in the summary's name bar (the ribbon page opens later in the story).
internal static class patch_FieldManager_m221
{
	public static void Before__m221(global::FieldManager self, global::Dpr.Field.EncountResult result, int btlBgIndex,
		ref global::Pml.PokeParty party, ref int safariball) => global::PcPlatform.PcAlphas.BeforeWild(result);

	public static void After__m221(global::FieldManager self, global::Dpr.Field.EncountResult result, int btlBgIndex,
		ref global::Pml.PokeParty party, ref int safariball) => global::PcPlatform.PcAlphas.AfterWild(result, party);

	public static global::Pml.PokeParty Fish__m221(global::Pml.MonsNo monsNo0, int level0, global::Pml.MonsNo monsNo1, int level1, global::Pml.PokeParty party,
		ushort sex, ushort seikaku, ushort sex1, ushort seikaku1, ushort form0, ushort form1, byte talentVNum) =>
		global::PcPlatform.PcAlphas.Fished(monsNo0, level0, monsNo1, level1, party, sex, seikaku, sex1, seikaku1, form0, form1, talentVNum);
}
namespace Dpr.Battle.View.Objects
{
	internal static class patch_BOPokemon_m221
	{
		public static void Size__m221(BOPokemon self)
		{
			var entity = self.Entity;
			if (entity == null || self.Param == null) return;
			float growth = global::PcPlatform.PcAlphas.Battler(self.gameObject, self.Param, entity._adjustScale.y,
				entity._modelEntityType == global::BattlePokemonEntity.ModelEntityType.Contest, ((int)self.m_vPos & 1) != 0);
			growth *= global::NatDex.RaidView.Growth(self, entity._adjustScale.y * growth);
			global::PcPlatform.PcBattleModel.Grow(self.gameObject, growth);
			if (growth == 1f) return;
			entity._adjustScale = entity._adjustScale * growth;
			bool large = entity._size >= global::Pml.PokePara.Size.L;
			if (growth >= global::PcPlatform.AlphaRules.NextClass && !large) entity._size = entity._size + 1;
			// effects and seals are placed by this height; half of the growth, as the game takes half of a species' own correction. The camera
			// moves too, but a large species already fills their pictures (Snorlax lost its head): there they follow all of it.
			float own = self.m_adjustHeight;
			self.m_adjustHeight = own * (1f + (growth - 1f) * .5f);
			self.m_cameraAdjustHeight = large ? own * growth : self.m_adjustHeight;
		}
	}
}
namespace Dpr.FureaiHiroba
{
	internal static class patch_FureaiHiroba_PokeFactory_m221
	{
		public static void Size__m221(global::UnityEngine.Transform pokeTransform, global::Pml.PokePara.PokemonParam p) =>
			global::PcPlatform.PcAlphas.Follower(pokeTransform, p);
		public static void Park__m221(FureaiHiroba_PokeFactory self, global::UnityEngine.Transform pokeTransform, global::Pml.PokePara.PokemonParam p) =>
			global::PcPlatform.PcAlphas.Follower(pokeTransform, p);
	}
}
namespace Dpr.Field.Walking
{
	internal static class patch_WalkingCharacterModel_m221
	{
		public static void Room__m221(WalkingCharacterModel self, global::Pml.PokePara.PokemonParam pokePara) =>
			global::PcPlatform.PcAlphas.Walker(self, pokePara);
	}
}
namespace Dpr.UI
{
	internal static class patch_PokemonStatusPanelRibbon_m221
	{
		// The mark's entry: known by its type. Its number is the first ribbon's, since the game's texts end long before the mark's own.
		internal sealed class Mark : PokemonStatusRibbonItem.Param { }

		public static void List__m221(PokemonStatusPanelRibbon self, global::Pml.PokePara.PokemonParam pokemonParam)
		{
			if (!global::PcPlatform.PcAlphas.Shown(pokemonParam) || self._itemParams.Exists(x => x is Mark)) return;
			self._itemParams.Add(new Mark());
			self._empty.gameObject.SetActive(false);
			self._scrollView.Setup(self._itemParams.Count, 0, 0f, false);
			self.SelectRibonMode(self._isSelectRibon);
			global::PcPlatform.PcTest.Probe("alpha_mark_listed");
		}

		// The words of the selected one, once the game has put its own.
		public static void Mode__m221(PokemonStatusPanelRibbon self, bool enabled) => Words(self);
		public static bool Moved__m221(PokemonStatusPanelRibbon self, float deltaTime, bool value)
		{
			Words(self);
			return value;
		}

		static void Words(PokemonStatusPanelRibbon self)
		{
			if (!self._isSelectRibon || self._selectIndex < 0 || self._selectIndex >= self._itemParams.Count || self._itemParams[self._selectIndex] is not Mark) return;
			self._name.text = global::PcPlatform.PcAlphas.MarkName;
			self._description.text = global::PcPlatform.PcAlphas.MarkText;
		}
	}
	internal static class patch_UIPokeStatusSelectPanel_m221
	{
		public static void Bar__m221(UIPokeStatusSelectPanel self, global::Pml.PokePara.PokemonParam pokemonParam) =>
			global::PcPlatform.PcAlphas.NameBar(self._sex, self._language, pokemonParam);
	}
	internal static class patch_PokemonStatusRibbonItem_m221
	{
		public static void Picture__m221(PokemonStatusRibbonItem self, PokemonStatusRibbonItem.Param param, global::Pml.PokePara.PokemonParam pokemonParam)
		{
			if (param is patch_PokemonStatusPanelRibbon_m221.Mark) self._image.sprite = global::PcPlatform.PcAlphas.Icon();
		}
	}
}
