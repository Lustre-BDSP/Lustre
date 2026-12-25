// MANUAL (edit layer, ours - uDPRE 0.5.15 Nuzlocke + randomizer, both off by default): Demo_Gosanke.SelectPoke (iterator).
// 1. After the cursor position is wrapped around the three bags, Nuzlocke.NzField.StarterCursor may change it. store_value on
//    that store of nowCursolPosIndex (the third of MoveNext's three), so the changed value is there before the inlined cursor
//    update reads it.
// 2. The decide lambda plays the voice of the Pokemon the bag really gives (the randomizer's starter, PcRandomizer.Starter). A
//    wrap of the lambda's one PlayVoice call maps its species argument. The lambda is <SelectPoke>b__22_0 on Demo_Gosanke itself,
//    named directly.
namespace Dpr.Demo {
internal static class patch_Demo_Gosanke_m123
{
	public static int Cursor__m123(global::Dpr.Demo.Demo_Gosanke self, int __value)
	{
		return global::Nuzlocke.NzField.StarterCursor(__value);
	}
	public static global::Audio.AudioInstance Voice__m123(global::Pml.MonsNo monsNo, int a, int b, global::UnityEngine.Events.UnityAction<global::Audio.AudioInstance> onFinished)
	{
		return global::Dpr.SubContents.Utils.PlayVoice((global::Pml.MonsNo)global::PcRandomizer.Starter((int)monsNo), a, b, onFinished);
	}
}
}
