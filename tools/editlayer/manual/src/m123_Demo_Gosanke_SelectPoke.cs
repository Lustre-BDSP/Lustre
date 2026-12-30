// MANUAL (edit layer, ours - uDPRE 0.5.15 Nuzlocke + randomizer, both off by default): Demo_Gosanke.SelectPoke (iterator).
// 1. After the cursor position is wrapped around the three bags, Nuzlocke.NzField.StarterCursor may change it. A wrap of
//    MoveNext's one Mathf.Repeat call, so the changed value is what is stored and what the inlined cursor update reads. (The store
//    itself was the anchor before; "the third of three" was the one behind KeyRight in the generated code, so the rule by trainer ID
//    only counted after a press to the right.) A tap or the mouse points at the ball under it first: without that a tap on any ball
//    asked about the one the cursor stood on, and a touch player could not choose another.
// 2. The decide lambda plays the voice of the Pokemon the bag really gives (the randomizer's starter, PcRandomizer.Starter). A
//    wrap of the lambda's one PlayVoice call maps its species argument. The lambda is <SelectPoke>b__22_0 on Demo_Gosanke itself,
//    named directly.
namespace Dpr.Demo {
internal static class patch_Demo_Gosanke_m123
{
	public static float Cursor__m123(float t, float length, global::Dpr.Demo.Demo_Gosanke self)
	{
		int cursor = (int)global::UnityEngine.Mathf.Repeat(t, length);
		int ball = global::PcPlatform.PcMouseHover.Place(self.CursolParent, self.CursolPositions, 110f, 100f);
		int now = global::Nuzlocke.NzField.StarterCursor(ball >= 0 ? ball : cursor);
		if (now != cursor)
		{
			self.nowCursolPosIndex = now;
			self.UpdateBallAnimation();
		}
		return now;
	}
	public static global::Audio.AudioInstance Voice__m123(global::Pml.MonsNo monsNo, int a, int b, global::UnityEngine.Events.UnityAction<global::Audio.AudioInstance> onFinished)
	{
		return global::Dpr.SubContents.Utils.PlayVoice((global::Pml.MonsNo)global::PcRandomizer.Starter((int)monsNo), a, b, onFinished);
	}
}
}
