// Clean-room implementation of Dpr.DigFossil.DigBuildupViewManager.Initialize(in int[,]), written only from
// the clean-room batch 4 spec and
// its interface.

namespace Dpr.DigFossil
{
    public partial class DigBuildupViewManager
    {
        /// <summary>Destroys the old tile children and builds one DigBuildup tile per map cell, row by row.</summary>
        public void Initialize(in int[,] map)
        {
            // Deferred destroy of every current child (standard foreach; the enumerator is disposed if IDisposable).
            foreach (UnityEngine.Transform child in transform)
            {
                UnityEngine.Object.Destroy(child.gameObject);
            }

            // Same shape as the map (a null map throws here).
            buildups = new IDigBuildup[map.GetLength(0), map.GetLength(1)];

            // Row y outer, column x inner: children appear in row-major order.
            for (int y = 0; y < map.GetLength(0); y++)
            {
                for (int x = 0; x < map.GetLength(1); x++)
                {
                    UnityEngine.GameObject tileObject = UnityEngine.Object.Instantiate<UnityEngine.GameObject>(buildupPrefab, transform);
                    DigBuildup tile = tileObject.GetComponent<DigBuildup>();

                    // Column x, then row y.
                    GetTexture(map, x, y, out UnityEngine.Sprite main, out UnityEngine.Sprite top, out UnityEngine.Sprite under,
                        out UnityEngine.Sprite topCorner, out UnityEngine.Sprite underCorner);

                    // Through the interface: the explicit IDigBuildup.SetSprite is the one invoked.
                    ((IDigBuildup)tile).SetSprite(main, top, under, topCorner, underCorner);

                    buildups[y, x] = tile;
                }
            }
        }
    }
}
