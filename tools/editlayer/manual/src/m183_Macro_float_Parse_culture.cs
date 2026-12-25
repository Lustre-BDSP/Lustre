// MANUAL (edit layer): SequenceEditor.Macro.float_Parse creates its parsing culture by name (CreateSpecificCulture) the first
// time it runs. Without culture data (DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=1) that throws CultureNotFoundException and every
// sequence macro that parses a float fails. The call goes to this hook: the named culture when it exists (unchanged with ICU or
// NLS), else a writable copy of the invariant culture, which parses the same numbers (only infinity is spelled differently).
using System.Globalization;

internal static class patch_Macro_m183
{
	public static CultureInfo CreateSpecificCulture__m183(string name)
	{
		try { return CultureInfo.CreateSpecificCulture(name); }
		catch (CultureNotFoundException) { return (CultureInfo)CultureInfo.InvariantCulture.Clone(); }
	}
}
