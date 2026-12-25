// Clean-room implementation (pilot 2, batch 2). Written from specs/Pml.PokePara.InitialSpec.ctor.spec.md and
// interface/Pml.PokePara.InitialSpec.interface.md only.
namespace Pml.PokePara
{
    public partial class InitialSpec
    {
        public InitialSpec()
        {
            if (global::Lumi.LumiMode.On)
            {
                // Luminescent fills the whole spec its own way.
                global::Lumi.SaveDex.Shiny_InitialSpec_ctor(this);
                return;
            }

            id = INIT_SPEC_ID_RANDOM;
            personalRnd = INIT_SPEC_PERSONALRND_RANDOM;
            rareRnd = INIT_SPEC_RARE_RANDOM;
            monsno = global::Pml.MonsLimit.TamagoNo; // ours: the game used 494
            formno = 0;
            level = 1;
            sex = 255;          // random
            seikaku = 65535;    // random
            tokuseiIndex = 255; // random
            rareTryCount = global::Lumi.Toggles.ShinyRollsVanilla(); // ours: the game used 1
            randomSeed = 0;
            isRandomSeedEnable = false;
            weight = 256;
            height = 256;
            friendship = 65535; // default
            talentVNum = 0;
            talentPower = new ushort[6];
            for (int i = 0; i < talentPower.Length; i++)
                talentPower[i] = 65535; // random
        }
    }
}
