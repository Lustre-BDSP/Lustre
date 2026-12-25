// Clean-room implementation (batch 10, c3) of INL1.IlcaNetServerDelivery.FileCountNameArrayGet, written only from
// the clean-room batch 10 spec and its interface file.

namespace INL1
{
    public partial class IlcaNetServerDelivery : global::INL1.IlcaNetServer
    {
        // Lists one delivery-cache directory: file count (>= 0) or a negative error code.
        public static int FileCountNameArrayGet(uint directoryNum, byte[] fileNameArray)
        {
            if (!isMount)
            {
                return -10;
            }
#if !SWITCH
            // Ours: a null array is the invalid-buffer error, not an exception.
            if (fileNameArray == null || fileNameArray.Length != MaxFileNameArraySize)
#else
            // A null array throws here, after the mount check (shipped).
            if (fileNameArray.Length != MaxFileNameArraySize)
#endif
            {
                return -1;
            }

            int count = global::INL1.IlcaNetNative.BCATFileCountListGet(directoryNum, fileNameArray);
            if (count >= 0)
            {
                return count;
            }
            if (count == -5 || count == -4 || count == -3)
            {
                return count;
            }
            // -2, -1 and anything below -5.
            return -2;
        }
    }
}
