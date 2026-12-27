// MANUAL (edit layer, ours): music from other games (PcMusicPlayer) hears of the game's music events - the ones that stop it, silence it or bring it back. The event itself is posted as ever.
internal static class patch_Music_m248
{
	public static void Posted__m248(global::Audio.AudioManager self, uint eventId, uint callbackFlags, bool isThroughSameEvent) { global::PcPlatform.PcMusicPlayer.Posted(eventId); }
	public static void Again__m248(global::Audio.AudioManager self, uint eventId, uint callbackFlags) { global::PcPlatform.PcMusicPlayer.Posted(eventId); }
}
