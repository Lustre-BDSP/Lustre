// Clean-room implementation of the EncountMonsLot RemoveAll predicate of UgMainProc (shipped:
// <>c__DisplayClass8_1.<EncountMonsLot>b__6), written only from
// the clean-room batch 5 spec and
// its interface.
// The compiler-generated names are not legal C#: the closure is the nested partial class DisplayClass8_1 (its fields
// TargetType, posList, index are declared by the host part) and the method EncountMonsLot_b__6 - see QUESTIONS 1.

public partial class UgMainProc
{
    private sealed partial class DisplayClass8_1
    {
        /// <summary>True when the entry sits at the chosen spawn position posList[index] (Vector3 ==; the Key is ignored).</summary>
        internal bool EncountMonsLot_b__6(System.Collections.Generic.KeyValuePair<int, UnityEngine.Vector3> x)
        {
            // posList / index read at call time.
            return x.Value == posList[index].Value;
        }
    }
}
