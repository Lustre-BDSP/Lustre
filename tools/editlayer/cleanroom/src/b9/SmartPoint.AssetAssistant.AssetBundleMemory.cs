// LUSTRE: the game's texts of this clean-room file are read from the user's own metadata at run time
// (global::PcPlatform.PcGameText.Lit(<string literal index>), tools/editlayer/gametext) - otherwise as written.
// Clean-room implementation of AssetBundleMemory.LoadFromFile(string), written only from
// the clean-room batch 9 spec and
// its interface.

namespace SmartPoint.AssetAssistant
{
    public partial class AssetBundleMemory
    {
        /// <summary>Reads an asset bundle pack file and registers each packed bundle's bytes under its node name; false when missing.</summary>
        public static bool LoadFromFile(string path)
        {
            global::UnityEngine.Debug.Log(global::PcPlatform.PcGameText.Lit(413) + path);
            if (!global::PcConvert.PackFiles.Exists(path))
            {
                global::UnityEngine.Debug.Log(global::PcPlatform.PcGameText.Lit(414) + path);
                return false;
            }

            global::UnityEngine.Debug.Log(global::PcPlatform.PcGameText.Lit(415) + path);
            byte[] bytes = global::PcConvert.PackFiles.ReadAllBytes(path);

            int headerSize = global::System.Runtime.InteropServices.Marshal.SizeOf<global::SmartPoint.AssetAssistant.AssetBundlePackHeader>();
            int nodeSize = global::System.Runtime.InteropServices.Marshal.SizeOf<global::SmartPoint.AssetAssistant.AssetBundlePackNode>();

            // OURS (review fix): a malformed pack (too short, negative or oversized count, a node range outside the file) is
            // refused before the node table is allocated or anything is registered, and the call returns false. The shipped
            // code threw part-way, after allocating, and kept the entries registered before the bad node. Both unmanaged
            // blocks are now freed (shipped: never freed). Entries are added only after every node has passed; existing
            // entries still win.
            if (bytes.Length < headerSize)
            {
                return false;
            }

            global::SmartPoint.AssetAssistant.AssetBundlePackHeader header;
            global::System.IntPtr headerBlock = global::System.Runtime.InteropServices.Marshal.AllocHGlobal(headerSize);
            try
            {
                global::System.Runtime.InteropServices.Marshal.Copy(bytes, 0, headerBlock, headerSize);
                header = global::System.Runtime.InteropServices.Marshal.PtrToStructure<global::SmartPoint.AssetAssistant.AssetBundlePackHeader>(headerBlock);
            }
            finally
            {
                global::System.Runtime.InteropServices.Marshal.FreeHGlobal(headerBlock);
            }

            long tableSizeLong = (long)nodeSize * header.count;
            if (header.count < 0 || headerSize + tableSizeLong > bytes.Length)
            {
                return false;
            }

            int tableSize = (int)tableSizeLong;
            global::SmartPoint.AssetAssistant.AssetBundlePackNode[] nodes = new global::SmartPoint.AssetAssistant.AssetBundlePackNode[header.count];
            if (tableSize > 0)
            {
                global::System.IntPtr nodeBlock = global::System.Runtime.InteropServices.Marshal.AllocHGlobal(tableSize);
                try
                {
                    global::System.Runtime.InteropServices.Marshal.Copy(bytes, headerSize, nodeBlock, tableSize);
                    for (int i = 0; i < nodes.Length; i++)
                    {
                        nodes[i] = global::System.Runtime.InteropServices.Marshal.PtrToStructure<global::SmartPoint.AssetAssistant.AssetBundlePackNode>(
                            nodeBlock + i * nodeSize);
                    }
                }
                finally
                {
                    global::System.Runtime.InteropServices.Marshal.FreeHGlobal(nodeBlock);
                }
            }

            long dataStart = headerSize + tableSizeLong;
            for (int i = 0; i < nodes.Length; i++)
            {
                global::SmartPoint.AssetAssistant.AssetBundlePackNode node = nodes[i];
                if (node.name == null || node.offsetInBytes < 0 || node.dataSize < 0
                    || dataStart + node.offsetInBytes + node.dataSize > bytes.Length)
                {
                    return false;
                }
            }

            global::System.Collections.Generic.List<global::System.Collections.Generic.KeyValuePair<string, byte[]>> staged =
                new global::System.Collections.Generic.List<global::System.Collections.Generic.KeyValuePair<string, byte[]>>();
            global::System.Collections.Generic.HashSet<string> stagedNames =
                new global::System.Collections.Generic.HashSet<string>(_memoryLookupFromAssetPath.Comparer);
            for (int i = 0; i < nodes.Length; i++)
            {
                global::SmartPoint.AssetAssistant.AssetBundlePackNode node = nodes[i];
                if (_memoryLookupFromAssetPath.ContainsKey(node.name))
                {
                    continue; // existing entries are never replaced
                }
                if (!stagedNames.Add(node.name))
                {
                    continue; // a name repeated inside this pack: the first one stays (as shipped), no copy is made for the others
                }

                byte[] data = new byte[node.dataSize];
                global::System.Array.Copy(bytes, (int)(dataStart + node.offsetInBytes), data, 0, node.dataSize);
                staged.Add(new global::System.Collections.Generic.KeyValuePair<string, byte[]>(node.name, data));
            }

            for (int i = 0; i < staged.Count; i++)
            {
                if (_memoryLookupFromAssetPath.ContainsKey(staged[i].Key))
                {
                    continue; // a name repeated inside this pack: the first one stays (as shipped)
                }

                global::UnityEngine.Debug.Log(global::PcPlatform.PcGameText.Lit(416) + staged[i].Key);
                _memoryLookupFromAssetPath.Add(staged[i].Key, staged[i].Value);
            }

            return true;
        }
    }
}
