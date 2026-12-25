// Clean-room implementation (pilot 2). Written from specs/Dpr.UI.PoketchAppCalc.PlayPokemonVoice.spec.md and
// interface/Dpr.UI.PoketchAppCalc.interface.md only.
using Pml;

namespace Dpr.UI
{
    public partial class PoketchAppCalc
    {
        private void PlayPokemonVoice(decimal number)
        {
            if (number < 0m || number > uint.MaxValue)
                return;

            uint monsNo = (uint)number; // fraction dropped

            // 493 stays silent as the shipped game; ours: upper bound follows the loaded species count.
            if (monsNo == 0 || monsNo == (uint)MonsNo.END || (long)monsNo > global::Pml.MonsLimit.End)
                return;

            DPData.GET_STATUS status = ZukanWork.GetStatus(monsNo);
            if (status == DPData.GET_STATUS.SEE || status == DPData.GET_STATUS.GET)
                _poketchInstance.PlayPokemonVoice((MonsNo)monsNo);
        }
    }
}
