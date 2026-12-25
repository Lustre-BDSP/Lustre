// MANUAL (edit layer, ours - platform: BinaryFormatter is gone from .NET 9 / Unity 7): INL1.PacketReader.ReadObjectOut reads the
// object with our NRBF reader (PcPlatform.PcNrbf). Two wraps: the formatter's construction yields null (its constructor is what
// the platform no longer supports), and the method's only Deserialize call (non-virtual on that null receiver: no null check is
// made, the hook takes it as an argument) reads with PcNrbf.
namespace INL1 {
internal static class patch_PacketNrbf_m154
{
#pragma warning disable SYSLIB0011
	public static global::System.Runtime.Serialization.Formatters.Binary.BinaryFormatter NoFormatter__m154() { return null; }

	public static object Deserialize__m154(global::System.Runtime.Serialization.Formatters.Binary.BinaryFormatter formatter, global::System.IO.Stream stream)
	{
		return global::PcPlatform.PcNrbf.Deserialize(stream);
	}
#pragma warning restore SYSLIB0011
}
}
