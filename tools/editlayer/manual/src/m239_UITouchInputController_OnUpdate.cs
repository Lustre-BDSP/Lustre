// MANUAL (edit layer, uDPR - mouse input): UITouchInputController.OnUpdate reads its touches from PcMouseTouch, where the mouse
// counts as a finger, instead of Unity's Input. Both reads go straight to PcMouseTouch's members of the same shape (the
// descriptors); nothing else changes, so there is no code here.
