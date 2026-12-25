// Where Wwise finds the game's sounds, and on Linux one sound bank folder for every PC build: the hook Wwise provides in
// AkBasePathGetter.
//
// PcWwiseStart: Wwise's C# side starts the engine, asks AkBasePathGetter for the folder of the banks and loads Init.bnk from it, in one
// go. The game's sounds are not in the player's StreamingAssets, where it would look, but in the data the player made. So the game side
// (PcPlatform.PcDataWwise) gives Wwise those folders at the moment it asks, and Init.bnk loads once, from the right place.
//
// Linux:
// The game's banks are the Switch originals; the setup puts them in StreamingAssets/Audio/GeneratedSoundBanks/Windows, and
// they play in Wwise's Windows runtime unchanged. Wwise picks the folder by platform (AkBasePathGetter.GetPlatformName):
// "Windows" for the Windows editor and players, "Linux" for Linux players - and nothing at all for the Linux editor
// (Wwise 2019.2 has no Linux editor support: it names no folder for it). Rather than ship a second copy of
// the 443 MB of banks, Linux editors and Linux players read the same Windows folder, through the hook Wwise provides for
// exactly this (a partial method of AkBasePathGetter). Windows and macOS builds have folders of their own name.
//
// The same hook is where Linux players set Wwise's audio API (PcWwiseLinuxOutput.cs): Wwise asks for the platform name when it
// first looks up its active platform settings, right before it builds its init settings, and by then the game's settings asset
// is loaded (it comes with the AudioManager prefab - earlier there is nothing to change).
#if UNITY_EDITOR_LINUX || !UNITY_EDITOR
public static class PcWwiseStart
{
    /// <summary>Set by the game side: gives the running engine the folders with the game's banks (AkSoundEngine.AddBasePath) and returns
    /// the folder for Wwise's own base path; null: nothing to give, Wwise looks in StreamingAssets.</summary>
    public static System.Func<string> Banks;
}

public partial class AkBasePathGetter
{
    static partial void GetCustomPlatformName(ref string platformName)
    {
#if UNITY_EDITOR_LINUX || (UNITY_STANDALONE_LINUX && !UNITY_EDITOR)
        platformName = "Windows";
        PcWwiseLinuxOutput.Apply();
#endif
#if !UNITY_EDITOR
        // The settings are looked up by this name before the engine runs; once it runs, only GetPlatformBasePath asks, and puts the name
        // behind its folder - a whole path takes that folder's place.
        string folder = PcWwiseStart.Banks != null && AkSoundEngine.IsInitialized() ? PcWwiseStart.Banks() : null;
        if (folder == null)
            return;
        platformName = folder;
        LogWarnings = false;            // (it would look for Init.bnk in that one folder; loading it reports what is really missing)
#endif
    }
}
#endif
