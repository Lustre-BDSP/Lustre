// MANUAL (edit layer, ours): OnSizeChanged and SetColorType have SetKnob inlined and lose the UI-unit factor. At the only
// position write the hook calls SetKnob (which includes PcUnit) instead of using the computed vector. Both callers use their
// current _colorType; SetColorType stores the new colour before this place.
// COVERS-INLINED-LOCAL: Dpr.UI.PoketchAppColorChanger::SetKnob(Int32)
namespace Dpr.UI {
internal static class patch_PoketchAppColorChanger_m177
{
    public static void Knob__m177(global::UnityEngine.Transform target, global::UnityEngine.Vector3 value,
        global::Dpr.UI.PoketchAppColorChanger self)
    {
        self.SetKnob((int)self._colorType);
    }
}
}
