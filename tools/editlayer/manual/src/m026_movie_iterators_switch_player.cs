// MANUAL (edit layer, Switch video glue, with m024 / m025): the state machines of TitlePlayer's PlayOpening / EndOpening /
// PlayTitle / EndTitle and EndingPlayer's OnUpdate / PlayEnding / EndEnding inlined MoviePlayer.GetTime and Stop in the form that
// asks only the console's video player. On PC that player does not exist: the time stayed 0 and the opening waited for it
// forever. In these methods only, the read of the Switch player gives the movie player itself (null while it has no VideoPlayer),
// and the calls of GetCurrentTime and Stop go to the movie player's twins, which the edit layer runs on the VideoPlayer. The
// stand-in is the MoviePlayer typed as object: these bodies only test it for null or make one of the two redirected calls with
// it.
namespace Dpr.Movie {
internal partial class patch_MoviePlayer : global::Dpr.Movie.MoviePlayer
{
	public static object SwitchPlayer__m026(global::Dpr.Movie.MoviePlayer movie) => movie != null && movie._videoPlayer != null ? movie : null;
	public static float SwitchPlayerGetCurrentTime__m026(object player) => ((global::Dpr.Movie.MoviePlayer)player).GetTimeSwitch();
	public static void SwitchPlayerStop__m026(object player) => ((global::Dpr.Movie.MoviePlayer)player).StopSwitch();
}
}
