// MANUAL (edit layer, ours): Pml.WazaData.WazaDataSystem.GetWeather - Snowscape (National Dex, move 883) brings snow. The game
// has no weather for that number and answers "none", so an entry skip that answers for 883 and otherwise lets the original run
// changes nothing else.
using System;
namespace Pml.WazaData {
internal static partial class patch_WazaDataSystem
{
	public static bool GetWeather__m002(global::Pml.WazaNo wazano, out global::Pml.WazaData.WazaWeather __result)
	{
		__result = default;
		if (wazano == (global::Pml.WazaNo)883)
		{
			__result = global::Pml.WazaData.WazaWeather.SNOW;
			return true;
		}
		return false;
	}
}
}
