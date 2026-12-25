// MANUAL (edit layer, ours): GetMonsName's two overloads have GetMonsLabel's old species limit inlined. The label is put right at
// the message lookup with the patched GetMonsLabel; the generated language selection and lookup order stay. monsNo is the
// caller's parameter (^monsNo in the descriptor).
// COVERS-INLINED-LOCAL: Pml.Personal.PersonalSystem::GetMonsLabel(MonsNo)
namespace Pml.Personal {
internal static class patch_PersonalSystem_m174
{
    public static string Name__m174(global::Dpr.Message.MessageManager manager, string file, int label, global::Pml.MonsNo monsNo)
    {
        return manager.GetNameMessage(file, global::Pml.Personal.PersonalSystem.GetMonsLabel(monsNo));
    }
    public static string LanguageName__m174(global::Dpr.Message.MessageManager manager, string file, int label,
        global::Dpr.Message.MessageEnumData.MsgLangId language, global::Pml.MonsNo monsNo)
    {
        return manager.GetNameMessage(file, global::Pml.Personal.PersonalSystem.GetMonsLabel(monsNo), language);
    }
}
}
