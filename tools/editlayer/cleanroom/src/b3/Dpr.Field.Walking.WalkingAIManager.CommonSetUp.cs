// LUSTRE: the game's texts of this clean-room file are read from the user's own metadata at run time
// (global::PcPlatform.PcGameText.Lit(<string literal index>), tools/editlayer/gametext) - otherwise as written.
// Clean-room implementation of Dpr.Field.Walking.WalkingAIManager.CommonSetUp(FieldObjectEntity), written only from
// the clean-room batch 3 spec and
// its interface.

namespace Dpr.Field.Walking
{
    public partial class WalkingAIManager
    {
        /// <summary>Makes a field entity a walking character: controller, model and view, wired together.</summary>
        private WalkingCharacterController CommonSetUp(FieldObjectEntity entity)
        {
            // Scale remembered before anything is added.
            UnityEngine.GameObject go = entity.gameObject;
            UnityEngine.Vector3 localScale = go.transform.localScale;

            // Virtual call.
            WalkingCharacterController controller = AddController(go);

            WalkingCharacterModel model = CreateFieldWalkModel(entity);
            model.SetController(controller);

            WalkingCharacterView view = go.AddComponent<WalkingCharacterView>();
            view.SetAnimPlayer(model.animPlayer);
            view.PokeScale = localScale.x;

            // Exact runtime type only (not a subclass test).
            if (entity.GetType() == typeof(FieldPokemonEntity))
            {
                view.ChangeUpdateWhenOffScreen(entity as FieldPokemonEntity);
            }

            controller.SetView(view);
            controller.SetModel(model);

            // Direct child Origin of the model's transform.
            UnityEngine.Transform origin = model.transform.Find(global::PcPlatform.PcGameText.Lit(12978));
            if (origin != null)
            {
                origin.gameObject.AddComponent<global::Dpr.FureaiHiroba.MoveHosei>();
            }

            EntityManager.BuildFieldEntities();
            return controller;
        }
    }
}
