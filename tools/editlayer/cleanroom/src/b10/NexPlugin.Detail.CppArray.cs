// LUSTRE: the game's texts of this clean-room file are read from the user's own metadata at run time
// (global::PcPlatform.PcGameText.Lit(<string literal index>), tools/editlayer/gametext) - otherwise as written.
// Clean-room implementation of the "To write" members of the nested struct NexPlugin.Detail.CppArray, written only from
// the clean-room batch 10 spec and its interface.
// The struct's accessibility is left to the host part (not given by the interface; see QUESTIONS_c4.md Q1).

namespace NexPlugin
{
    internal static partial class Detail
    {
        partial struct CppArray
        {
            public void ToArray<T>(ref T[] list, int size)
            {
                // A null array is created with min(count, size) slots; an existing one is used as is (not resized/cleared).
                // Negative min value: OverflowException from the array creation (shipped).
                if (list == null)
                {
                    list = new T[global::System.Math.Min(count, size)];
                }

                if (size >= 1 && count >= 1)
                {
                    global::System.IntPtr p = ptr;
                    int i = 0;
                    do
                    {
                        // No length check: a short caller array throws IndexOutOfRangeException (shipped).
                        list[i] = (T)global::System.Runtime.InteropServices.Marshal.PtrToStructure(p, typeof(T));
                        p = new global::System.IntPtr(p.ToInt64() + global::System.Runtime.InteropServices.Marshal.SizeOf(typeof(T)));
                        i++;
                    }
                    while (i < size && i < count);
                }
            }

            public void ToList<T>(ref global::System.Collections.Generic.List<T> list)
            {
                // Created even when count is 0; an existing list is appended to, never cleared.
                if (list == null)
                {
                    list = new global::System.Collections.Generic.List<T>();
                }

                if (count >= 1)
                {
                    global::System.IntPtr p = ptr;
                    for (int i = 0; i < count; i++)
                    {
                        list.Add((T)global::System.Runtime.InteropServices.Marshal.PtrToStructure(p, typeof(T)));
                        p = new global::System.IntPtr(p.ToInt64() + global::System.Runtime.InteropServices.Marshal.SizeOf(typeof(T)));
                    }
                }
            }

            public global::System.Collections.Generic.List<T> ToList<T, U>() where U : global::NexPlugin.Detail.IExchangeList<T>
            {
                global::System.Collections.Generic.List<T> result = new global::System.Collections.Generic.List<T>();

                global::System.Collections.Generic.List<U> mirrors = new global::System.Collections.Generic.List<U>();
                ToList<U>(ref mirrors);

                foreach (U mirror in mirrors)
                {
                    result.Add(mirror.ExchangeStruct());
                }
                return result;
            }

            public static global::NexPlugin.Detail.CppArray StringToArray(global::System.Collections.Generic.List<global::System.IntPtr> useptr, string param)
            {
                global::NexPlugin.Detail.CppArray result = default(global::NexPlugin.Detail.CppArray);
                if (param == null || param.Length == 0)
                {
                    return result;
                }

                // UTF-8 of the string with one U+0000 appended: the buffer ends with one zero byte.
                byte[] bytes = global::System.Text.Encoding.UTF8.GetBytes(param + "\0");
                global::System.IntPtr buffer = global::NexPlugin.Detail.Util_UnmanagedManager.AllocHGlobal(bytes.Length, true);
                // Recorded before the copy; a null useptr throws here after the allocation (buffer leaks, shipped order).
                useptr.Add(buffer);
                global::System.Runtime.InteropServices.Marshal.Copy(bytes, 0, buffer, bytes.Length);

                result.count = bytes.Length; // byte count including the terminating zero, not the character count
                result.ptr = buffer;
                return result;
            }

            public static global::NexPlugin.Detail.CppArray ArrayToArray<T>(global::System.Collections.Generic.List<global::System.IntPtr> useptr, T[] param)
            {
                global::NexPlugin.Detail.CppArray result = default(global::NexPlugin.Detail.CppArray);
                if (param == null || param.Length == 0)
                {
                    return result;
                }

                result.count = param.Length;
                int elementSize = global::System.Runtime.InteropServices.Marshal.SizeOf(typeof(T));
                global::System.IntPtr block = global::NexPlugin.Detail.Util_UnmanagedManager.AllocHGlobal(elementSize * param.Length, true);
                // A null useptr throws here after the allocation (shipped order).
                useptr.Add(block);
                for (int i = 0; i < param.Length; i++)
                {
                    global::System.Runtime.InteropServices.Marshal.StructureToPtr<T>(param[i], new global::System.IntPtr(block.ToInt64() + (long)i * elementSize), false);
                }
                result.ptr = block;
                return result;
            }

            public static global::NexPlugin.Detail.CppArray ListToArray<T>(global::System.Collections.Generic.List<global::System.IntPtr> useptr, global::System.Collections.Generic.List<T> param)
            {
                global::NexPlugin.Detail.CppArray result = default(global::NexPlugin.Detail.CppArray);
                if (param == null || param.Count < 1)
                {
                    return result;
                }

                result.count = param.Count;
                int elementSize = global::System.Runtime.InteropServices.Marshal.SizeOf(typeof(T));
                global::System.IntPtr block = global::NexPlugin.Detail.Util_UnmanagedManager.AllocHGlobal(param.Count * elementSize, true);
                // A null useptr throws here after the allocation (shipped order).
                useptr.Add(block);
                for (int i = 0; i < param.Count; i++)
                {
                    // Nested CppArray items are copied as their two fields only; their buffers stay owned through useptr.
                    global::System.Runtime.InteropServices.Marshal.StructureToPtr<T>(param[i], new global::System.IntPtr(block.ToInt64() + (long)i * elementSize), false);
                }
                result.ptr = block;
                return result;
            }

            public static global::NexPlugin.Detail.CppArray ListToArray<U, T>(global::System.Collections.Generic.List<global::System.IntPtr> useptr, global::System.Collections.Generic.List<T> param)
            {
                // Lookups run before anything else (no empty/null shortcut, shipped): (List<IntPtr>, T) first, then (T).
                global::System.Type mirrorType = typeof(U);
                global::System.Reflection.ConstructorInfo ctor = mirrorType.GetConstructor(
                    new global::System.Type[] { typeof(global::System.Collections.Generic.List<global::System.IntPtr>), typeof(T) });
                bool passUseptr = ctor != null;
                if (!passUseptr)
                {
                    ctor = mirrorType.GetConstructor(new global::System.Type[] { typeof(T) });
                    if (ctor == null)
                    {
                        throw new global::System.NotSupportedException(global::PcPlatform.PcGameText.Lit(5784));
                    }
                }

                global::System.Collections.Generic.List<U> mirrors = new global::System.Collections.Generic.List<U>();
                // A null param fails here on enumeration (NullReferenceException, shipped).
                foreach (T item in param)
                {
                    object[] args = passUseptr ? new object[] { useptr, item } : new object[] { item };
                    // Constructor exceptions surface wrapped in TargetInvocationException (reflection invoke).
                    mirrors.Add((U)ctor.Invoke(args));
                }
                return ListToArray<U>(useptr, mirrors);
            }
        }
    }
}
