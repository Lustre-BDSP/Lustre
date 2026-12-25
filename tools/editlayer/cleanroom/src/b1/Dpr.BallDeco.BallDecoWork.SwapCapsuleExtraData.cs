namespace Dpr.BallDeco
{
    public static partial class BallDecoWork
    {
        // Two Pokemon have changed places: the notes where each ball capsule's Pokemon sits follow them.
        // Tray -1 is the party. Either place may hold a Pokemon without a capsule.
        public static void SwapCapsuleExtraData(int tray1, int pos1, int tray2, int pos2)
        {
            int[] trays = m_ballDecoExtraData.AttachCapsuleTrays;
            int[] positions = m_ballDecoExtraData.AttachCapsulePositions;

            // Every capsule is looked at once, so one that has just moved cannot be moved back.
            for (int capsule = 0; capsule < trays.Length; capsule++)
            {
                if (trays[capsule] == tray1 && positions[capsule] == pos1)
                {
                    trays[capsule] = tray2;
                    positions[capsule] = pos2;
                }
                else if (trays[capsule] == tray2 && positions[capsule] == pos2)
                {
                    trays[capsule] = tray1;
                    positions[capsule] = pos1;
                }
            }
        }
    }
}
