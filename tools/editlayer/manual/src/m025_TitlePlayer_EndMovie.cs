// MANUAL (edit layer, Switch video glue, with m024): TitlePlayer.EndMovie has MoviePlayer.Stop inlined, in the form that stops
// only the console's video player. On PC that player does not exist, so the opening movie was never stopped when the title skips
// it. Our PC body calls the movie player's own Stop (m024: the VideoPlayer path).
namespace Dpr.Movie {
internal partial class patch_TitlePlayer : global::Dpr.Movie.TitlePlayer
{
	public void EndMovie__m025() { _moviePlayer.Stop(); }
}
}
