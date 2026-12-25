// Authored before/after execution checks of selected-source compilation. Uses the actual compiled graft mapper.
using Lustre.DevTools;
using System.Reflection;
using System.Runtime.Loader;
using AsmResolver.DotNet;

try
{
    string input = args[0], work = args[1], refpack = args[2];
    void Require(bool condition, string message) { if (!condition) throw new Exception(message); }
    string workspace = Path.Combine(work, "editable");
    var baseline = SourceWorkspace.Export(input, workspace, new[] { Path.GetDirectoryName(input)! });
    string relative = baseline.Files.Keys.Single(f => f.Contains("Sample_")), file = Path.Combine(workspace, relative), original = File.ReadAllText(file);
    Require(original.Contains("+ 17;"), "Edit target missing");
    File.WriteAllText(file, original.Replace("+ 17;", "+ 31;"));
    string result = SourceCompile.Build(workspace, Path.Combine(work, "built"), refpack, new[] { Path.GetDirectoryName(typeof(object).Assembly.Location)! });
    var beforeContext = new AssemblyLoadContext("source-before", true);
    var afterContext = new AssemblyLoadContext("source-after", true);
    var before = beforeContext.LoadFromAssemblyPath(input);
    var after = afterContext.LoadFromAssemblyPath(result);
    object Call(Assembly assembly, string name, object value)
    {
        var type = assembly.GetType("AuthoredWorkspace.Sample")!;
        var instance = Activator.CreateInstance(type, new object[] { 7 })!;
        return type.GetMethod(name, new[] { value.GetType() })!.Invoke(instance, new[] { value })!;
    }
    Require((int)Call(before, "Add", 5) == 29 && (int)Call(after, "Add", 5) == 43, "Selected body did not change behavior");
    Require((long)Call(before, "Add", 5L) == 31 && (long)Call(after, "Add", 5L) == 31, "Unedited overload changed");
    var typeAfter = after.GetType("AuthoredWorkspace.Sample")!;
    var obj = Activator.CreateInstance(typeAfter, new object[] { 7 })!;
    Require((int)typeAfter.GetProperty("Explicit")!.GetValue(obj)! == 7, "Unedited getter replaced by a stub");
    Require(((IEnumerable<int>)typeAfter.GetMethod("Iterate")!.Invoke(obj, null)!).SequenceEqual(new[] { 7, 23 }), "Unedited compiler helpers changed");
    Require(!after.GetTypes().Any(t => t.Name == "SourceEditIdentityAttribute"), "Private compile marker leaked into output");
    Require(!Directory.GetFiles(Path.GetDirectoryName(result)!).Any(p => p.EndsWith("selected-methods.dll")), "Stub assembly published");
    string Shape(ModuleDefinition module) => string.Join("\n", module.GetAllTypes().Select(t => t.FullName + "|" + t.Attributes + "|" + t.BaseType?.FullName
        + "|" + string.Join(";", t.Fields.Select(f => f.FullName + ":" + f.Attributes))
        + "|" + string.Join(";", t.Methods.Select(m => m.FullName + ":" + m.Attributes))));
    var originalModule = ModuleDefinition.FromFile(input);
    var resultModule = ModuleDefinition.FromFile(result);
    Require(Shape(originalModule) == Shape(resultModule), "Compiled result changed declarations or visibility");
    var changed = SourceWorkspace.Check(workspace).ChangedMethods.Select(c => c.Token).ToHashSet();
    string Body(AsmResolver.DotNet.MethodDefinition method) => method.CilMethodBody == null ? "-" : string.Join(";", method.CilMethodBody.Instructions.Select(i => i.ToString()));
    var resultMethods = resultModule.GetAllTypes().SelectMany(t => t.Methods).ToDictionary(m => m.FullName);
    foreach (var method in originalModule.GetAllTypes().SelectMany(t => t.Methods))
        if (!changed.Contains(method.MetadataToken.ToUInt32().ToString("x8"))) Require(Body(method) == Body(resultMethods[method.FullName]), "Unedited IL changed: " + method.FullName);
    string edited = File.ReadAllText(file);
    try { SourceCompile.Build(workspace, Path.Combine(work, "built"), refpack, Array.Empty<string>()); throw new Exception("Existing output overwritten"); }
    catch (IOException) { }
    Require(File.ReadAllText(file) == edited, "Build modified user source");
    File.WriteAllText(file, original.Replace("+ 17;", "+ unknownVariable;"));
    try { SourceCompile.Build(workspace, Path.Combine(work, "invalid"), refpack, Array.Empty<string>()); throw new Exception("Invalid body accepted"); }
    catch (InvalidDataException) { }
    Require(!Directory.Exists(Path.Combine(work, "invalid")), "Failed compile published output");
    File.WriteAllText(file, original.Replace("+ 17;", "+ ((System.Func<int>)(() => 31))();"));
    try { SourceCompile.Build(workspace, Path.Combine(work, "helpers"), refpack, Array.Empty<string>()); throw new Exception("New helper accepted"); }
    catch (InvalidDataException) { }
    Require(!Directory.Exists(Path.Combine(work, "helpers")), "Helper refusal published output");
    File.WriteAllText(file, original.Replace("return Field + value + 17;", "return (new int[] { 2, 3, 5, 7, 11, 13 })[value % 6];"));
    try { SourceCompile.Build(workspace, Path.Combine(work, "data-helper"), refpack, Array.Empty<string>()); throw new Exception("Static data helper accepted without declaration check"); }
    catch (InvalidDataException) { }
    Require(!Directory.Exists(Path.Combine(work, "data-helper")), "Static data helper refusal published output");
    File.WriteAllText(file, original.Replace("return Field + value + 17;", "System.Func<int, int> callback = Counter.Hidden; return Field + callback(value) + 31;"));
    try { SourceCompile.Build(workspace, Path.Combine(work, "delegate-cache"), refpack, Array.Empty<string>()); throw new Exception("Compiler delegate cache accepted without helper handling"); }
    catch (InvalidDataException) { }
    Require(!Directory.Exists(Path.Combine(work, "delegate-cache")), "Delegate cache refusal published output");
    string Case(string name, string find, string replace, string after = null)
    {
        Require(original.Contains(find), "Authored edit pattern missing: " + name);
        int start = after == null ? 0 : original.IndexOf(after, StringComparison.Ordinal);
        Require(start >= 0, "Authored declaration missing: " + name);
        int at = original.IndexOf(find, start, StringComparison.Ordinal);
        Require(at >= 0, "Authored declaration body missing: " + name);
        File.WriteAllText(file, original.Remove(at, find.Length).Insert(at, replace));
        Require(SourceWorkspace.Check(workspace).ChangedMethods.Count == 1, "Edit not isolated: " + name);
        return SourceCompile.Build(workspace, Path.Combine(work, name), refpack, Array.Empty<string>());
    }
    var getterAssembly = new AssemblyLoadContext("getter", true).LoadFromAssemblyPath(Case("getter", "return Field;", "return Field + 41;"));
    var getterType = getterAssembly.GetType("AuthoredWorkspace.Sample")!;
    Require((int)getterType.GetProperty("Explicit")!.GetValue(Activator.CreateInstance(getterType, new object[] { 7 }))! == 48, "Edited getter failed");
    var genericAssembly = new AssemblyLoadContext("generic", true).LoadFromAssemblyPath(Case("generic", "return value;", "return default(T);"));
    var genericType = genericAssembly.GetType("AuthoredWorkspace.Sample")!;
    Require((int)genericType.GetMethod("Identity")!.MakeGenericMethod(typeof(int)).Invoke(Activator.CreateInstance(genericType, new object[] { 7 }), new object[] { 22 })! == 0, "Edited generic failed");
    var nestedAssembly = new AssemblyLoadContext("nested", true).LoadFromAssemblyPath(Case("nested", "return 29;", "return 47;"));
    var nestedType = nestedAssembly.GetType("AuthoredWorkspace.Sample+Inner")!;
    Require((int)nestedType.GetMethod("Read")!.Invoke(Activator.CreateInstance(nestedType), null)! == 47, "Edited nested method failed");
    var catchAssembly = new AssemblyLoadContext("catch", true).LoadFromAssemblyPath(Case("exceptions", "return Field + value + 17;", "try { if (value < 0) throw new System.ArgumentException(); return Field + value + 31; } catch (System.ArgumentException) { return -7; }"));
    Require((int)Call(catchAssembly, "Add", -1) == -7 && (int)Call(catchAssembly, "Add", 5) == 43, "Edited exception regions failed");
    var externalAssembly = new AssemblyLoadContext("external", true).LoadFromAssemblyPath(Case("external", "return Field + value + 17;", "return Field + Counter.Hidden(value) + 31;"));
    Require((int)Call(externalAssembly, "Add", 5) == 43, "Internal call to an uncompiled type failed");
    var ctorAssembly = new AssemblyLoadContext("constructor", true).LoadFromAssemblyPath(Case("constructor", "Field = value;", "Field = value + 1;", "public Sample(int value)"));
    var ctorType = ctorAssembly.GetType("AuthoredWorkspace.Sample")!;
    var ctorInstance = Activator.CreateInstance(ctorType, new object[] { 7 })!;
    Require((int)ctorType.GetField("Field")!.GetValue(ctorInstance)! == 8 && (int)ctorType.GetField("Initialized")!.GetValue(ctorInstance)! == 13
        && (int)ctorType.GetProperty("Auto")!.GetValue(ctorInstance)! == 11, "Edited constructor lost its body or unchanged field/property initializer");
    File.WriteAllText(file, original);
    string counterRelative = baseline.Files.Keys.Single(f => f.Contains("Counter_")), counterFile = Path.Combine(workspace, counterRelative), counterOriginal = File.ReadAllText(counterFile);
    Require(counterOriginal.Contains("return ++Value;"), "Authored struct target missing");
    File.WriteAllText(counterFile, counterOriginal.Replace("return ++Value;", "return Value += 2;"));
    var structAssembly = new AssemblyLoadContext("struct", true).LoadFromAssemblyPath(SourceCompile.Build(workspace, Path.Combine(work, "struct"), refpack, Array.Empty<string>()));
    var structType = structAssembly.GetType("AuthoredWorkspace.Counter")!;
    var boxed = Activator.CreateInstance(structType)!;
    Require((int)structType.GetMethod("Increment")!.Invoke(boxed, null)! == 2 && (int)structType.GetField("Value")!.GetValue(boxed)! == 2, "Edited struct this mapping failed");
    File.WriteAllText(counterFile, counterOriginal);
    File.WriteAllText(file, original.Replace("+ 17;", "+ 31;"));
    string copiedDirectory = Path.Combine(work, "copied-input");
    Directory.CreateDirectory(copiedDirectory);
    string copiedInput = Path.Combine(copiedDirectory, Path.GetFileName(input));
    File.Copy(input, copiedInput);
    var copyAssembly = new AssemblyLoadContext("copy", true).LoadFromAssemblyPath(SourceCompile.Build(workspace, Path.Combine(work, "copied-build"), refpack, Array.Empty<string>(), copiedInput));
    Require((int)Call(copyAssembly, "Add", 5) == 43, "Equivalent input at another path failed");
    File.WriteAllBytes(copiedInput, File.ReadAllBytes(copiedInput).Concat(new byte[] { 0 }).ToArray());
    try { SourceCompile.Build(workspace, Path.Combine(work, "wrong-input"), refpack, Array.Empty<string>(), copiedInput); throw new Exception("Different explicit input accepted"); }
    catch (InvalidDataException) { }
    Require(!Directory.Exists(Path.Combine(work, "wrong-input")), "Wrong input published output");
    File.WriteAllText(file, original);
    Console.WriteLine("PASS selected source compile/graft: overload/getter/generic/nested/exception/constructor bodies execute, field initializer retained, all unedited IL and declarations preserved, no stub/marker installation, compile/helper/overwrite refusals preserve source");
    return 0;
}
catch (Exception e) { Console.Error.WriteLine(e); return 1; }
