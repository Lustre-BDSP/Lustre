// MANUAL (edit layer, ours): the Underground's wall-digging page asks for the left mouse button where it wants a touch. Unity's own answer
// also counts a finger on one of the touch controls' buttons, and nothing in a scripted run: PcDigPage.Pressed is the pointer's press only.
namespace Dpr.DigFossil {
internal static class patch_DigFossil_m257
{
	public static bool Pressed__m257(int button) => global::PcPlatform.PcDigPage.Pressed;
}
}
