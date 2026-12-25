// MANUAL (edit layer): PoketchAppCalc's static constructor creates its number culture by name. When .NET runs without culture
// data (DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=1) that throws CultureNotFoundException, the type initializer fails, and the
// calculator app throws on every frame. The hook takes the place of that constructor call: the named culture when it exists
// (always with ICU or NLS: unchanged), else a writable copy of the invariant culture, whose decimal formatting and parsing match.
using System.Globalization;

internal static class patch_PoketchAppCalc_m182
{
	public static CultureInfo TargetCulture__m182(string name)
	{
		try { return new CultureInfo(name); }
		catch (CultureNotFoundException) { return (CultureInfo)CultureInfo.InvariantCulture.Clone(); }
	}
}
