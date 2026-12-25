// Authored metadata controls for the production graft phase editor. Never loads the callback assembly.
using System;
using System.IO;
using System.Linq;
using AsmResolver.DotNet;
using Lustre.Graft;

static class RuntimePhasesChecks
{
    static void Need(bool value, string why) { if (!value) throw new Exception(why); }
    static string Bodies(ModuleDefinition m) => string.Join("\n", m.GetAllTypes().SelectMany(t => t.Methods)
        .Select(v => v.FullName + "|" + v.Attributes + "|" + (v.CilMethodBody == null ? "-" : string.Join(";", v.CilMethodBody.Instructions.Select(i => i.ToString())))));
    static string Shape(ModuleDefinition m) => string.Join("\n", m.GetAllTypes().Select(t => t.FullName + "|" + t.Attributes + "|" + t.BaseType?.FullName + "|" + string.Join(";", t.Fields.Select(f => f.FullName + ":" + f.Attributes))));
    static MethodDefinition Find(ModuleDefinition m, string name) => m.GetAllTypes().SelectMany(t => t.Methods).Single(v => v.Name == name);
    static int Phase(ModuleDefinition m, string name)
    {
        var a = Find(m, name).CustomAttributes.Single(v => v.Constructor.DeclaringType.FullName == "UnityEngine.RuntimeInitializeOnLoadMethodAttribute");
        return a.Signature.FixedArguments.Count == 0 ? 0 : Convert.ToInt32(a.Signature.FixedArguments[0].Elements.Single());
    }
    static int Main(string[] args)
    {
        var path = Path.Combine(args[1], "phases.tsv");
        var module = ModuleDefinition.FromFile(args[0]);
        string bodies = Bodies(module), shape = Shape(module);
        File.WriteAllText(path, "# Authored overrides\nAuthoredStartup.Callbacks\tDefault\t1\nAuthoredStartup.Callbacks/Nested\tExplicitDefault\t3\nAuthoredStartup.Callbacks\tAlreadyBefore\t1\n");
        Need(RuntimePhases.Apply(module, path) == 2, "Expected only two changed phases");
        Need(RuntimePhases.Apply(module, path) == 0, "Repeated application changed phases");
        var output = Path.Combine(args[1], "changed.dll"); module.Write(output);
        var result = ModuleDefinition.FromFile(output);
        Need(Phase(result, "Default") == 1 && Phase(result, "ExplicitDefault") == 3 && Phase(result, "AlreadyBefore") == 1 && Phase(result, "Untouched") == 3, "Wrong serialized phase");
        Need(Bodies(result) == bodies && Shape(result) == shape, "Method bodies, flags or declarations changed");
        Need(Find(result, "Untouched").CustomAttributes.Count == 2, "Unrelated attribute lost");
        var negatives = new[] {
            "AuthoredStartup.Callbacks\tDefault\t1\nMissing.Type\tNoCallback\t1\n",
            "AuthoredStartup.Callbacks\tDefault\t1\nAuthoredStartup.Callbacks\tDefault\t2\n",
            "AuthoredStartup.Callbacks\tDefault\t5\n", "AuthoredStartup.Callbacks\tDefault\t-1\n",
            "AuthoredStartup.Callbacks\tDefault\t+1\n", "AuthoredStartup.Callbacks\tDefault\tbad\n",
            "AuthoredStartup.Callbacks\tDefault\t1\textra\n", "\tDefault\t1\n",
            "AuthoredStartup.InvalidCallbacks\tInstance\t1\n", "AuthoredStartup.InvalidCallbacks\tParameters\t1\n",
            "AuthoredStartup.InvalidCallbacks\tReturnsValue\t1\n", "AuthoredStartup.InvalidCallbacks\tGeneric\t1\n",
            "AuthoredStartup.GenericOwner`1\tCallback\t1\n"
        };
        foreach (var text in negatives)
        {
            var fresh = ModuleDefinition.FromFile(args[0]); File.WriteAllText(path, text);
            bool refused = false;
            try { RuntimePhases.Apply(fresh, path); } catch (InvalidDataException) { refused = true; }
            Need(refused, "Accepted invalid phase record: " + text);
            Need(Phase(fresh, "Default") == 0 && Bodies(fresh) == bodies && Shape(fresh) == shape, "Failed validation mutated input metadata");
        }
        Console.WriteLine("RUNTIME_PHASES_PASS two phase edits, nested/default constructors, repeat no-op, unchanged bodies/declarations, 13 transactional refusals; callbacks never loaded");
        return 0;
    }
}
