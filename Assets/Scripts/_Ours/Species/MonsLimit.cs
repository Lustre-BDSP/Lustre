#if !SWITCH
// PC platform layer: the species limit. The last species number comes from the loaded personal data: the end of the base-species
// block at its start (row i holds species i, i = 1..End; form rows follow it). The vanilla data gives End = 493 exactly;
// Luminescent Platinum 2.2F's gives 1010 (base rows for every species to Iron Leaves, those past 959 flagged unobtainable), the
// END = 1010 and TAMAGO = 1011 its own code patches in (github SaltContainer/Luminescent a8b0bf44, patches/drnd.slpatch bd_130:
// 0x3F1 / 0x3F2 / 0x3F3 = 1009 / 1010 / 1011 over the vanilla 492 / 493 / 494 at 11 / 10 / 12 sites; 495 is patched nowhere).
// The egg numbers follow it: Tamago = End + 1, DameTamago = Max = End + 2.
// Backported from uDPRE 0.5.15 (Pml.MonsLimit of its player: get_End, get_Tamago, get_DameTamago,
// get_Max, get_Added, get_EndNo, get_TamagoNo, get_DameTamagoNo,
// IsSpecies, SetFromPersonal, .cctor), reproduced as read from that build.
namespace Pml
{
	public static class MonsLimit
	{
		// The species count the game was compiled for (MonsNo.END).
		public const int CompiledEnd = 493;

		private static int _end = CompiledEnd;

		public static int End { get { return _end; } }
		public static int Tamago { get { return _end + 1; } }
		public static int DameTamago { get { return _end + 2; } }
		public static int Max { get { return _end + 2; } }
		// Species past the compiled limit.
		public static int Added { get { return _end - CompiledEnd; } }
		public static MonsNo EndNo { get { return (MonsNo)_end; } }
		public static MonsNo TamagoNo { get { return (MonsNo)(_end + 1); } }
		public static MonsNo DameTamagoNo { get { return (MonsNo)(_end + 2); } }

		public static bool IsSpecies(int monsno)
		{
			if (monsno < 1)
				return false;
			return monsno <= _end;
		}

		// uDPRE's SetFromPersonal took the highest VALID base-form row (959 with Luminescent's data); ours ends at the
		// last row of the leading base block whatever its valid flag, as Luminescent's code does. Never below the compiled 493.
		public static void SetFromPersonal(global::XLSXContent.PersonalTable table)
		{
			int end = CompiledEnd;
			if (table != null)
			{
				var rows = table.Personal;
				if (rows != null)
				{
					int last = 0;
					for (int i = 1; i < rows.Length; i++)
					{
						var row = rows[i];
						if (row == null || row.monsno != i || row.id != i)
							break;
						last = i;
					}
					if (last > end)
						end = last;
				}
			}
			if (end != _end)
				global::UnityEngine.Debug.Log(string.Concat(new object[] { "MonsLimit: species 1..", end, " (compiled ", CompiledEnd, "), egg ", end + 1 }));
			_end = end;
		}
	}
}
#endif
