// MANUAL (edit layer, ours - platform: BinaryFormatter is gone from .NET 9 / Unity 7): INL1.PacketWriter.WriteObject writes the
// object with our NRBF writer (PcPlatform.PcNrbf). Two wraps: the formatter's construction yields null, and the method's only
// Serialize call (non-virtual on that receiver, taken as the hook's first argument) writes with PcNrbf.
namespace INL1 {
internal static class patch_PacketNrbf_m155
{
#pragma warning disable SYSLIB0011
	public static global::System.Runtime.Serialization.Formatters.Binary.BinaryFormatter NoFormatter__m155() { return null; }

	public static void Serialize__m155(global::System.Runtime.Serialization.Formatters.Binary.BinaryFormatter formatter, global::System.IO.Stream stream, object graph)
	{
		global::PcPlatform.PcNrbf.Serialize(stream, graph);
	}
#pragma warning restore SYSLIB0011
}
}
