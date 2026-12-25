// Clean-room implementation of Dpr.NX.SaveSystem.ReadSideFile(string), written only from
// the clean-room fast 3 spec and its interface.
// OUR member (Nuzlocke / species-limit Pokedex side files); compiled only outside the Switch build.

namespace Dpr.NX
{
    public partial class SaveSystem
    {
#if !SWITCH
        /// <summary>
        /// Reads a whole side file next to a save through nn.fs; null when missing, unopenable, empty, over 16 MiB or unreadable.
        /// Does not mount anything (the caller has mounted the save data).
        /// </summary>
        private static byte[] ReadSideFile(string path)
        {
            global::nn.fs.EntryType entryType = default(global::nn.fs.EntryType);
            if (!global::nn.fs.FileSystem.GetEntryType(ref entryType, path).IsSuccess())
            {
                // Ours: a replacement that stopped half-way (WriteSideFile) left the previous, complete file as "<path>.old"
                if (path.EndsWith(".old", System.StringComparison.Ordinal) ||
                    !global::nn.fs.FileSystem.GetEntryType(ref entryType, path + ".old").IsSuccess())
                {
                    return null; // typically: no such file. The entry kind is not examined.
                }
                path += ".old";
            }

            global::nn.fs.FileHandle handle = default(global::nn.fs.FileHandle);
            if (!global::nn.fs.File.Open(ref handle, path, global::nn.fs.OpenFileMode.Read).IsSuccess())
            {
                return null;
            }

            try
            {
                long size = 0;
                if (!global::nn.fs.File.GetSize(ref size, handle).IsSuccess() || size < 1 || size > 16777216L)
                {
                    return null; // failed size query, empty file, or over 16 MiB (limit included as allowed)
                }

                byte[] data = new byte[size];
                if (!global::nn.fs.File.Read(handle, 0L, data, size).IsSuccess())
                {
                    return null;
                }

                return data;
            }
            finally
            {
                // Closed on every path after a successful open.
                global::nn.fs.File.Close(handle);
            }
        }
#endif
    }
}
