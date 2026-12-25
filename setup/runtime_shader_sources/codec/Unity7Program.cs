// Owned Unity 7000.0.0a23 Vulkan program envelope. NOT game or vendor code.
// Stage metadata, control words and native cache keys are kept as read.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace Lustre.Shaders
{
    public sealed class VulkanStage
    {
        public byte[] CacheKey = new byte[16];
        public byte[] Code = Array.Empty<byte>();
    }
    public sealed class VertexChannel
    {
        public uint Source, Target;
        public uint GenericLocation => Target >= 13 ? Target - 13 : uint.MaxValue;
    }
    public sealed class Unity7Program
    {
        public uint[] Statistics = new uint[4];
        public List<string> Keywords = new List<string>();
        public uint FlagsWithVersion = 0x02000060;
        public uint[] StageMetadata = new uint[6];
        public uint Control = 1;
        public VulkanStage[] Stages = Enumerable.Range(0, 6).Select(_ => new VulkanStage()).ToArray();
        public List<int> StageOrder = new List<int>();
        public uint SourceMap;
        public List<VertexChannel> Channels = new List<VertexChannel>();
        const int HeaderBytes = 176, MaximumBytes = 64 * 1024 * 1024;
        static readonly Encoding Utf8 = new UTF8Encoding(false, true);
        static void Need(bool value, string message) { if (!value) throw new InvalidDataException(message); }
        sealed class Input
        {
            public readonly byte[] Data;
            public int Position;
            public int Remaining => Data.Length - Position;
            public Input(byte[] data) { Data = data; }
            public uint Word()
            {
                Need(Remaining >= 4, "Truncated Vulkan program word");
                uint value = (uint)(Data[Position] | Data[Position + 1] << 8 | Data[Position + 2] << 16 | Data[Position + 3] << 24);
                Position += 4; return value;
            }
            public byte[] Bytes(int count)
            {
                Need(count >= 0 && count <= Remaining, "Truncated Vulkan program bytes");
                var result = new byte[count]; Array.Copy(Data, Position, result, 0, count); Position += count; return result;
            }
            public void Align() { while ((Position & 3) != 0) { Need(Remaining > 0 && Data[Position++] == 0, "Invalid Vulkan program padding"); } }
            public string Text()
            {
                uint count = Word(); Need(count <= 1024 * 1024 && count <= Remaining, "Invalid Vulkan keyword size");
                string value;
                try { value = Utf8.GetString(Bytes((int)count)); }
                catch (DecoderFallbackException error) { throw new InvalidDataException("Invalid Vulkan keyword UTF-8", error); }
                Align(); return value;
            }
        }
        sealed class Output
        {
            public readonly MemoryStream Data = new MemoryStream();
            public void Word(uint value)
            {
                Data.WriteByte((byte)value); Data.WriteByte((byte)(value >> 8)); Data.WriteByte((byte)(value >> 16)); Data.WriteByte((byte)(value >> 24));
            }
            public void Bytes(byte[] value) { Data.Write(value, 0, value.Length); Need(Data.Length <= MaximumBytes, "Vulkan program output too large"); }
            public void Align() { while ((Data.Position & 3) != 0) Data.WriteByte(0); }
            public void Text(string value)
            {
                Need(value != null, "Null Vulkan keyword"); byte[] raw = Utf8.GetBytes(value);
                Need(raw.Length <= 1024 * 1024, "Vulkan keyword too large"); Word((uint)raw.Length); Bytes(raw); Align();
            }
        }
        public static Unity7Program Read(byte[] bytes)
        {
            Need(bytes != null && bytes.Length >= 32 + HeaderBytes + 8 && bytes.Length <= MaximumBytes && (bytes.Length & 3) == 0, "Invalid Vulkan program size");
            var input = new Input(bytes);
            Need(input.Word() == Unity7Parameters.FormatVersion && input.Word() == 25, "Unsupported Vulkan program version/type");
            var result = new Unity7Program();
            for (int i = 0; i < 4; i++) result.Statistics[i] = input.Word();
            uint keywordCount = input.Word(); Need(keywordCount <= 100000 && keywordCount <= input.Remaining / 4, "Invalid Vulkan keyword count");
            for (uint i = 0; i < keywordCount; i++) result.Keywords.Add(input.Text());
            uint codeLength = input.Word(); Need(codeLength >= HeaderBytes && codeLength <= input.Remaining, "Invalid Vulkan code length");
            byte[] code = input.Bytes((int)codeLength); input.Align(); var header = new Input(code);
            result.FlagsWithVersion = header.Word(); Need(result.FlagsWithVersion >> 24 == 2, "Unsupported Vulkan code header version");
            var ranges = new List<(uint Offset, uint Size, int Slot)>();
            for (int slot = 0; slot < 6; slot++)
            {
                uint offset = header.Word(), size = header.Word();
                if (size == 0) { Need(offset == 0, "Empty Vulkan stage has a nonzero offset"); continue; }
                Need(offset >= HeaderBytes && offset <= codeLength && size <= codeLength - offset, "Vulkan stage outside code payload");
                ranges.Add((offset, size, slot));
            }
            for (int i = 0; i < 6; i++) result.StageMetadata[i] = header.Word();
            result.Control = header.Word();
            for (int i = 0; i < 6; i++) result.Stages[i].CacheKey = header.Bytes(16);
            Need(header.Position == HeaderBytes && ranges.Count > 0, "Invalid Vulkan stage header");
            uint next = HeaderBytes;
            foreach (var range in ranges.OrderBy(r => r.Offset))
            {
                Need(range.Offset == next && range.Size >= 24, "Overlapping, gapped or truncated Vulkan stages");
                var stage = new Input(code) { Position = (int)range.Offset };
                Need(stage.Word() == 0x534d4f4c, "Vulkan stage is not SMOL-V");
                stage.Position = (int)range.Offset; result.Stages[range.Slot].Code = stage.Bytes((int)range.Size);
                result.StageOrder.Add(range.Slot); next += range.Size;
            }
            Need(next == codeLength, "Unparsed Vulkan code tail");
            result.SourceMap = input.Word(); uint count = input.Word();
            Need(count <= 32 && count <= input.Remaining / 8, "Invalid Vulkan vertex channel count");
            for (uint i = 0; i < count; i++) result.Channels.Add(new VertexChannel { Source = input.Word(), Target = input.Word() });
            Need(input.Remaining == 0, "Unparsed Vulkan program tail");
            return result;
        }
        public byte[] Write()
        {
            Need(Statistics != null && Statistics.Length == 4 && Keywords != null && Keywords.Count <= 100000, "Invalid Vulkan program prefix");
            Need(Stages != null && Stages.Length == 6 && StageMetadata != null && StageMetadata.Length == 6 && FlagsWithVersion >> 24 == 2,
                "Invalid Vulkan header model");
            Need(Channels != null && Channels.Count <= 32 && StageOrder != null && StageOrder.Count > 0 && StageOrder.Count <= 6 && StageOrder.Distinct().Count() == StageOrder.Count,
                "Invalid Vulkan stage/channel model");
            var offsets = new uint[6]; uint length = HeaderBytes;
            foreach (int slot in StageOrder)
            {
                Need(slot >= 0 && slot < 6 && Stages[slot] != null && Stages[slot].Code != null && Stages[slot].Code.Length >= 24, "Invalid Vulkan stage model");
                Need((long)length + Stages[slot].Code.Length <= MaximumBytes, "Vulkan code output too large");
                var stage = new Input(Stages[slot].Code); Need(stage.Word() == 0x534d4f4c, "Vulkan stage model is not SMOL-V");
                offsets[slot] = length; length += (uint)Stages[slot].Code.Length;
            }
            var code = new Output(); code.Word(FlagsWithVersion);
            for (int i = 0; i < 6; i++)
            {
                Need(Stages[i] != null && Stages[i].CacheKey != null && Stages[i].CacheKey.Length == 16 && Stages[i].Code != null,
                    "Invalid Vulkan stage cache key");
                Need((Stages[i].Code.Length > 0) == StageOrder.Contains(i), "Vulkan stage omitted from payload order");
                code.Word(offsets[i]); code.Word((uint)Stages[i].Code.Length);
            }
            foreach (uint value in StageMetadata) code.Word(value); code.Word(Control);
            foreach (var stage in Stages) code.Bytes(stage.CacheKey);
            foreach (int slot in StageOrder) code.Bytes(Stages[slot].Code);
            Need(code.Data.Length == length, "Vulkan code size mismatch");
            var output = new Output(); output.Word(Unity7Parameters.FormatVersion); output.Word(25);
            foreach (uint value in Statistics) output.Word(value); output.Word((uint)Keywords.Count);
            foreach (string word in Keywords) output.Text(word);
            output.Word(length); output.Bytes(code.Data.ToArray()); output.Align(); output.Word(SourceMap); output.Word((uint)Channels.Count);
            foreach (var channel in Channels) { output.Word(channel.Source); output.Word(channel.Target); }
            return output.Data.ToArray();
        }
    }
}
