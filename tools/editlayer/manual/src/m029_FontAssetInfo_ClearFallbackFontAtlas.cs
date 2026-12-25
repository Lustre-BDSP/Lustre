// MANUAL (edit layer, quit path): FontAssetInfo.ClearFallbackFontAtlas - nothing to clear once the player is quitting.
// Sequencer.OnDestroy destroys the FontManager after Unity has destroyed the dynamic atlas textures, and TextMesh Pro's clearing
// then reads them: a NullReferenceException at every quit. The hook skips the whole method at its entry while
// PcExitGuard.Quitting is set.
namespace Dpr.Message {
internal partial class patch_FontAssetInfo : global::Dpr.Message.FontAssetInfo
{
	patch_FontAssetInfo() : base(null, null) { }   // C# only (the class has no parameterless constructor); graft drops it
	public bool ClearFallbackFontAtlas__m029()
	{
		return global::PcPlatform.PcExitGuard.Quitting;
	}
}
}
