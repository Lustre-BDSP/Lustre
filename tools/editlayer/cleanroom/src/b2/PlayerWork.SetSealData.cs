// Clean-room implementation of PlayerWork.SetSealData(int, SaveSealData), written only from
// the clean-room batch 2 spec and its interface.

public partial class PlayerWork
{
    /// <summary>Stores one seal kind's save record and returns the stored record.</summary>
    public static global::Dpr.BallDeco.SaveSealData SetSealData(int id, global::Dpr.BallDeco.SaveSealData value)
    {
        // The singleton's save array; an id outside it throws IndexOutOfRangeException before anything is written.
        global::Dpr.BallDeco.SaveSealData[] saveSeal =
            global::SmartPoint.Components.PlayerPrefsProvider<global::PlayerWork>.instance._saveData.saveSeal;
        saveSeal[id] = value;
        return saveSeal[id];
    }
}
