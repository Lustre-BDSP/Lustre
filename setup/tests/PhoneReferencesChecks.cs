// Authored control for PhoneReferences: a small assembly that names types through forwarders, as the desktop's do, then the phone form of it.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using AsmResolver.DotNet;
using Lustre.Graft;

public class Sample
{
    public List<Dictionary<string, Uri>> field = new List<Dictionary<string, Uri>>();
    public string Text(IEnumerable<int> x) => string.Join(",", x.Select(i => i + 1)) + Environment.NewLine + typeof(LinkedList<>).Name;
}

static class PhoneReferencesChecks
{
    static void Need(bool value, string why) { if (!value) throw new Exception(why); }

    static int Main(string[] args)
    {
        string self = typeof(PhoneReferencesChecks).Assembly.Location, output = Path.Combine(args[0], "phone.dll"), managed = args[1];
        var before = ModuleDefinition.FromFile(self);
        Need(before.GetImportedTypeReferences().Any(t => t.Scope is AssemblyReference a && a.Name == "System.Runtime"), "the control names nothing through a forwarder");
        var r = PhoneReferences.Run(self, output, managed);
        Need(r.Moved > 0 && r.Missing.Count == 0, r.Moved + " moved, missing: " + string.Join(", ", r.Missing));
        var after = ModuleDefinition.FromFile(output);
        int n = 0;
        foreach (var type in after.GetImportedTypeReferences())
        {
            if (type.Scope is not AssemblyReference scope) continue;
            var file = Path.Combine(managed, scope.Name + ".dll");
            if (!File.Exists(file)) continue;       // (the test's own libraries)
            Need(ModuleDefinition.FromFile(file).TopLevelTypes.Any(t => t.FullName == type.FullName), type.FullName + " is not defined in " + scope.Name);
            n++;
        }
        var again = PhoneReferences.Run(output, Path.Combine(args[0], "again.dll"), managed);
        Need(again.Moved == 0 && again.Missing.Count == 0, "a second run still moves " + again.Moved);
        Console.WriteLine($"phone references: {r.Moved} moved, {n} checked, nothing missing, a second run changes nothing: OK");
        return 0;
    }
}
