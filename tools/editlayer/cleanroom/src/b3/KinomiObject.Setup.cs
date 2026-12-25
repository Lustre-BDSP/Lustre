// Clean-room implementation of KinomiObject.Setup(KinomiObject.ObjectType), written only from
// the clean-room batch 3 spec and its interface.

public partial class KinomiObject
{
    /// <summary>Lazily builds the visual object of one berry-patch state under Parent and remembers it in Objects.</summary>
    public void Setup(global::KinomiObject.ObjectType type)
    {
        // Slot already holds a (Unity non-null) object -> nothing to do. Out-of-range type throws here.
        if (Objects[(int)type] != null)
        {
            return;
        }

        // Common-object types (Soil 0, Seeding 1, Wet 2).
        if (type < global::KinomiObject.ObjectType.Growed)
        {
            global::KinomiResources.CommonObjectType kind;
            if (type == global::KinomiObject.ObjectType.Soil)
            {
                kind = global::KinomiResources.CommonObjectType.MoriSoil;
            }
            else if (type == global::KinomiObject.ObjectType.Seeding)
            {
                kind = global::KinomiResources.CommonObjectType.Seeding;
            }
            else
            {
                // Wet
                kind = global::KinomiResources.CommonObjectType.WetSoil;
            }

            UnityEngine.GameObject common = UnityEngine.Object.Instantiate(this.KinomiResources.GetCommonObject(kind));
            SetParent(common);
            Objects[(int)type] = common;
            return;
        }

        // Grown types (Growed 3 and above) - the plant always goes to slot Growed.
        UnityEngine.GameObject growed = UnityEngine.Object.Instantiate(this.KinomiResources.GetGrowedObject(TagNo));
        SetParent(growed);
        Objects[(int)global::KinomiObject.ObjectType.Growed] = growed;

        for (int i = 0; i < GrowedObjectName.Length; i++)
        {
            // Direct child by name; a missing child throws (as shipped).
            UnityEngine.GameObject part = growed.transform.Find(GrowedObjectName[i]).gameObject;
            part.SetActive(false);
            Objects[(int)global::KinomiObject.ObjectType.GrowedMiki + i] = part;
        }
    }
}
