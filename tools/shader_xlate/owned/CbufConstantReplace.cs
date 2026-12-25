// shader_probe addition: replace reads of constant buffers whose contents are known at translation time (NVN c1 = the
// program's literal pool, embedded in the NVN code section) by constants, before the optimizer folds them.
using Ryujinx.Graphics.Shader.IntermediateRepresentation;
using Ryujinx.Graphics.Shader.Translation.Optimizations;
using static Ryujinx.Graphics.Shader.IntermediateRepresentation.OperandHelper;

namespace Ryujinx.Graphics.Shader.Translation.Transforms
{
    static class CbufConstantReplace
    {
        public static void RunPass(BasicBlock[] blocks, IGpuAccessor gpuAccessor)
        {
            foreach (BasicBlock block in blocks)
            {
                for (var node = block.Operations.First; node != null; node = node.Next)
                {
                    if (node.Value is not Operation operation)
                    {
                        continue;
                    }

                    for (int i = 0; i < operation.SourcesCount; i++)
                    {
                        Operand src = operation.GetSource(i);

                        if (src.Type == OperandType.ConstantBuffer &&
                            gpuAccessor.TryReadKnownConstantBuffer(src.GetCbufSlot(), src.GetCbufOffset() * 4, out uint value))
                        {
                            operation.SetSource(i, Const((int)value));
                        }
                    }
                }
            }
        }
    }
}
