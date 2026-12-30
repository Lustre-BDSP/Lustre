// Clean-room implementation (pilot 2, batch 2). Written from specs/Title.Initialize.spec.md and
// interface/Title.interface.md only.
public partial class Title
{
    private void Initialize()
    {
        _moviePlayer = GetComponent<Dpr.Movie.MoviePlayer>();
        _moviePlayer.Initialize(movieRendereObject);

        // Ours: the version follows the game being played (the shipped game always chose Diamond here).
        _diaVersion = !global::PcPlatform.PcConfig.IsShiningPearl;
        _lang = PlayerWork.msgLangID;
        _male = PlayerWork.playerSex;
        _skinType = PlayerWork.playerStatus.body_type;

        if (GameManager.playEnding)
        {
            PlayEndingSequence();
            return;
        }

        // Ours: after a soft reset the save is loaded at once, as if Continue had been chosen on the title screen.
        if (global::PcPlatform.PcSoftReset.IntoSave())
        {
            EndTitle();
            return;
        }

        // Ours: the start menu may take over; it starts the opening itself when the loaded game is played.
        if (global::PcPlatform.PcStartMenu.Show(PlayOpeningSequence))
            return;
        PlayOpeningSequence();
    }
}
