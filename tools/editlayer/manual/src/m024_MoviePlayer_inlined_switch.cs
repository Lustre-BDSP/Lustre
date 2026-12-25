// LUSTRE RESTATED (no line of uDPR's source verbatim; same behaviour) - of the harness file sha256 33f156abd5886366e13c442c299c4af9cc308861d6a2dd99da5cd494d7bae796
// MANUAL (edit layer, Switch video glue; same kind as m021 / m022): MoviePlayer's public members inlined their *Switch twins,
// which drive the console's video player, so the edit layer's hooks on those twins (they play through Unity's VideoPlayer) never
// run. On PC there is no Switch video player: the movie's length read as 0, its end was never noticed, and the title waited for
// the opening movie forever. Our PC bodies, written from the behaviour: each member calls its *Switch twin.
// - Stop / JumpTo / IsLoop: the twin.
// - GetTime / GetLength: 0 while nothing plays, else the twin.
namespace Dpr.Movie {
internal partial class patch_MoviePlayer : global::Dpr.Movie.MoviePlayer
{
	public void Stop__m024() { StopSwitch(); }
	public void JumpTo__m024(float sec) { JumpToSwitch(sec); }
	public bool IsLoop__m024() { return IsLoopSwitch(); }
	public float GetTime__m024() { return _isPlaying ? GetTimeSwitch() : 0.0f; }
	public float GetLength__m024() { return _isPlaying ? GetLengthSwitch() : 0.0f; }
        /// <summary>
        /// Runs after each camera has drawn, so possibly several times a frame. Notices the end of a movie,
        /// then moves the player on by one step per frame.
        /// </summary>
        public void OnRenderObject__m024()
        {
            const float EndTolerance = 0.1f; // seconds

            // A length of 0 means that it is not known yet.
            if (_isPlaying && !IsLoop())
            {
                float length = GetLength();
                if (length > 0f && GetTime() >= length - EndTolerance)
                    _isPlaying = false;
            }

            // The component's Update clears the flag each frame.
            if (!isUpdateVideoOnThisFrame)
            {
                isUpdateVideoOnThisFrame = true;
                UpdateSwitch();
            }
        }
}
}
