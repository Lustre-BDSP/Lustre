// The Metal text and parameters after MetalPrograms' last steps, on an authored program: no game input, no Mac.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Lustre.ShaderConvert;
using Lustre.Shaders;

namespace Lustre.ShaderCompiler { public enum GlslStage { Vertex = 0, Fragment = 1 } }
namespace Lustre.ShaderConvert
{
    public sealed class BuiltProgram { public string[] Keywords; public byte[] Program, Parameters, FragmentProgram, FragmentParameters; }
    static class ProgramBuilder { internal static string StageName(int stage) => stage == 0 ? "vertex" : "fragment"; }
}

static class MetalProgramsChecks
{
    const string Vertex = "struct _vp_c4\n{\n    float4 data[3];\n};\n\nvoid main_nvn(constant _vp_c4& vp_c4)\n{\n    float a = float(((constant int4*)vp_c4.data)[1].w);\n" +
        "    float b = vp_c4.data[1].x * vp_c4.data[2].w;\n    float3 c = vp_c4.data[1].xyz;\n}\n\n" +
        "vertex xlatMtlMain_out xlatMtlMain(xlatMtlMain_in in [[stage_in]], constant _vp_c4& vp_c4 [[buffer(0)]])\n{\n    return out;\n}\n";
    static ParameterVariable V(string name, uint dimension, uint offset, uint type = 0) => new ParameterVariable { Name = name, Shape = type << 16 | dimension, Offset = offset };
    static Unity7Parameters Settings(uint size, params ParameterVariable[] vectors)
    {
        var p = new Unity7Parameters();
        p.ConstantBuffers.Add(new ParameterBuffer { Name = "Globals", ByteSize = size, Vectors = vectors.ToList() });
        p.ConstantBindings.Add(new ParameterConstantBinding { Name = "Globals", Binding = new ResourceBinding { Encoded = 0x10100, Slot = 0 } });
        return p;
    }
    static void Is<T>(T have, T want, string what) { if (!Equals(have, want)) throw new Exception(what + ": " + have + ", not " + want); }
    static uint At(Unity7Parameters p, string name) => p.ConstantBuffers[0].Vectors.Single(v => v.Name == name).Offset;

    static int Main()
    {
        // two vectors of three, each with a setting in its last four bytes: both settings move to the end, their reads with them
        var p = Settings(48, V("_Time", 4, 0), V("_Wind", 3, 16), V("_Pick", 1, 28, 1), V("_Swing", 3, 32), V("_Speed", 1, 44));
        var before = p.ConstantBuffers[0];
        string t = MetalPrograms.RoomForVectors(Vertex, p);
        Is(p.ConstantBuffers[0].ByteSize, 56u, "size");
        Is(At(p, "_Wind"), 16u, "_Wind"); Is(At(p, "_Pick"), 48u, "_Pick"); Is(At(p, "_Speed"), 52u, "_Speed");
        Is(t.Contains("float4 data[4];"), true, "room in the program");
        Is(t.Contains("((constant int4*)vp_c4.data)[3].x"), true, "the whole number's read");
        Is(t.Contains("vp_c4.data[1].x * vp_c4.data[3].y"), true, "the other reads");
        Is(t.Contains("vp_c4.data[1].xyz"), true, "the vector's read");
        Is(before.Vectors.Single(v => v.Name == "_Pick").Offset, 28u, "the Vulkan layout, which stays");
        foreach (var three in p.ConstantBuffers[0].Vectors.Where(v => v.Dimension == 3))
            foreach (var o in p.ConstantBuffers[0].Vectors.Where(v => v != three))
                Is(o.Offset + 4 * o.Dimension <= three.Offset || o.Offset >= three.Offset + 16, true, three.Name + " clear of " + o.Name);

        // nothing behind the vector: nothing changes, but the buffer always holds its 16 bytes
        p = Settings(48, V("_Wind", 3, 16), V("_Speed", 1, 44));
        Is(MetalPrograms.RoomForVectors(Vertex, p), Vertex, "a program without such a setting");
        p = Settings(28, V("_Wind", 3, 16));
        MetalPrograms.RoomForVectors(Vertex, p);
        Is(p.ConstantBuffers[0].ByteSize, 32u, "a buffer that ends with a vector of three");

        // what it cannot keep right it refuses
        foreach (var (settings, text) in new[] { (Settings(48, V("_Wind", 3, 16), V("_Two", 2, 28)), Vertex), (Settings(48, V("_Wind", 3, 16), V("_Pick", 1, 28)), Vertex.Replace("[1].xyz", "[1].xyzw")) })
        {
            bool refused = false;
            try { MetalPrograms.RoomForVectors(text, settings); } catch (InvalidDataException) { refused = true; }
            Is(refused, true, "refused");
        }

        // the television switched off: black, only in the program that has the blink time, and nowhere a limit for bright colours
        const string Television = "vertex xlatMtlMain_out xlatMtlMain(xlatMtlMain_in in [[stage_in]], constant _vp_c4& vp_c4 [[buffer(0)]])\n{\n" +
            "    float t = (1.0 / vp_c4.data[2].w) * vp_c4.data[0].y;\n    out.out_attr1.x = fma(t, in_attr1.x, in_attr1.x);\n    return out;\n}\n";
        t = MetalPrograms.SwitchedOff(Television, Settings(48, V("_BlinkCycle", 1, 44)));
        Is(t.Contains("    if (vp_c4.data[2].w == 0.0) out.out_attr1.xyz = float3(0.0);\n    return out;\n"), true, "black when switched off");
        Is(MetalPrograms.SwitchedOff(Television, Settings(48, V("_Speed", 1, 44))), Television, "any other program");
        Is(MetalPrograms.Exact("#include <metal_stdlib>\nusing namespace metal;\nfloat x = fast::max(a, b);\n"),
           "#include <metal_stdlib>\nusing namespace metal;\n#pragma METAL fp math_mode(safe)\nfloat x = max(a, b);\n", "exact maths");
        Console.WriteLine("ok");
        return 0;
    }
}
