// MANUAL (edit layer, OURS - National Dex): the scenes that make their Pokemon without a timeline, so m218 never saw them: eating a
// Poffin, and the picture of one Pokemon (the Great Marsh's binoculars, an old painting). A species from another game stayed its stand-in.
using UnityEngine;

namespace Dpr.Demo
{
	internal static class patch_Scenes_m262
	{
		// the Poffin's way ends at the mouth: the stand-in's is elsewhere, and so is the height the scene keeps its Pokemon in the picture by
		public static void Eater__m262(Demo_PoffinEat self, GameObject poke)
		{
			var entity = self.pokeEntity;
			var p = self.pokePara;
			if (entity == null || p == null) return;
			global::Dpr.SubContents.patch_TimeLineBinder_m218.Place(poke, (int)p.GetMonsNo(), p.GetFormNo(), p.IsRare(),
				p.GetSex() == global::Pml.Sex.FEMALE, () => Reaction(entity), (scale, low, high) =>
				{
					poke.TryGetComponent(out global::DemoPokeHeightAutoAdjuster place);
					if (place == null) return;
					var mouth = new GameObject("Mouth").transform;
					mouth.SetParent(poke.transform, false);
					mouth.localPosition = new Vector3(0f, Mathf.Lerp(low, high, .7f), 0f);
					place.Head = mouth;
					place.heightList.Clear();
					place.Update();
					if (self.Points.Count > 3) self.Points[3].transform.position = mouth.position + Vector3.forward * .5f;
				});
		}

		// the field's motions as the battle's, which the model follows: it liked it, or it did not. The stand-in chews; an import has no such motion
		static int Reaction(global::FieldPokemonEntity entity)
		{
			if (!entity) return 0;
			int motion = entity.GetAnimationPlayer().currentIndex;
			return motion == 44 ? 26 : motion == 41 ? 24 : 0;
		}

		public static void Viewer__m262(global::PokeRenderViewer __recv, Vector3 pos, Demo_PokeViewer self)
		{
			__recv.SetPositionPoke3D(pos);
			global::Dpr.SubContents.patch_TimeLineBinder_m218.Place(__recv.entity.gameObject, (int)self.monsNo, self.formNo, false,
				self.sex == global::Pml.Sex.FEMALE, null, null);
		}
	}
}
