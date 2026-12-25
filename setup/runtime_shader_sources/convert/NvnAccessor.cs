// Lustre in-player shader converter: answers the translator's GPU-state questions from the program's own Unity metadata
// (no GPU, no device state). Owned code.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using Ryujinx.Common.Memory;
using Ryujinx.Graphics.Shader;

namespace Lustre.ShaderConvert
{
    sealed class NvnAccessor : IGpuAccessor
    {
        readonly SwitchProgram program;
        readonly List<string> log = new List<string>();
        int nextTexture, nextStorage;
        public IReadOnlyList<string> Messages => log;

        public NvnAccessor(SwitchProgram program)
        {
            if ((program.Code.Length & 7) != 0) throw new InvalidDataException("NVN code is not 8-byte aligned");
            this.program = program;
        }

        static readonly GpuGraphicsState State = MakeState();

        static GpuGraphicsState MakeState()
        {
            var attributes = new Array32<AttributeType>();
            for (int i = 0; i < 32; i++) attributes[i] = AttributeType.Float;
            var outputs = new Array8<AttributeType>();
            for (int i = 0; i < 8; i++) outputs[i] = AttributeType.Float;
            // Unity draws without a fixed-function alpha test (alpha clipping is in the program), base instance 0, depth 0..1,
            // and with the viewport transform on: the translated programs keep the game's own clip-space output.
            return new GpuGraphicsState(false, InputTopology.Triangles, false, TessPatchType.Triangles, TessSpacing.EqualSpacing,
                false, false, false, false, false, 1f, AlphaTestOp.Always, 0f, attributes, false, outputs, false, false, true, false);
        }

        // ---- code and constants
        public ReadOnlySpan<ulong> GetCode(ulong address, int minimumSize)
        {
            if (address > (ulong)program.Code.Length || (address & 7) != 0) throw new InvalidDataException("NVN code address " + address);
            return MemoryMarshal.Cast<byte, ulong>(new ReadOnlySpan<byte>(program.Code, (int)address, program.Code.Length - (int)address));
        }

        public uint ConstantBuffer1Read(int offset)
        {
            if (offset < 0 || (offset & 3) != 0 || offset > program.C1.Length - 4) throw new InvalidDataException("c1 read outside its range: " + offset);
            return BitConverter.ToUInt32(program.C1, offset);
        }

        public bool TryReadKnownConstantBuffer(int slot, int offset, out uint value)
        {
            value = 0;
            if (slot != 1) return false;
            value = ConstantBuffer1Read(offset);
            return true;
        }

        // ---- bindings: placeholders here; GlslLayout rewrites every declaration to Unity's sets and bindings afterwards
        public SetBindingPair CreateConstantBufferBinding(int index) => new SetBindingPair(1, index);
        public SetBindingPair CreateTextureBinding(int count, bool isBuffer)
        {
            if (count != 1 || isBuffer) throw new NotSupportedException("texture arrays / buffer textures");
            return new SetBindingPair(2, nextTexture++);
        }
        public SetBindingPair CreateStorageBufferBinding(int index) => new SetBindingPair(3, nextStorage++);
        public SetBindingPair CreateImageBinding(int count, bool isBuffer) => throw new NotSupportedException("image (UAV) resources");
        public int CreateExtraSet() => -1;

        // ---- textures: NVN's combined handles in c2: texture word 0x5a + 2 * m_Index, sampler word 0x15a + 2 * m_SamplerIndex
        public TextureSlot ResolveTexture(int handle, int cbufSlot)
        {
            var (textureWord, _, _) = TextureHandle.UnpackOffsets(handle);
            var (textureCb, _) = TextureHandle.UnpackSlots(cbufSlot, 2);
            if (textureCb != 2) throw new NotSupportedException("texture handle outside c2: " + cbufSlot);
            var t = program.Textures.FirstOrDefault(x => x.HandleBase + 2 * x.Index == textureWord);
            return t ?? throw new InvalidDataException("undeclared texture word " + textureWord);
        }

        public SamplerType QuerySamplerType(int handle, int cbufSlot = -1)
        {
            var t = ResolveTexture(handle, cbufSlot);
            SamplerType type;
            switch (t.Dim)
            {
                case 2: type = SamplerType.Texture2D; break;
                case 3: type = SamplerType.Texture3D; break;
                case 4: type = SamplerType.TextureCube; break;
                case 5: type = SamplerType.Texture2D | SamplerType.Array; break;
                default: throw new NotSupportedException("texture dimension " + t.Dim);
            }
            // a texture query (textureSamples) takes its type from here alone: it needs the multisample sampler type
            return t.Multisampled ? type | SamplerType.Multisample : type;
        }
        public bool QueryTextureCoordNormalized(int handle, int cbufSlot = -1) => true;
        public TextureFormat QueryTextureFormat(int handle, int cbufSlot = -1) => TextureFormat.Unknown;
        public void RegisterTexture(int handle, int cbufSlot) => ResolveTexture(handle, cbufSlot);
        public int QueryTextureArrayLengthFromBuffer(int slot) => throw new NotSupportedException("bindless texture arrays");
        public int QueryTextureArrayLengthFromPool() => throw new NotSupportedException("bindless texture arrays");
        public int QuerySamplerArrayLengthFromPool() => throw new NotSupportedException("bindless sampler arrays");

        // ---- fixed state and host features (a conservative Vulkan 1.1 desktop host)
        public GpuGraphicsState QueryGraphicsState() => State;
        public uint QueryConstantBufferUse() => 0;
        public bool QueryHasConstantBufferDrawParameters() => false;
        public bool QueryHasUnalignedStorageBuffer() => false;
        public int QueryHostGatherBiasPrecision() => 0;
        public bool QueryHostReducedPrecision() => false;
        public bool QueryHostHasFrontFacingBug() => false;
        public bool QueryHostHasVectorIndexingBug() => false;
        public int QueryHostStorageBufferOffsetAlignment() => 16;
        public int QueryHostSubgroupSize() => 32;
        public bool QueryHostSupportsBgraFormat() => true;
        public bool QueryHostSupportsFragmentShaderInterlock() => false;
        public bool QueryHostSupportsFragmentShaderOrderingIntel() => false;
        public bool QueryHostSupportsGeometryShader() => true;
        public bool QueryHostSupportsGeometryShaderPassthrough() => false;
        public bool QueryHostSupportsImageLoadFormatted() => true;
        public bool QueryHostSupportsLayerVertexTessellation() => true;
        public bool QueryHostSupportsNonConstantTextureOffset() => true;
        public bool QueryHostSupportsScaledVertexFormats() => true;
        public bool QueryHostSupportsSeparateSampler() => false;
        public bool QueryHostSupportsShaderBallot() => false;
        public bool QueryHostSupportsShaderBarrierDivergence() => false;
        public bool QueryHostSupportsShaderFloat64() => false;
        public bool QueryHostSupportsShaderNonUniformIndexing() => false;
        public bool QueryHostSupportsSnormBufferTextureFormat() => true;
        public bool QueryHostSupportsTextureGatherOffsets() => true;
        public bool QueryHostSupportsTextureShadowLod() => true;
        public bool QueryHostSupportsTransformFeedback() => true;
        public bool QueryHostSupportsViewportIndexVertexTessellation() => true;
        public bool QueryHostSupportsViewportMask() => true;
        public bool QueryHostSupportsDepthClipControl() => true;
        public bool QueryTransformFeedbackEnabled() => false;
        public int QueryComputeLocalSizeX() => throw new NotSupportedException("compute");
        public int QueryComputeLocalSizeY() => throw new NotSupportedException("compute");
        public int QueryComputeLocalSizeZ() => throw new NotSupportedException("compute");
        public int QueryComputeLocalMemorySize() => throw new NotSupportedException("compute");
        public int QueryComputeSharedMemorySize() => throw new NotSupportedException("compute");
        public ReadOnlySpan<byte> QueryTransformFeedbackVaryingLocations(int bufferIndex) => throw new NotSupportedException("transform feedback");
        public int QueryTransformFeedbackStride(int bufferIndex) => throw new NotSupportedException("transform feedback");
        public void Log(string message) { lock (log) log.Add(message); }
    }
}
