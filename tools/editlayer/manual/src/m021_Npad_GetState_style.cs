// MANUAL (edit layer, Switch SDK glue): nn.hid.Npad.GetState(ref NpadState, NpadId, NpadStyle) - our own PC body, written from
// the behaviour. The shipped wrapper picks the per-style read by the style it is given (FullKey, Handheld, JoyDual, JoyLeft,
// JoyRight; any other style reads nothing) and keeps the buttons the state held before the read as preButtons. The generated body
// is only a marker, because the per-style native reads are inlined into it; here each style calls its own NpadXxx.GetState, which
// the edit layer already replaces with the PC input (PcHid).
namespace nn.hid {
internal static partial class patch_Npad
{
	public static void GetState__m021(ref global::nn.hid.NpadState pOutValue, global::nn.hid.NpadId npadId, global::nn.hid.NpadStyle npadStyle)
	{
		var held = pOutValue.buttons;
		if (npadStyle == global::nn.hid.NpadStyle.FullKey) global::nn.hid.NpadFullKey.GetState(ref pOutValue, npadId);
		else if (npadStyle == global::nn.hid.NpadStyle.Handheld) global::nn.hid.NpadHandheld.GetState(ref pOutValue, npadId);
		else if (npadStyle == global::nn.hid.NpadStyle.JoyDual) global::nn.hid.NpadJoyDual.GetState(ref pOutValue, npadId);
		else if (npadStyle == global::nn.hid.NpadStyle.JoyLeft) global::nn.hid.NpadJoyLeft.GetState(ref pOutValue, npadId);
		else if (npadStyle == global::nn.hid.NpadStyle.JoyRight) global::nn.hid.NpadJoyRight.GetState(ref pOutValue, npadId);
		pOutValue.preButtons = held;
	}
}
}
