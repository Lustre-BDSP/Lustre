// Clean-room implementation of Dpr.FureaiHiroba.PokeWalkManager.MyUpdate(float), written only from
// the clean-room batch 4 spec and its interface.
// Ours: none (deltaTime stays unused, as shipped).

namespace Dpr.FureaiHiroba
{
    public partial class PokeWalkManager
    {
        /// <summary>Orders the Amity Square walker chain and updates each walker towards the one ahead of it.</summary>
        public void MyUpdate(float deltaTime)
        {
            int count = PokeWalkers.Count;
            for (int i = 0; i < count; i++)
            {
                FureaiPokeModel walker = PokeWalkers[i];

                walker.walkData.order = i;
                if (walker.walkData.priority > 6)
                {
                    walker.walkData.priority = 6 - i;
                }

                walker.walkData.yoyakuPriority = 6 - i;

                FureaiPokeModel target = i == 0 ? null : PokeWalkers[i - 1];

                walker.walkData.Offset = UnityEngine.Vector3.back * 1.2f;

                // Offset-scale field first, speed field second.
                walker.Update(target, baseOffsetScale, basePokeSpeed);
            }
        }
    }
}
