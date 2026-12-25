#if !SWITCH
// PC platform layer: the game's movies. Unity's video player takes a file's path and cannot start inside a file, so a movie
// in a Lustre data file is copied to the working files when it is played (37 MB at most); only the one played last stays.
using System;
using System.IO;

namespace PcPlatform
{
    public static class PcMovies
    {
        const string Folder = "movie";

        /// <summary>A path the video player can open.</summary>
        public static string Playable(string path)
        {
            string file;
            try { file = PcConvert.PackFiles.OnDisk(path, Folder); }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
            {
                PcConfig.Log("the movie " + path + " cannot be played: " + e.Message);
                return path;
            }
            if (file != path)
                try
                {
                    foreach (var d in Directory.GetDirectories(PcConvert.DataPlaces.Work(Folder)))
                        if (d != Path.GetDirectoryName(file))
                            try { Directory.Delete(d, true); } catch (Exception) { }         // (still open: another time)
                }
                catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { PcConfig.Log("old copies of movies stay: " + e.Message); }
            return file;
        }
    }
}
#endif
