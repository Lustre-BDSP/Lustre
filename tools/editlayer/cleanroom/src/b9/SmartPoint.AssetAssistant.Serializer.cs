// Clean-room implementation of Serializer.ToBase64String(object), written only from
// the clean-room batch 9 spec and
// its interface.
// OURS: the bytes come from StreamExtensions.SerializeBinaryFormatter (PcPlatform.PcNrbf on our
// runtime, BinaryFormatter with Simple assembly format where it exists); no BinaryFormatter is created here.

namespace SmartPoint.AssetAssistant
{
    public partial class Serializer
    {
        /// <summary>Serialises the object graph as MS-NRBF and returns the stream's WHOLE buffer as Base64 (trailing spare zeros kept).</summary>
        public static string ToBase64String(object content)
        {
            using (global::System.IO.MemoryStream stream = new global::System.IO.MemoryStream())
            {
                global::SmartPoint.AssetAssistant.StreamExtensions.SerializeBinaryFormatter(stream, content);

                // Shipped: GetBuffer (whole buffer incl. unused capacity), not ToArray.
                return global::System.Convert.ToBase64String(stream.GetBuffer());
            }
        }
    }
}
