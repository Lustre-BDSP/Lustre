// Clean-room implementation of DPData.PoffinSaveData._DebugFull(int), written only from
// the clean-room batch 5 spec and its interface.

namespace DPData
{
    public partial struct PoffinSaveData
    {
        /// <summary>Debug: fills every poffin slot with a test poffin (id (i + 10) rem mod, level 10, taste 10).</summary>
        public void _DebugFull(int mod = 1)
        {
            // Length re-read every iteration; CookingCount untouched.
            for (int i = 0; i < Poffins.Length; i++)
            {
                byte[] flavor = new byte[5];
                flavor[0] = 10;

#if !SWITCH
                // Ours: shipped (AArch64) never traps on a zero divisor; PcIntDiv.Rem reproduces that on PC.
                int remainder = global::PcPlatform.PcIntDiv.Rem(i + 10, mod);
#else
                int remainder = (i + 10) % mod;
#endif

                Poffins[i] = new PoffinData(unchecked((byte)remainder), 10, 10, flavor);
            }
        }
    }
}
