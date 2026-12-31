// MANUAL (edit layer, ours - screens that are not 16:9): the picture before a battle fills a wide screen (PcPlatform.PcWideWipe).
internal static class patch_EncEffect_m268
{
    public static void Play__m268(EncEffectSequenceController self)
    {
        if (self._effectInstance != null && GameManager.fieldCamera != null)
            PcPlatform.PcWideWipe.On(self._effectInstance.gameObject, GameManager.fieldCamera.EncountEffectCamera);
    }
}
