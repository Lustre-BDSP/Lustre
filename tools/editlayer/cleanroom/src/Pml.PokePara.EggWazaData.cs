// Clean-room implementation (pilot 2, batch 2). Written from specs/Pml.PokePara.EggWazaData.GetDataID.spec.md and
// interface/Pml.PokePara.EggWazaData.interface.md only.
// Round 2: host kind corrected to `public sealed partial class` (interface round-1 correction).
namespace Pml.PokePara
{
    public sealed partial class EggWazaData
    {
        private static uint GetDataID(MonsNo monsno, ushort formno)
        {
            if (global::Pml.Personal.PersonalSystem.GetMonsLabel(monsno) == 0)
                return 0;
            if (formno == 0)
                return (uint)monsno;

            // Ours: the form rows start right after the last species in use (the game: 494).
            var rows = global::Pml.PmlUse.Instance.TamagoWazaTable.Data;
            ushort species = (ushort)monsno;
            for (int i = global::Pml.MonsLimit.Tamago; i < rows.Length; i++)
            {
                if (rows[i].no == species && rows[i].formNo == formno)
                    return (uint)i;
            }
            return 0;
        }
    }
}
