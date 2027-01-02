// PC platform layer: display the locally prepared rig in the model viewer.
namespace Dpr.UI
{
    internal static class patch_UIModelViewController_m191
    {
        public static void View__m191(UIModelViewController self, global::Pml.PokePara.PokemonParam pokemon,
            bool offsets, global::UnityEngine.Vector3 offset, global::UnityEngine.Vector3 rotation,
            float scale, global::UnityEngine.Vector3 attach)
        {
            var entry=self.modelParam;
            if (entry!=null && pokemon!=null) global::PcPlatform.PcAlphas.View(entry.gameObject,pokemon);
            if (!global::ZukanFormEx.Active || pokemon==null || entry==null || !entry.gameObject) return;
            var view=self._modelViewType;
            // (kept from page to page; the game places it anew only when the prefab has a Waist)
            if (entry.attachFrom==null) entry.attachTo.localPosition=entry.gameObject.transform.localPosition=global::UnityEngine.Vector3.zero;
            int species=(int)pokemon.GetMonsNo(), form=pokemon.GetFormNo();
            bool female=pokemon.GetSex()==global::Pml.Sex.FEMALE;
            global::PcPlatform.PcBattleModel.AttachView(entry.gameObject,species,form,pokemon.IsRare(),female,(ratio,low,high) =>
                {
                    if (!self || self.modelParam!=entry || !offsets) return;
                    float adjusted=scale*ratio;
                    // The size comparison draws both silhouettes at real size times one factor, the Pokemon's CompareScale.
                    if (view==UIModelViewController.ModelViewType.Compare)
                    {
                        adjusted=scale;
                        offset.y=-1-adjusted*global::UnityEngine.Mathf.Max(low,0);
                        self.SetModelOffset(offset);
                    }
                    else if (global::PcConvert.TrinityViewFits.TryGet(species,form,female,(int)view,out float fitted,out float y))
                    {
                        adjusted=fitted;
                        offset.y=y;
                        self.SetModelOffset(offset);
                    }
                    else if (view==UIModelViewController.ModelViewType.Party)
                    {
                        float lift=low>=.05f || low>.15f*(high-low) ? global::UnityEngine.Mathf.Min(.2f,adjusted*low) : 0;
                        offset.y=-.006f+lift-adjusted*global::UnityEngine.Mathf.Max(low,0);
                        self.SetModelOffset(offset);
                    }
                    float height=offset.y,size=adjusted;
                    global::PcConvert.TrinityViewFits.Keep((int)view,low,high,global::PcPlatform.PcBattleModel.Reach(entry.gameObject,rotation.y),ref adjusted,ref height);
                    if (height!=offset.y || adjusted!=size)
                    {
                        offset.y=height;
                        self.SetModelOffset(offset);
                    }
                    // The Pokedex viewer lowers a model by twice its CenterPointOffset, which an imported form shares with another
                    // species, and not at all when Luminescent's prefab for it has no Waist (Hisuian Sneasel stood above the picture).
                    // Hang it by its own middle, from the ground: a hovering one comes down in some motions. The picture is 2.68 high.
                    if (view==UIModelViewController.ModelViewType.Moving && high>0)
                    {
                        float ground=global::UnityEngine.Mathf.Min(low,0);
                        adjusted=global::UnityEngine.Mathf.Min(adjusted,2.3f/(high-ground));
                        entry.attachTo.localPosition=global::UnityEngine.Vector3.zero;
                        entry.gameObject.transform.localPosition=new global::UnityEngine.Vector3(0,-(ground+high)*.5f,0);
                        entry.attachPosY=0;
                    }
                    self.SetModelScale(adjusted);
                });
        }
    }
}
