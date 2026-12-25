// Clean-room implementation of UnmanagedMemoryManager.ReadObject<T>, ReadArray<T>, ReadList<T>, WriteArray<T> and WriteList<T>,
// written only from the clean-room batch 9 spec and its interface.
// T is unconstrained (shipped metadata).

public partial class UnmanagedMemoryManager
{
    /// <summary>Reads one marshalled T at p into obj; false only for a zero pointer (a failed read still reports true; shipped).</summary>
    public static bool ReadObject<T>(global::System.IntPtr p, ref T obj)
    {
        try
        {
            if (p == global::System.IntPtr.Zero)
            {
                return false;
            }

            // obj is written only after a successful conversion.
            obj = (T)global::System.Runtime.InteropServices.Marshal.PtrToStructure(p, typeof(T));
            return true;
        }
        catch (global::System.Exception)
        {
            // Swallowed (shipped).
        }

        return true;
    }

    /// <summary>Reads arrayLength consecutive marshalled T into the caller's array; false only for a zero pointer.</summary>
    public static bool ReadArray<T>(global::System.IntPtr p, int arrayLength, ref T[] array)
    {
        try
        {
            if (p == global::System.IntPtr.Zero)
            {
                return false;
            }

            int stride = global::System.Runtime.InteropServices.Marshal.SizeOf(typeof(T)); // also when arrayLength <= 0
            long address = p.ToInt64();
            for (int i = 0; i < arrayLength; i++)
            {
                array[i] = (T)global::System.Runtime.InteropServices.Marshal.PtrToStructure(new global::System.IntPtr(address), typeof(T));
                address += stride;
            }

            return true;
        }
        catch (global::System.Exception)
        {
            // Swallowed; elements stored before the failure stay (shipped).
        }

        return true;
    }

    /// <summary>Replaces the caller's list contents with listCount consecutive marshalled T; false only for a zero pointer.</summary>
    public static bool ReadList<T>(global::System.IntPtr p, int listCount, ref global::System.Collections.Generic.List<T> list)
    {
        try
        {
            if (p == global::System.IntPtr.Zero)
            {
                return false;
            }

            int stride = global::System.Runtime.InteropServices.Marshal.SizeOf(typeof(T)); // a failure here leaves the list as it was
            list.Clear();
            long address = p.ToInt64();
            for (int i = 0; i < listCount; i++)
            {
                list.Add((T)global::System.Runtime.InteropServices.Marshal.PtrToStructure(new global::System.IntPtr(address), typeof(T)));
                address += stride;
            }

            return true;
        }
        catch (global::System.Exception)
        {
            // Swallowed; the list keeps the elements appended so far (shipped).
        }

        return true;
    }

    /// <summary>Copies every element (marshalled as T) into one new unmanaged block from Alloc; bufferSize gets its size. No exception handling.</summary>
    public static global::System.IntPtr WriteArray<T>(T[] array, ref int bufferSize)
    {
        if (array.Length == 0)
        {
            bufferSize = 0;
            return global::System.IntPtr.Zero;
        }

        int stride = global::System.Runtime.InteropServices.Marshal.SizeOf(typeof(T));
        bufferSize = checked(stride * array.Length);   // OURS (review fix): no wrapped size (shipped: unchecked)
        global::System.IntPtr block = Alloc(bufferSize);
        if (block == global::System.IntPtr.Zero)
        {
            bufferSize = 0;
            return global::System.IntPtr.Zero;
        }

        long address = block.ToInt64();
        for (int i = 0; i < array.Length; i++)
        {
            global::System.Runtime.InteropServices.Marshal.StructureToPtr<T>(array[i], new global::System.IntPtr(address), false);
            address += stride;
        }

        return block; // the caller owns it (host Free)
    }

    /// <summary>Copies every item (marshalled as T) into one new unmanaged block from Alloc; bufferSize gets its size. No exception handling.</summary>
    public static global::System.IntPtr WriteList<T>(global::System.Collections.Generic.List<T> list, ref int bufferSize)
    {
        if (list.Count == 0)
        {
            bufferSize = 0;
            return global::System.IntPtr.Zero;
        }

        int stride = global::System.Runtime.InteropServices.Marshal.SizeOf(typeof(T));
        bufferSize = checked(list.Count * stride);     // OURS (review fix): no wrapped size (shipped: unchecked)
        global::System.IntPtr block = Alloc(bufferSize);
        if (block == global::System.IntPtr.Zero)
        {
            bufferSize = 0;
            return global::System.IntPtr.Zero;
        }

        long address = block.ToInt64();
        foreach (T item in list)
        {
            global::System.Runtime.InteropServices.Marshal.StructureToPtr<T>(item, new global::System.IntPtr(address), false);
            address += stride;
        }

        return block; // the caller owns it (host Free)
    }
}
