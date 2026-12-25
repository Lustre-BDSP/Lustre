// LUSTRE: the game's texts of this clean-room file are read from the user's own metadata at run time
// (global::PcPlatform.PcGameText.Lit(<string literal index>), tools/editlayer/gametext) - otherwise as written.
// Clean-room implementation (pilot 2). Written from specs/Dpr.Movie.MoviePlayer.PlayStreaming.spec.md and
// interface/Dpr.Movie.MoviePlayer.interface.md only.
namespace Dpr.Movie
{
    public partial class MoviePlayer
    {
        public void PlayStreaming(string path, bool loop = false)
        {
            string fileName = path + global::PcPlatform.PcGameText.Lit(14669);
            // OURS: the mod layers, and a movie inside a Lustre data file.
            string fullPath = global::PcPlatform.PcMovies.Playable(global::PcPlatform.PcMods.Resolve(global::PcPlatform.PcData.StreamingAssets + "/" + fileName));
            PlayStreamingSwitch(fullPath, loop);
        }
    }
}
