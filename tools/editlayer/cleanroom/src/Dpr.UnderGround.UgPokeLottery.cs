// Clean-room implementation (pilot 2). Written from specs/Dpr.UnderGround.UgPokeLottery.CreatePokemonParam_by_Tokusei.spec.md and
// interface/Dpr.UnderGround.UgPokeLottery.interface.md only.
using Pml;
using Pml.PokePara;

namespace Dpr.UnderGround
{
    public partial class UgPokeLottery
    {
        private PokemonParam CreatePokemonParam_by_Tokusei(MonsNo monsNo, byte rareTryCount)
        {
            ushort level = GetPokeLevel(false);

            var party = PlayerWork.playerParty;
            if (party.GetMemberCount() == 0)
                return new PokemonParam(monsNo, level, 0UL);

            PokemonParam lead = party.GetMemberPointer(0u);
            InitialSpec spec = new InitialSpec();
            int itemRate = 60;

            switch (lead.GetTokuseiNo())
            {
                case TokuseiNo.HUKUGAN:
                case TokuseiNo.KYOUUN:
                    // chance stays 60
                    break;
                case TokuseiNo.SINKURO:
                    spec.seikaku = (ushort)lead.GetSeikaku();
                    itemRate = 50;
                    break;
                case TokuseiNo.PURESSYAA:
                case TokuseiNo.HARIKIRI:
                case TokuseiNo.YARUKI:
                    level = GetPokeLevel(true);
                    itemRate = 50;
                    break;
                case TokuseiNo.MEROMEROBODHI:
                    if (UnityEngine.Random.Range(0, 100) < 67)
                        spec.sex = lead.GetSex() == Sex.MALE ? (ushort)Sex.FEMALE : (ushort)Sex.MALE;
                    itemRate = 50;
                    break;
                default:
                    itemRate = 50;
                    break;
            }

            spec.monsno = monsNo;
            spec.level = level;
            spec.rareTryCount = global::Lumi.ShinyOdds.Underground(rareTryCount); // ours: the option "Shiny odds"
            if (UgFieldManager.isForceRareColor)
                spec.rareRnd = InitialSpec.INIT_SPEC_RARE_TRUE;

            // Shellos / Gastrodon East-West form from the zone the player came from.
            if (monsNo == MonsNo.KARANAKUSI || monsNo == MonsNo.TORITODON)
            {
                ushort form = 0; // ours: no matching minimap icon -> West
                var icons = UgResManager.UgMiniMap.Icon;
                for (int i = 0; i < icons.Length; i++)
                {
                    if (icons[i].zoneid == PlayerWork.transitionZoneID)
                    {
                        form = icons[i].IsEast ? (ushort)1 : (ushort)0;
                        break;
                    }
                }
                spec.formno = form;
            }

            PokemonParam pokemon = new PokemonParam(spec);
            global::Dpr.EncountTools.SetWildPokemonItem(pokemon, UnityEngine.Random.Range(0, 100), itemRate, 20);

            short eggMove = GetTamagoWazaNo(pokemon);
            if (eggMove >= 0)
                SetTamagoWaza(pokemon, (ushort)eggMove);

            return pokemon;
        }
    }
}
