// MANUAL (edit layer, ours): MessageWordSetHelper.SetPokemonNickNameWord takes every species from 494 on for no species. Its two
// uses of the number (the species' name, and the word data with its first sound) get the Pokemon's own one, up to the loaded
// species count. pp is the caller's parameter (^pp in the descriptor).
namespace Dpr.Message {
internal static class patch_MessageWordSetHelper_m238
{
	static int Species(global::Pml.PokePara.CoreParam pp)
	{
		int number = (int)pp.GetMonsNo();
		return number < global::Pml.MonsLimit.Tamago ? number : 0;
	}
	public static string Name__m238(global::Pml.MonsNo limited, global::Dpr.Message.MessageEnumData.MsgLangId language, global::Pml.PokePara.CoreParam pp)
	{
		return global::Pml.Personal.PersonalSystem.GetMonsName((global::Pml.MonsNo)Species(pp), language);
	}
	public static global::Dpr.Message.MessageGlossaryParseDataModel Word__m238(global::Dpr.Message.MessageManager manager, string file, int limited,
		global::Pml.PokePara.CoreParam pp)
	{
		return manager.GetNameMessageDataModel(file, Species(pp));
	}
}
}
