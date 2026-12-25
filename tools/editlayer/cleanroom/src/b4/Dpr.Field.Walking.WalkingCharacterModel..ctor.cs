// Clean-room implementation of the constructor Dpr.Field.Walking.WalkingCharacterModel(WalkData), written only from
// the clean-room batch 4 spec and
// its interface.

namespace Dpr.Field.Walking
{
    public partial class WalkingCharacterModel
    {
        /// <summary>Collision model, default scale, animation player, route-search buffer and sleep-animation flag.</summary>
        public WalkingCharacterModel(WalkData walkData)
        {
            this.walkData = walkData;
            collisionModel = new PokeCollitionModel(walkData);
            PokeDefaultScale = walkData.entity.transform.localScale;

            // Exact runtime type (subclasses do not match).
            System.Type entityType = walkData.entity.GetType();
            if (entityType == typeof(FieldCharacterEntity))
            {
                animPlayer = walkData.entity.GetAnimationPlayer();
            }
            else if (entityType == typeof(FieldPokemonEntity))
            {
                animPlayer = walkData.entity.GetAnimationPlayer();
            }

            walkData.bodySize = 0.5f;
            nodeData = global::Dpr.RouteSearch.FieldObjectRoute.CreateNodeData(50, 50);

            // Slot 36 = sleep clip; Unity != (a destroyed clip counts as missing). No guard (NRE / IndexOutOfRange as shipped).
            isCanSleepAnimation = animPlayer.clips[36] != null;
        }
    }
}
