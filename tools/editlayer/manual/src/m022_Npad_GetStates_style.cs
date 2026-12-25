// MANUAL (edit layer, Switch SDK glue): nn.hid.Npad.GetStates(NpadStateArrayItem[], int, NpadId, NpadStyle) - our own PC body,
// written from the behaviour. The shipped wrapper picks the per-style history read by the style it is given and returns how many
// samples it wrote; any other style returns 0 and leaves the array alone. The array is an output buffer: for a known style every
// element comes back, the ones the read did not write as zero. The generated body is only a marker, because the per-style native
// reads are inlined into it; here each style calls its own NpadXxx.GetStates, which the edit layer already replaces with the PC
// input (PcHid).
namespace nn.hid {
internal static partial class patch_Npad
{
	public static int GetStates__m022(global::nn.hid.NpadStateArrayItem[] pOutValues, int count, global::nn.hid.NpadId npadId, global::nn.hid.NpadStyle npadStyle)
	{
		bool known = npadStyle == global::nn.hid.NpadStyle.FullKey || npadStyle == global::nn.hid.NpadStyle.Handheld
			|| npadStyle == global::nn.hid.NpadStyle.JoyDual || npadStyle == global::nn.hid.NpadStyle.JoyLeft || npadStyle == global::nn.hid.NpadStyle.JoyRight;
		if (!known) return 0;
		if (pOutValues != null) global::System.Array.Clear(pOutValues, 0, pOutValues.Length);
		if (npadStyle == global::nn.hid.NpadStyle.FullKey) return global::nn.hid.NpadFullKey.GetStates(pOutValues, count, npadId);
		if (npadStyle == global::nn.hid.NpadStyle.Handheld) return global::nn.hid.NpadHandheld.GetStates(pOutValues, count, npadId);
		if (npadStyle == global::nn.hid.NpadStyle.JoyDual) return global::nn.hid.NpadJoyDual.GetStates(pOutValues, count, npadId);
		if (npadStyle == global::nn.hid.NpadStyle.JoyLeft) return global::nn.hid.NpadJoyLeft.GetStates(pOutValues, count, npadId);
		return global::nn.hid.NpadJoyRight.GetStates(pOutValues, count, npadId);
	}
}
}
