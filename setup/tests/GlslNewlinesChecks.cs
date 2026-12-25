// Checks for setup/runtime_shader_sources/convert/GlslRewriter.cs (run by run_glsl_newlines.py): the translator writes its GLSL
// with StringBuilder.AppendLine, "\r\n" on Windows, and the rewriter's edits match "\n". A Windows first start failed every program
// with "translated GLSL: support buffer declaration" until StageTranslator passed the translator's text through GlslRewriter.Lines.
using System;
using Lustre.ShaderConvert;

static class GlslNewlinesChecks
{
    static int failures;

    static void Check(bool ok, string what)
    {
        Console.WriteLine((ok ? "ok   " : "FAIL ") + what);
        if (!ok) failures++;
    }

    static string Sample(string p) => string.Join("\n", new[] {
        "#version 460 core",
        "layout (set = 0, binding = 0, std140) uniform _support_buffer", "{", "    uint s_alpha_test;", "} support_buffer;",
        $"layout (set = 1, binding = 1, std140) uniform _{p}_c1", "{", "    precise vec4 data[4096];", $"}} {p}_c1;",
        $"layout (binding = 0, set = 2) uniform sampler2D {p}_t_tcb_8;",
        "layout (location = 0) out vec4 out_attr0;",
        "", "void main()", "{", $"    out_attr0 = {p}_c1.data[3] * texture({p}_t_tcb_8, vec2(0.0));", "}", "" });

    static StageBindings Bindings()
    {
        var b = new StageBindings();
        b.Buffers[1] = (0, 4);
        b.Textures[0] = 0;
        return b;
    }

    static string Run(Func<string> f, out string error)
    {
        error = null;
        try { return f(); } catch (InvalidOperationException e) { error = e.Message; return null; }
    }

    static int Main()
    {
        foreach (bool vertex in new[] { false, true })
        {
            string p = vertex ? "vp" : "fp", lf = Sample(p), crlf = lf.Replace("\n", "\r\n");
            string expected = Run(() => GlslRewriter.Rewrite(lf, vertex, Bindings()), out var e0);
            Check(expected != null && !expected.Contains("support_buffer"), $"{p}: the translator's form with \\n rewrites{(e0 == null ? "" : " (" + e0 + ")")}");
            Run(() => GlslRewriter.Rewrite(crlf, vertex, Bindings()), out var e1);
            Check(e1 == "translated GLSL: support buffer declaration", $"{p}: the same text with \\r\\n fails as on Windows ({e1 ?? "no error"})");
            Check(GlslRewriter.Lines(crlf) == lf, $"{p}: Lines turns \\r\\n into \\n");
            Check(ReferenceEquals(GlslRewriter.Lines(lf), lf), $"{p}: Lines leaves \\n text as it is");
            Check(Run(() => GlslRewriter.Rewrite(GlslRewriter.Lines(crlf), vertex, Bindings()), out _) == expected,
                  $"{p}: \\r\\n text through Lines rewrites to the same program as on Linux");
        }
        Console.WriteLine(failures == 0 ? "glsl newlines: all checks passed" : "glsl newlines: " + failures + " failed");
        return failures == 0 ? 0 : 1;
    }
}
