// Clean-room implementation (pilot 2). Written from specs/Pml.Personal.PersonalSystem.GetDataID.spec.md,
// specs/Pml.Personal.PersonalSystem.GetDataID_AddPersonal.spec.md,
// specs/Pml.Personal.PersonalSystem.GetMonsLabel.spec.md (batch 3) and interface/Pml.Personal.PersonalSystem.interface.md only.
namespace Pml.Personal
{
    public static partial class PersonalSystem
    {
        private static uint GetDataID(MonsNo monsno, ushort formno)
        {
            // Ours: bound is the last species in use.
            if (monsno == MonsNo.NULL || (int)monsno > global::Pml.MonsLimit.End)
                return 0;
            if (formno == 0)
                return (uint)monsno;

            var row = m_alldata.Personal[(int)monsno];
            if (!row.IsValidData() || row.form_index == 0 || formno >= row.form_max)
                return (uint)monsno;
            return (uint)(formno + row.form_index - 1);
        }

        private static uint GetDataID_AddPersonal(MonsNo monsno, ushort formno)
        {
            // Ours: bound is the last species in use.
            if (monsno == MonsNo.NULL || (int)monsno > global::Pml.MonsLimit.End)
                return 0;

            var rows = global::Pml.PmlUse.Instance.AddPersonalTable.AddPersonal;
            ushort species = (ushort)monsno;
            for (int i = 0; i < rows.Length; i++)
            {
                if (rows[i].monsno == species && rows[i].formno == formno)
                    return (uint)i;
            }
            for (int i = 0; i < rows.Length; i++)
            {
                if (rows[i].monsno == species && rows[i].formno == 0)
                    return (uint)i;
            }
            return 0;
        }

        // Batch 3: specs/Pml.Personal.PersonalSystem.GetMonsLabel.spec.md
        public static int GetMonsLabel(MonsNo monsno)
        {
            // Ours: the egg numbers and the bound follow the species limit (the game: 494 / 495 and 493).
            if (monsno == global::Pml.MonsLimit.TamagoNo || monsno == global::Pml.MonsLimit.DameTamagoNo)
                return 0;
            if ((int)monsno > (int)global::Pml.MonsLimit.EndNo)
                return 0;
            return (int)monsno;
        }
    }
}
