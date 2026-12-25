// Owned Unity 7000.0.0a23 parameter-blob reader/writer. NOT game or vendor code.
// Layout verified against authored native shader variants; packed resource binding words are retained explicitly.
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace Lustre.Shaders
{
    public sealed class ParameterVariable
    {
        public string Name = "";
        public uint Shape, ArraySize, Offset;
        public uint Type => Shape >> 16;
        public uint Dimension => Shape & 65535;
    }
    public sealed class ParameterStruct
    {
        public string Name = "";
        public uint Offset, ArraySize, ByteSize;
        public List<ParameterVariable> Vectors = new List<ParameterVariable>(), Matrices = new List<ParameterVariable>();
    }
    public sealed class ParameterBuffer
    {
        public string Name = "";
        public uint ByteSize;
        public List<ParameterVariable> Vectors = new List<ParameterVariable>(), Matrices = new List<ParameterVariable>();
        public List<ParameterStruct> Structs = new List<ParameterStruct>();
    }
    public sealed class ResourceBinding { public uint Encoded, Slot, Extra; }
    public sealed class ParameterTexture
    {
        public string Name = "";
        public ResourceBinding Binding = new ResourceBinding(), SamplerBinding = new ResourceBinding();
        public uint Flags;
        public uint Dimension => Flags >> 1;
        public bool Multisampled => (Flags & 1) != 0;
    }
    public sealed class ParameterUav
    {
        public string Name = "";
        public ResourceBinding Binding = new ResourceBinding(), OriginalBinding = new ResourceBinding();
    }
    public sealed class ParameterConstantBinding { public string Name = ""; public ResourceBinding Binding = new ResourceBinding(); }
    public sealed class ParameterStorageBinding
    {
        public string Name = "";
        public ResourceBinding Binding = new ResourceBinding();
        public uint ArraySize;
    }
    public sealed class ParameterSampler { public ResourceBinding Binding = new ResourceBinding(); public uint State; }
    public sealed class Unity7Parameters
    {
        public const uint FormatVersion = 202609280;
        public List<ParameterBuffer> ConstantBuffers = new List<ParameterBuffer>();
        public List<ParameterTexture> Textures = new List<ParameterTexture>();
        public List<ParameterUav> Uavs = new List<ParameterUav>();
        public List<ParameterConstantBinding> ConstantBindings = new List<ParameterConstantBinding>();
        public List<ParameterStorageBinding> StorageBindings = new List<ParameterStorageBinding>();
        public List<ParameterSampler> Samplers = new List<ParameterSampler>();
        static readonly Encoding Utf8 = new UTF8Encoding(false, true);
        const int MaximumBytes = 64 * 1024 * 1024;
        static void Need(bool condition, string message) { if (!condition) throw new InvalidDataException(message); }

        sealed class Input
        {
            readonly byte[] data;
            public int Position;
            public int Remaining => data.Length - Position;
            public Input(byte[] input) { data = input; }
            public uint Word()
            {
                Need(Remaining >= 4, "Truncated parameter word");
                uint value = (uint)(data[Position] | data[Position + 1] << 8 | data[Position + 2] << 16 | data[Position + 3] << 24);
                Position += 4; return value;
            }
            public string Text()
            {
                uint length = Word(); Need(length <= 1024 * 1024 && length <= Remaining, "Invalid parameter string length");
                string value;
                try { value = Utf8.GetString(data, Position, (int)length); }
                catch (DecoderFallbackException error) { throw new InvalidDataException("Invalid parameter UTF-8", error); }
                Position += (int)length;
                while ((Position & 3) != 0) { Need(Remaining > 0 && data[Position++] == 0, "Invalid parameter string padding"); }
                return value;
            }
            public List<T> Array<T>(Func<T> read)
            {
                uint count = Word(); Need(count <= 100000 && count <= Remaining / 4, "Invalid parameter array count");
                var values = new List<T>((int)count);
                for (uint i = 0; i < count; i++) values.Add(read());
                return values;
            }
            public ParameterVariable Variable() => new ParameterVariable { Name = Text(), Shape = Word(), ArraySize = Word(), Offset = Word() };
            public ResourceBinding Binding() => new ResourceBinding { Encoded = Word(), Slot = Word(), Extra = Word() };
            public ParameterStruct Struct() => new ParameterStruct { Name = Text(), Offset = Word(), ArraySize = Word(), ByteSize = Word(),
                Vectors = Array(Variable), Matrices = Array(Variable) };
            public ParameterBuffer Buffer() => new ParameterBuffer { Name = Text(), ByteSize = Word(), Vectors = Array(Variable),
                Matrices = Array(Variable), Structs = Array(Struct) };
        }
        sealed class Output
        {
            public readonly MemoryStream Data = new MemoryStream();
            public void Word(uint value)
            {
                Data.WriteByte((byte)value); Data.WriteByte((byte)(value >> 8)); Data.WriteByte((byte)(value >> 16)); Data.WriteByte((byte)(value >> 24));
                Need(Data.Length <= MaximumBytes, "Parameter output exceeds size bound");
            }
            public void Text(string value)
            {
                Need(value != null, "Null parameter name"); byte[] bytes = Utf8.GetBytes(value);
                Need(bytes.Length <= 1024 * 1024, "Parameter name exceeds size bound");
                Word((uint)bytes.Length); Data.Write(bytes, 0, bytes.Length);
                while ((Data.Position & 3) != 0) Data.WriteByte(0);
                Need(Data.Length <= MaximumBytes, "Parameter output exceeds size bound");
            }
            public void Array<T>(List<T> values, Action<T> write)
            {
                Need(values != null && values.Count <= 100000, "Invalid parameter array"); Word((uint)values.Count);
                foreach (T value in values) write(value);
            }
            public void Variable(ParameterVariable value) { Text(value.Name); Word(value.Shape); Word(value.ArraySize); Word(value.Offset); }
            public void Binding(ResourceBinding value) { Word(value.Encoded); Word(value.Slot); Word(value.Extra); }
            public void Struct(ParameterStruct value)
            {
                Text(value.Name); Word(value.Offset); Word(value.ArraySize); Word(value.ByteSize); Array(value.Vectors, Variable); Array(value.Matrices, Variable);
            }
            public void Buffer(ParameterBuffer value)
            {
                Text(value.Name); Word(value.ByteSize); Array(value.Vectors, Variable); Array(value.Matrices, Variable); Array(value.Structs, Struct);
            }
        }
        public static Unity7Parameters Read(byte[] bytes)
        {
            Need(bytes != null && bytes.Length >= 32 && bytes.Length <= MaximumBytes && (bytes.Length & 3) == 0, "Invalid parameter blob size");
            var input = new Input(bytes);
            Need(input.Word() == FormatVersion && input.Word() == 0, "Unsupported parameter blob version/type");
            var result = new Unity7Parameters();
            result.ConstantBuffers = input.Array(input.Buffer);
            result.Textures = input.Array(() => new ParameterTexture { Name = input.Text(), Binding = input.Binding(),
                SamplerBinding = input.Binding(), Flags = input.Word() });
            result.Uavs = input.Array(() => new ParameterUav { Name = input.Text(), Binding = input.Binding(), OriginalBinding = input.Binding() });
            result.ConstantBindings = input.Array(() => new ParameterConstantBinding { Name = input.Text(), Binding = input.Binding() });
            result.StorageBindings = input.Array(() => new ParameterStorageBinding { Name = input.Text(), Binding = input.Binding(), ArraySize = input.Word() });
            result.Samplers = input.Array(() => new ParameterSampler { Binding = input.Binding(), State = input.Word() });
            Need(input.Remaining == 0, "Unparsed parameter blob tail");
            return result;
        }
        public byte[] Write()
        {
            var output = new Output(); output.Word(FormatVersion); output.Word(0);
            output.Array(ConstantBuffers, output.Buffer);
            output.Array(Textures, value => { output.Text(value.Name); output.Binding(value.Binding); output.Binding(value.SamplerBinding); output.Word(value.Flags); });
            output.Array(Uavs, value => { output.Text(value.Name); output.Binding(value.Binding); output.Binding(value.OriginalBinding); });
            output.Array(ConstantBindings, value => { output.Text(value.Name); output.Binding(value.Binding); });
            output.Array(StorageBindings, value => { output.Text(value.Name); output.Binding(value.Binding); output.Word(value.ArraySize); });
            output.Array(Samplers, value => { output.Binding(value.Binding); output.Word(value.State); });
            return output.Data.ToArray();
        }
    }
}
