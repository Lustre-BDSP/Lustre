// LUSTRE: the game's texts of this clean-room file are read from the user's own metadata at run time
// (global::PcPlatform.PcGameText.Lit(<string literal index>), tools/editlayer/gametext) - otherwise as written.
// Clean-room implementation (batch 10, c2) from specs/Dpr.NetworkUtils.ANetData`1.*.spec.md only.
// Holds the `data` field declaration with its initialiser (spec: the initialiser runs before the base constructor);
// the generated part must drop its own `public T data;` declaration.
namespace Dpr.NetworkUtils
{
    public abstract partial class ANetData<T> : global::Dpr.NetworkUtils.INetData where T : struct
    {
        public T data = global::System.Activator.CreateInstance<T>();

        public ANetData()
        {
            CreateDataBuffer();
        }

        private void CreateDataBuffer()
        {
            if (dataBuffer != null)
            {
                return;
            }
            dataSize = global::System.Runtime.InteropServices.Marshal.SizeOf<T>(data);
            dataBuffer = new byte[dataSize];
            global::Dpr.NetworkUtils.NetworkHelper.EmitNetworkLog(string.Format(global::PcPlatform.PcGameText.Lit(3), this, dataSize));
        }

        protected byte[] ConvertStructToBytes()
        {
            byte[] bytes = new byte[dataSize];
            global::System.IntPtr ptr = global::System.Runtime.InteropServices.Marshal.AllocHGlobal(dataSize);
            // Shipped: no try/finally, the block leaks if marshalling throws.
            global::System.Runtime.InteropServices.Marshal.StructureToPtr<T>(data, ptr, true);
            global::System.Runtime.InteropServices.Marshal.Copy(ptr, bytes, 0, dataSize);
            global::System.Runtime.InteropServices.Marshal.FreeHGlobal(ptr);
            return bytes;
        }

        protected virtual void ReadRecieveData(global::INL1.PacketReader pr)
        {
            data = ConvertBytesToStruct(pr);
        }

        protected T ConvertBytesToStruct(global::INL1.PacketReader pr)
        {
            CreateDataBuffer();
            pr.ReadBytes(ref dataBuffer);
            global::System.IntPtr ptr = global::System.Runtime.InteropServices.Marshal.AllocHGlobal(dataSize);
            // Shipped: a buffer shorter than dataSize leaves the tail of the block uninitialised; no try/finally.
            global::System.Runtime.InteropServices.Marshal.Copy(dataBuffer, 0, ptr, global::System.Math.Min(dataBuffer.Length, dataSize));
            object obj = global::System.Runtime.InteropServices.Marshal.PtrToStructure(ptr, typeof(T));
            global::System.Runtime.InteropServices.Marshal.FreeHGlobal(ptr);
            return (T)obj;
        }
    }
}
