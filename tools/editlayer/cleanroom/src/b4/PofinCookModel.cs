// Clean-room implementation of the PofinCookModel constructor (with its two field initialisers) and GetPofinData(), written
// only from the clean-room batch 4 spec,GetPofinData}.spec.md and its interface.

public partial class PofinCookModel
{
    /// <summary>Builds and evaluates the result model of one poffin-cooking session.</summary>
    public PofinCookModel(float time, int sear, int spill, int teamHosei, params global::Dpr.Item.ItemInfo[] kinomi)
    {
        // The two field initialisers (the fields are declared elsewhere - QUESTIONS 3); object's ctor has no effect.
        kinomiData = new();
        AjiParam = new byte[5];

        // 2.-3.
        kinomiInfo = kinomi;
        Init();
        CookedTime = time;
        SearCount = sear;
        SpillCount = spill;
        TeamHosei = teamHosei;

        // GetPofinData is called for what it sets: PlusCount and, for a failed poffin, the flavours it draws at random
        // (one draw here, before the caller asks for the result).
        CalcParam();
        GetPofinData();
    }

    /// <summary>The resulting poffin (kind, level, taste, flavour copy) and the number made (= berry slots).</summary>
    public System.Collections.Generic.KeyValuePair<global::DPData.PoffinData, int> GetPofinData()
    {
        // Read first.
        int count = kinomiInfo.Length;

        // Also sets PlusCount.
        System.Collections.Generic.List<System.Collections.Generic.KeyValuePair<int, int>> plus = GetPlusParam();

        global::DPData.PoffinData poffin;
        if (PlusCount == 0 || MinusCount > 3 || SameKinomiCount >= 2)
        {
            // Failed poffin: flavours re-rolled into AjiParam on every call (shipped, kept).
            bool[] flags = GetRandomFlavor3();
            for (int i = 0; i < flags.Length; i++)
            {
                AjiParam[i] = flags[i] ? (byte)2 : (byte)0;
            }

            poffin = new global::DPData.PoffinData((byte)POFIN_ID_MAZUI, 2, Taste, System.Linq.Enumerable.ToArray(AjiParam));
        }
        else
        {
            System.Collections.Generic.KeyValuePair<int, int> top = plus[0];
            byte kind;
            if (top.Value >= 95 && SearCount == 0 && SpillCount == 0)
            {
                kind = (byte)POFIN_ID_CHYOUMAROYAKA;
            }
            else if (top.Value >= 50)
            {
                kind = (byte)POFIN_ID_MAROYAKA;
            }
            else if (PlusCount > 3)
            {
                kind = (byte)POFIN_ID_KUDOI;
            }
            else if (PlusCount == 3)
            {
                kind = (byte)POFIN_ID_KOTTERI;
            }
            else if (PlusCount == 2)
            {
                System.Collections.Generic.KeyValuePair<int, int> second = plus[1];
                kind = (byte)(top.Key * 5 + second.Key + (top.Key >= second.Key ? 1 : 0));
            }
            else if (PlusCount == 1)
            {
                kind = (byte)(top.Key * 5);
            }
            else
            {
                kind = 255;
            }

            poffin = new global::DPData.PoffinData(kind, (byte)top.Value, Taste, System.Linq.Enumerable.ToArray(AjiParam));
        }

        return new System.Collections.Generic.KeyValuePair<global::DPData.PoffinData, int>(poffin, count);
    }
}
