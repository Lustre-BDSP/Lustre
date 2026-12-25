// MANUAL (edit layer, platform): Dpr.MsgWindow.MsgWindowInput.IsInputDecideButtonPush - the console build also accepts the
// keyboard's L key, a debug key that does nothing on the console. On PC, L is a binding of the right stick (PcHid) and must not
// confirm a message. A drop_call on that one key test makes it read false; the decide button is the only way left, as on the
// console. Descriptor only, no code of ours.
