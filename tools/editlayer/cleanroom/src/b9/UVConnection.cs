// Clean-room implementation of the set accessor of UVConnection's indexer (IL set_Item(int, UVConnection.Property)), written
// only from the clean-room batch 9 spec and its interface.
// SPLIT PROPERTY: only the set accessor is written here; the existing get accessor stays in the host and the integrator merges
// this `set` block into the existing indexer declaration (C# cannot split one indexer over two partial declarations).

public sealed partial class UVConnection
{
    /// <summary>Replaces one of the four slots. An index without a slot is ignored.</summary>
    public global::UVConnection.Property this[int index]
    {
        set
        {
            switch (index)
            {
                case 0: Property00 = value; break;
                case 1: Property01 = value; break;
                case 2: Property02 = value; break;
                case 3: Property03 = value; break;
            }
        }
    }
}
