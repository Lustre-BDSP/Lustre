// The two game-code sites that create a named culture (roadmap item 4, edit-layer hooks m182 and m183), run from an edit-layer
// game DLL in this process's globalization mode: Dpr.UI.PoketchAppCalc's static constructor (its TargetCulture) and
// Dpr.SequenceEditor.Macro.float_Parse. run_invariant_culture.py starts it with and without DOTNET_SYSTEM_GLOBALIZATION_INVARIANT.
//   InvariantCultureChecks <Assembly-CSharp.dll> <expect: pass|throw> <dependency folder>...
using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.Loader;

static class InvariantCultureChecks
{
    static int failures;

    static void Check(bool ok, string what)
    {
        Console.WriteLine((ok ? "PASS " : "FAIL ") + what);
        if (!ok) failures++;
    }

    static int Main(string[] args)
    {
        string game = Path.GetFullPath(args[0]);
        bool expectThrow = args[1] == "throw";
        var folders = new[] { Path.GetDirectoryName(game) }.Concat(args.Skip(2)).ToArray();
        AssemblyLoadContext.Default.Resolving += (context, name) =>
            folders.Select(f => Path.Combine(f, name.Name + ".dll")).Where(File.Exists).Select(context.LoadFromAssemblyPath).FirstOrDefault();
        bool invariant;
        try { invariant = new CultureInfo("fr-FR").Name.Length == 0; } catch (CultureNotFoundException) { invariant = true; }
        Console.WriteLine("globalization: " + (invariant ? "invariant (no culture data)" : "culture data present"));
        var assembly = AssemblyLoadContext.Default.LoadFromAssemblyPath(game);

        var calc = assembly.GetType("Dpr.UI.PoketchAppCalc", true);
        Exception calcError = null;
        try { RuntimeHelpers.RunClassConstructor(calc.TypeHandle); } catch (Exception e) { calcError = e; }
        if (expectThrow)
            Check(calcError is TypeInitializationException { InnerException: CultureNotFoundException }, "calculator: the unpatched static constructor throws CultureNotFoundException (" + calcError?.GetType().Name + ")");
        else
        {
            var culture = calcError == null ? calc.GetField("TargetCulture", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic)?.GetValue(null) as CultureInfo : null;
            Check(calcError == null, "calculator: the static constructor runs" + (calcError == null ? "" : " - " + calcError));
            Check(culture != null && culture.Name.Length == 0 == invariant && !culture.IsReadOnly,
                  "calculator: TargetCulture is " + (culture == null ? "missing" : "'" + culture.Name + "'" + (culture.IsReadOnly ? " (read-only)" : "")));
            if (culture != null)
                Check(1234.5m.ToString(culture) == "1234.5" && decimal.Parse("0.125", culture) == 0.125m, "calculator: decimal text through TargetCulture");
        }

        var parse = assembly.GetType("Dpr.SequenceEditor.Macro", true).GetMethod("float_Parse", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic, null, new[] { typeof(string) }, null);
        foreach (var (text, value) in new[] { ("2.5", 2.5f), ("-0.25", -0.25f), ("1,000.5", 1000.5f) })
        {
            object result = null; Exception error = null;
            try { result = parse.Invoke(null, new object[] { text }); } catch (TargetInvocationException e) { error = e.InnerException; }
            if (expectThrow)
                Check(error is CultureNotFoundException, "float_Parse(" + text + "): the unpatched method throws CultureNotFoundException (" + error?.GetType().Name + ")");
            else
                Check(error == null && result is float f && f == value, "float_Parse(" + text + ") = " + (error == null ? result : error.GetType().Name));
        }
        Console.WriteLine(failures == 0 ? "INVARIANT_CULTURE_CHECKS_PASS" : "INVARIANT_CULTURE_CHECKS_FAIL " + failures);
        return failures == 0 ? 0 : 1;
    }
}
