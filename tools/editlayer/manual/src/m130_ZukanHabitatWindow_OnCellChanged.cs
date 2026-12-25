// LUSTRE RESTATED (no line of uDPR's source verbatim; same behaviour) - of the harness file sha256 785f697da5bd6029ba61926b4bb27c27d848273b17224fda65f82b40ff631172
// MANUAL (edit layer, uDPR - world pixels): ZukanHabitatWindow.OnCellChanged - for a cell in the first row the special-info panel
// moves one cell down. That offset is in UI units and must be scaled with Townmap.PcUnit. The generated body keeps the position
// in a local, so the hook wraps the panel's set_position, the body's only one: at 720p the position passes unchanged; otherwise,
// in the first row, the height is worked out again from the cursor's cell with the scaled offset. Nothing moves the cursor in
// between.
namespace Dpr.UI {
internal static class patch_ZukanHabitatWindow_m130
{
	public static void Position__m130(global::UnityEngine.Transform transform, global::UnityEngine.Vector3 pos, global::Dpr.UI.ZukanHabitatWindow self)
	{
		var townmap = self._townmap;
		float unit = townmap.PcUnit;
		if (unit != 1f)
		{
			var cellPos = townmap.ToCellPos(townmap.cursorPos);
			if ((int)cellPos.y == 0) pos.y = townmap.ToCellIconPos(cellPos).y + -24f * unit;
		}
		var icon = transform;   // the position the game sets, with our height
		icon.position = pos;
	}
}
}
