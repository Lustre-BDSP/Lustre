// Clean-room implementation of Dpr.UnderGround.StatueBuff.CalcStatueData() and UpdateIcons(), written only from
// the clean-room batch 4 spec,UpdateIcons}.spec.md and its interface.
// A lambda replaces the shipped <>c__DisplayClass18_0.<CalcStatueData>b__0.

namespace Dpr.UnderGround
{
    public partial class StatueBuff
    {
        /// <summary>Per-type encounter bonus and total floor area of the statues in the collected secret bases.</summary>
        private void CalcStatueData()
        {
            statueGridNum = 0;
            AddTypeKakurituDic.Clear();

            for (int b = 0; b < secretBases.Count; b++)
            {
                global::DPData.UgSecretBase secretBase = secretBases[b];
                if (secretBase.isNull)
                {
                    continue;
                }

                for (int s = 0; s < secretBase.ugStoneStatue.Length; s++)
                {
                    int id = secretBase.ugStoneStatue[s].statueId;
                    if (id == 0)
                    {
                        continue;
                    }

                    var data = System.Array.Find(statueData.table, x => x.statueId == id);
                    if (data == null)
                    {
                        continue;
                    }

                    if (data.type1Id != -1)
                    {
                        if (AddTypeKakurituDic.ContainsKey(data.type1Id))
                        {
                            AddTypeKakurituDic[data.type1Id] += data.pokeTypeEffect[0];
                        }
                        else
                        {
                            AddTypeKakurituDic.Add(data.type1Id, data.pokeTypeEffect[0]);
                        }
                    }

                    if (data.type2Id != -1)
                    {
                        if (AddTypeKakurituDic.ContainsKey(data.type2Id))
                        {
                            AddTypeKakurituDic[data.type2Id] += data.pokeTypeEffect[1];
                        }
                        else
                        {
                            AddTypeKakurituDic.Add(data.type2Id, data.pokeTypeEffect[1]);
                        }
                    }

                    statueGridNum += data.width * data.height;
                }
            }
        }

        /// <summary>One icon per collected secret base showing its strongest statue effect.</summary>
        public void UpdateIcons()
        {
            ClearIcons();

            // Every base (no filtering), all computed before any icon is created.
            System.Collections.Generic.List<System.ValueTuple<int, int>> effects = new System.Collections.Generic.List<System.ValueTuple<int, int>>();
            for (int i = 0; i < secretBases.Count; i++)
            {
                effects.Add(GetMaxStatueEff(secretBases[i]));
            }

            for (int i = 0; i < effects.Count; i++)
            {
                UnityEngine.GameObject iconObject = UnityEngine.Object.Instantiate<UnityEngine.GameObject>(IconPrefab, IconsParent);
                iconObject.SetActive(true);
                UIStatueBuffIcon icon = iconObject.GetComponent<UIStatueBuffIcon>();
                icon.SetData(effects[i].Item1, effects[i].Item2, IconAtlas);
                Icons.Add(icon);
            }
        }
    }
}
