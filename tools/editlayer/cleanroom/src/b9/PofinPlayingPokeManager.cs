// Clean-room implementation of PofinPlayingPokeManager.CompleteAction(PofinCookModel), written only from
// the clean-room batch 9 spec and its interface.

public partial class PofinPlayingPokeManager
{
    /// <summary>Makes every watching Pokemon react to the cooked poffin with an animation (foul, super mild, dislike, like; none when normal).</summary>
    public void CompleteAction(global::PofinCookModel resultModel)
    {
        // GetPofinData has side effects on the model: called exactly once.
        global::DPData.PoffinData poffin = resultModel.GetPofinData().Key;
        int mostFlavorIndex = poffin.GetMostFlavorIndex();

        for (int i = 0; i < fureaiPokes.Count; i++)
        {
            global::Dpr.FureaiHiroba.FureaiPokeModel poke = fureaiPokes[i];

            // Always asked first, also when the reaction ignores it (pure query).
            global::Pml.PokePara.TasteJudge judge = poke.GetPokeParam().JudgeTaste((global::Pml.PokePara.Taste)mostFlavorIndex);

            int anim;
            if (poffin.MstID == global::PofinCookModel.POFIN_ID_MAZUI)
            {
                anim = global::FieldPokemonEntity.Animation.Damage;
            }
            else if (poffin.MstID == global::PofinCookModel.POFIN_ID_CHYOUMAROYAKA)
            {
                anim = global::Dpr.SubContents.Utils.GetExistAnim(poke.entity, SuperMaroyakaAnimID);
            }
            else if (judge == global::Pml.PokePara.TasteJudge.DISLIKE)
            {
                anim = global::FieldPokemonEntity.Animation.Hate;
            }
            else if (judge == global::Pml.PokePara.TasteJudge.LIKE)
            {
                anim = global::Dpr.SubContents.Utils.GetExistAnim(poke.entity, LikeAnimID);
            }
            else
            {
                continue; // NORMAL: no reaction
            }

            global::Dpr.Field.Walking.PlayAnim action = new global::Dpr.Field.Walking.PlayAnim(anim);
            poke.AI.GetNowState().Play(action, null);
        }
    }
}
