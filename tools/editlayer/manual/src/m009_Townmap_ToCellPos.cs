// LUSTRE RESTATED (no line of uDPR's source verbatim; same behaviour) - of the harness file sha256 4e10c4a240da301801a3b4e4a44409b0b0c116f9c97fde453306dcc779b7cf0d
// MANUAL (edit layer, ours): Dpr.UI.Townmap.ToCellPos(Vector3) - the cell under an icon position. The positions are world pixels
// and the cell size is in UI units (one pixel on the 1280x720 Switch); above 720p a UI unit is PcUnit world pixels, so ours
// counts in cells of CellSize x PcUnit (equal to the Switch result at 720p). The hook takes the place of the result's Vector2
// constructor and builds the cell from the icon position itself.
using UnityEngine;
namespace Dpr.UI {
internal partial class patch_Townmap : global::Dpr.UI.Townmap
{
	public static Vector2 ToCellPos__m009(float __a0, float __a1, global::Dpr.UI.Townmap self, Vector3 iconPos)
	{
		Vector3 diff = iconPos - self._cellRoot.position;
		float unit = self.PcUnit;
		float cellWorld = CellSize * unit;                    // one cell in world pixels
		int column = Mathf.FloorToInt(diff.x / cellWorld), row = Mathf.FloorToInt(-diff.y / cellWorld);   // (cells count downwards)
		return new Vector2(column, row);
	}
}
}
