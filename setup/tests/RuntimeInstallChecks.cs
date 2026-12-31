// Run against the compiled owned player assembly, without Unity or game code. See run_runtime_install.py.
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.Loader;
using System.Security.Cryptography;
using System.Text.Json.Nodes;

string player = Path.GetFullPath(args[0]), dependencies = Path.GetFullPath(args[1]);
string payload = Path.GetFullPath(args[2]), work = Path.GetFullPath(args[3]), standIns = Path.GetFullPath(args[4]);
if (Directory.Exists(work)) throw new Exception("Refusing existing test directory: " + work);
Directory.CreateDirectory(work);
AssemblyLoadContext.Default.Resolving += (c, n) => {
    string p = n.Name == "UnityEngine.CoreModule" ? standIns : Path.Combine(dependencies, n.Name + ".dll");
    return File.Exists(p) ? c.LoadFromAssemblyPath(p) : null;
};
var assembly = AssemblyLoadContext.Default.LoadFromAssemblyPath(player);
// the tests choose the shader writer: the converter's own registration, if compiled in, is not run for them (the
// "converter registration on first use" group checks it)
assembly.GetType("PcConvert.ShaderRewriters", true)!.GetField("registrationProbed", BindingFlags.NonPublic | BindingFlags.Static)!.SetValue(null, true);
assembly.GetType("PcPlatform.PcShipped", true)!.GetField("dir", BindingFlags.NonPublic | BindingFlags.Static)!
    .SetValue(null, Path.Combine(work, "empty-shipped"));
var generate = assembly.GetType("PcPlatform.PcGenerate", true)!;
var install = generate.GetMethod("Install")!;
string Hash(string path) => Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path))).ToLowerInvariant();
// A failed check prints and the run goes on (one failure must not hide the rest); each group ends with Pass, which says PASS only
// when none of its checks failed; the exit code is 1 when any failed.
int failures = 0, groupFailures = 0;
void Require(bool value, string message) { if (!value) { failures++; groupFailures++; Console.WriteLine("FAIL " + message); } }
void Pass(string what) { Console.WriteLine((groupFailures == 0 ? "PASS " : "FAIL (" + groupFailures + " check(s) above) ") + what); groupFailures = 0; }
const string OriginalRegistry = "{\"root\":[{\"assemblyName\":\"Other\",\"unknown\":[null,true,1.25,\"quote\\\" slash\\\\ line\\n\"]}],\"version\":7}";
const string OriginalIndex = "{\"names\":[\"Other.dll\",\"Lustre.Player.dll\"],\"types\":[16,16]}";
(string Code, string Managed, string Registry) Case(string name, string? registry = OriginalRegistry, string? index = OriginalIndex) {
    string root = Path.Combine(work, name), code = Path.Combine(root, "code"), managed = Path.Combine(root, "Player_Data", "Managed");
    Directory.CreateDirectory(code); Directory.CreateDirectory(managed);
    File.Copy(payload, Path.Combine(code, "Assembly-CSharp.dll"));
    string path = Path.Combine(root, "Player_Data", "RuntimeInitializeOnLoads.json");
    if (registry != null) File.WriteAllText(path, registry);
    if (index != null) File.WriteAllText(Path.Combine(root, "Player_Data", "ScriptingAssemblies.json"), index);
    return (code, managed, path);
}
string IndexOf((string Code, string Managed, string Registry) c) => Path.Combine(Path.GetDirectoryName(c.Registry)!, "ScriptingAssemblies.json");
void RequireIndexed((string Code, string Managed, string Registry) c) {
    var index = JsonNode.Parse(File.ReadAllText(IndexOf(c)))!;
    var names = index["names"]!.AsArray().Select(n => (string)n!).ToList();
    var types = index["types"]!.AsArray().Select(n => (int)n!).ToList();
    Require(names.Take(2).SequenceEqual(new[] { "Other.dll", "Lustre.Player.dll" }) && types.Take(2).SequenceEqual(new[] { 16, 16 }),
            "Unrelated script index entries changed");
    Require(names.Count(n => n == "Assembly-CSharp.dll") == 1 && types[names.IndexOf("Assembly-CSharp.dll")] == 16,
            "Installed assembly not in the native script index as a user assembly");
}
(bool Changed, string? Problem) Install((string Code, string Managed, string Registry) c) {
    object?[] values = { c.Code, c.Managed, (Action<string>)(_ => {}), null };
    bool changed = (bool)install.Invoke(null, values)!;
    return (changed, (string?)values[3]);
}
var first = Case("first");
var result = Install(first);
Require(result.Changed && result.Problem == null, "Game-free installation failed: " + result.Problem);
Require(Hash(Path.Combine(first.Managed, "Assembly-CSharp.dll")) == Hash(payload), "Installed payload differs");
Require(!File.Exists(Path.Combine(first.Managed, "Assembly-CSharp.shipped.dll")), "Game-free install invented a base backup");
RequireIndexed(first);
string indexBefore = File.ReadAllText(IndexOf(first));
var document = JsonNode.Parse(File.ReadAllText(first.Registry))!;
var entries = document["root"]!.AsArray();
Require(JsonNode.DeepEquals(entries[0], JsonNode.Parse(OriginalRegistry)!["root"]![0]), "Unrelated callback data changed");
Require(document["version"]!.GetValue<int>() == 7, "Unknown root field lost");
var callbacks = entries.Skip(1).ToArray();
Require(callbacks.Length == 5 && callbacks.Select(e => (int)e!["loadTypes"]!).Order().SequenceEqual(Enumerable.Range(0, 5)), "Five startup phases not registered");
Require(callbacks.All(e => (string)e!["className"]! == "Outer/Inner" && (string)e["nameSpace"]! == "OwnedCallbacks"), "Nested type name incorrect");
string before = File.ReadAllText(first.Registry);
result = Install(first);
Require(!result.Changed && result.Problem == null && File.ReadAllText(first.Registry) == before, "Repeat install is not idempotent");
Require(File.ReadAllText(IndexOf(first)) == indexBefore, "Repeat install rewrote the script index");
File.WriteAllText(IndexOf(first), OriginalIndex);
result = Install(first);
Require(result.Changed && result.Problem == null && File.ReadAllText(IndexOf(first)) == indexBefore, "Already installed DLL did not repair the script index");
File.WriteAllText(first.Registry, OriginalRegistry);
result = Install(first);
Require(result.Changed && result.Problem == null && File.ReadAllText(first.Registry) == before, "Already installed DLL did not repair registry");
File.WriteAllBytes(Path.Combine(first.Code, "DebugLog.dll"), new byte[] { 1, 2, 3 });
result = Install(first);
Require(result.Changed && result.Problem == null, "Dependency-only install did not request restart");
Require(!Install(first).Changed, "Dependency install is not idempotent");

var legacy = Case("legacy");
File.WriteAllText(Path.Combine(legacy.Managed, "Assembly-CSharp.dll"), "authored base bytes");
result = Install(legacy);
Require(result.Changed && result.Problem == null, "Legacy installation failed");
string backup = Path.Combine(Path.GetDirectoryName(legacy.Managed)!, "LustreBase", "Assembly-CSharp.dll");
Require(File.ReadAllText(backup) == "authored base bytes", "Base backup lost");
Require(Directory.GetFiles(legacy.Managed, "Assembly-CSharp*").Length == 1, "A second Assembly-CSharp left in Managed/");
Require(!Install(legacy).Changed, "Legacy repeat changed files");
var older = Case("older-backup");                        // (an older player's backup inside Managed/ moves out)
File.WriteAllText(Path.Combine(older.Managed, "Assembly-CSharp.shipped.dll"), "older base");
File.WriteAllText(Path.Combine(older.Managed, "Assembly-CSharp.dll.old"), "aside");
Require(Install(older).Problem == null && !File.Exists(Path.Combine(older.Managed, "Assembly-CSharp.shipped.dll")) &&
        !File.Exists(Path.Combine(older.Managed, "Assembly-CSharp.dll.old")) &&
        File.ReadAllText(Path.Combine(Path.GetDirectoryName(older.Managed)!, "LustreBase", "Assembly-CSharp.dll")) == "older base",
        "An older player's base backup stayed in Managed/");
foreach (string? broken in new string?[] { null, "{", "{\"root\":[{}]}" }) {
    var c = Case("invalid" + Guid.NewGuid().ToString("N"), broken);
    result = Install(c);
    Require(!result.Changed && result.Problem != null && !File.Exists(Path.Combine(c.Managed, "Assembly-CSharp.dll")), "Broken registry allowed partial DLL installation");
}
foreach (string? broken in new string?[] { null, "{", "{\"names\":[\"a.dll\"],\"types\":[]}", "{\"names\":[1],\"types\":[16]}" }) {
    var c = Case("invalid-index" + Guid.NewGuid().ToString("N"), OriginalRegistry, broken);
    result = Install(c);
    Require(!result.Changed && result.Problem != null && !File.Exists(Path.Combine(c.Managed, "Assembly-CSharp.dll")), "Broken script index allowed partial DLL installation");
}
Pass("actual Install: game-free/base backup, five phases, unknown fields, idempotence, interrupted-registry repair, dependency restart, invalid registry, native script index");

// Exercise the actual PcPrepare cache lookup with its managed paths set, without calling Unity APIs.
var data = assembly.GetType("PcPlatform.PcData", true)!;
var shipped = assembly.GetType("PcPlatform.PcShipped", true)!;
var prepare = assembly.GetType("PcPlatform.PcPrepare", true)!;
object instance = RuntimeHelpers.GetUninitializedObject(prepare);
prepare.GetField("managedDir", BindingFlags.NonPublic | BindingFlags.Instance)!.SetValue(instance, first.Managed);
string game = Path.GetDirectoryName(first.Code)!;        // (a prepared game as a folder: PackFiles and DataPlaces.Fact read one like a data file)
prepare.GetField("outRoot", BindingFlags.NonPublic | BindingFlags.Instance)!.SetValue(instance, game);
data.GetField("_root", BindingFlags.NonPublic | BindingFlags.Static)!.SetValue(null, game);
data.GetField("readyFor", BindingFlags.NonPublic | BindingFlags.Static)!.SetValue(null, "");      // (looked already: no search for data files)
string shippedDir = Path.Combine(work, "shipped"), bundle = Path.Combine(shippedDir, "editlayer");
Directory.CreateDirectory(Path.Combine(bundle, "patch"));
shipped.GetField("dir", BindingFlags.NonPublic | BindingFlags.Static)!.SetValue(null, shippedDir);
foreach (string name in new[] { "patch/Assembly-CSharp.dll", "descriptors.tsv", "DOTween.Modules.dll", "DOTweenPro.Scripts.dll" }) File.WriteAllBytes(Path.Combine(bundle, name), Array.Empty<byte>());
string manifest = Path.Combine(bundle, "manifest.tsv"), marker = Path.Combine(first.Code, "graft.txt");
string payloadHash = Hash(payload);
File.WriteAllText(manifest, "label\tauthored\nprofile\towned\nsha256:Assembly-CSharp.dll\t" + payloadHash + "\n");
var profileType = generate.GetNestedType("Profile")!;
object profile = Activator.CreateInstance(profileType)!;
profileType.GetField("Id")!.SetValue(profile, "owned");
var profiles = (System.Collections.IList)Activator.CreateInstance(typeof(List<>).MakeGenericType(profileType))!;
profiles.Add(profile);
var cached = prepare.GetMethod("GraftedFor", BindingFlags.NonPublic | BindingFlags.Instance)!;
object? Cached() => cached.Invoke(instance, new object[] { profiles });
void Marker(string mode, string baseHash, string hash) => File.WriteAllText(marker, "owned\t" + mode + "\t" + baseHash + "\t" + hash + "\n");
File.Delete(Path.Combine(first.Managed, "Assembly-CSharp.dll"));
Marker("editlayer authored", "-", payloadHash);
Require(ReferenceEquals(Cached(), profile), "Game-free cache rejected without a base");
Marker("editlayer authored", "old-base-hash", payloadHash);
Require(ReferenceEquals(Cached(), profile), "Old edit-layer marker rejected");
Marker("editlayer stale", "-", payloadHash);
Require(Cached() == null, "Stale edit-layer label accepted");
Marker("editlayer authored", "-", payloadHash);
File.WriteAllText(Path.Combine(first.Code, "Assembly-CSharp.dll"), "different output");
Require(Cached() == null, "Tampered output accepted");
Marker("editlayer authored", "-", Hash(Path.Combine(first.Code, "Assembly-CSharp.dll")));
Require(Cached() == null, "Output/marker pair bypassed bundle expected hash");
File.Copy(payload, Path.Combine(first.Code, "Assembly-CSharp.dll"), true);
File.Delete(manifest);
Marker("editlayer authored", "-", payloadHash);
Require(Cached() == null, "Edit-layer cache accepted without bundle");
// (a bundle folder without its manifest is a broken edit layer: EditLayer.Load throws, the cache is not trusted - above. The
// legacy splice route is a player with NO edit-layer folder: the folder moves aside for these two and comes back after)
File.WriteAllText(Path.Combine(first.Managed, "Assembly-CSharp.dll"), "legacy base");
Directory.Move(bundle, bundle + ".aside");
Marker("3", Hash(Path.Combine(first.Managed, "Assembly-CSharp.dll")), payloadHash);
Require(ReferenceEquals(Cached(), profile), "Legacy cache rejected matching base");
File.AppendAllText(Path.Combine(first.Managed, "Assembly-CSharp.dll"), " changed");
Require(Cached() == null, "Legacy cache accepted changed base");
Directory.Move(bundle + ".aside", bundle);
Pass("actual GraftedFor: game-free/old markers, bundle identity/expected hash, output corruption, legacy base validation");

string phases = Path.Combine(bundle, "runtime_initializers.tsv");
void PhaseRecord(string content) {
    File.WriteAllText(phases, content);
    File.WriteAllText(manifest, "label\tauthored\nsha256:runtime_initializers.tsv\t" + Hash(phases) + "\n");
}
File.WriteAllText(manifest, "label\tauthored\n");
var missingPhases = Case("missing-phases");
result = Install(missingPhases);
Require(!result.Changed && result.Problem != null, "Incomplete edit layer installed without phase record");
PhaseRecord("OwnedCallbacks.Outer/Inner\tAfter\t3\n");
var portPhases = Case("port-phases");
result = Install(portPhases);
Require(result.Changed && result.Problem == null, "Reviewed phase edit not installed: " + result.Problem);
var after = JsonNode.Parse(File.ReadAllText(portPhases.Registry))!["root"]!.AsArray().Single(e => (string?)e!["methodName"] == "After");
Require((int)after!["loadTypes"]! == 3, "Reviewed phase edit ignored");
foreach (string invalid in new[] { "Missing\tMethod\t1\n", "OwnedCallbacks.Outer/Inner\tAfter\t9\n",
    "OwnedCallbacks.Outer/Inner\tAfter\t1\nOwnedCallbacks.Outer/Inner\tAfter\t2\n" }) {
    PhaseRecord(invalid);
    var c = Case("invalid-phase" + Guid.NewGuid().ToString("N"));
    result = Install(c);
    Require(!result.Changed && result.Problem != null && !File.Exists(Path.Combine(c.Managed, "Assembly-CSharp.dll")), "Invalid phase record installed a DLL");
}
PhaseRecord("");
File.WriteAllText(phases, "# changed after manifest creation\n");
result = Install(Case("changed-phases"));
Require(!result.Changed && result.Problem != null, "Phase record hash mismatch accepted");
Pass("actual Install: reviewed phase edits and missing/unknown/duplicate/out-of-range/tampered record rejection");

// PcGenerate.Installed: Managed/ holds what this player's first start built (the boot gate's in-place-update check).
var installed = generate.GetMethod("Installed")!;
(bool Ok, string? Reason) IsInstalled((string Code, string Managed, string Registry) c) {
    object?[] values = { c.Code, c.Managed, null };
    bool ok = (bool)installed.Invoke(null, values)!;
    return (ok, (string?)values[2]);
}
PhaseRecord("OwnedCallbacks.Outer/Inner\tAfter\t3\n");
var update = Case("update");
File.WriteAllText(Path.Combine(update.Code, "graft.txt"), "owned\teditlayer authored\t-\t" + payloadHash + "\n");
Require(!IsInstalled(update).Ok, "Nothing installed yet, but Installed said yes");
result = Install(update);
Require(result.Changed && result.Problem == null && IsInstalled(update).Ok, "Fresh install not recognised: " + IsInstalled(update).Reason);
// a new release unpacked over it: its own index and registry, the old game assembly and data stay
File.WriteAllText(IndexOf(update), OriginalIndex);
File.WriteAllText(update.Registry, OriginalRegistry);
Require(!IsInstalled(update).Ok, "Release unpacked over an install: the reset index/registry went unnoticed");
result = Install(update);
Require(result.Changed && IsInstalled(update).Ok, "Repair install not recognised: " + IsInstalled(update).Reason);
File.WriteAllText(update.Registry, OriginalRegistry);
Require(!IsInstalled(update).Ok, "Reset startup registry alone went unnoticed");
Require(Install(update).Changed && IsInstalled(update).Ok, "Registry repair not recognised");
File.WriteAllText(manifest, "label\tnewer\nsha256:runtime_initializers.tsv\t" + Hash(phases) + "\n");
Require(!IsInstalled(update).Ok, "Game assembly of an older edit layer accepted by a newer player");
File.WriteAllText(manifest, "label\tauthored\nsha256:runtime_initializers.tsv\t" + Hash(phases) + "\n");
Require(IsInstalled(update).Ok, "Label restored but not recognised");
File.AppendAllText(Path.Combine(update.Managed, "Assembly-CSharp.dll"), " changed");
Require(!IsInstalled(update).Ok, "A changed installed game assembly accepted");
Pass("actual Installed: fresh install, release unpacked over an install (index, registry), older edit layer, changed DLL");

if (args.Length == 7) {
    var registry = assembly.GetType("PcPlatform.PcRuntimeRegistry", true)!;
    var plan = registry.GetMethod("Prepare", BindingFlags.NonPublic | BindingFlags.Static)!.Invoke(null, new object?[] { args[5], args[6], null })!;
    string? replacement = (string?)plan.GetType().GetField("Text", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(plan);
    if (replacement != null) File.WriteAllText(Path.Combine(work, "registry_comparison.json"), replacement);
    Require(replacement == null, "Metadata startup entries differ from Unity's existing registry; inspect registry_comparison.json");
    Pass("actual metadata reader exactly matches Unity-built native startup entries");
}

var gameAssembly = assembly.GetType("PcPlatform.PcGameAssembly", true)!;
var needsInstall = gameAssembly.GetProperty("NeedsInstall", BindingFlags.Static | BindingFlags.NonPublic)!;
Require(!(bool)needsInstall.GetValue(null)!, "Unmarked legacy player entered bootstrap mode");
File.WriteAllText(Path.Combine(shippedDir, "bootstrap.txt"), "authored bootstrap marker\n");
Require((bool)needsInstall.GetValue(null)!, "Marked no-game player did not need installation");
string facts = Path.Combine(game, "facts");
Directory.CreateDirectory(facts);
var current = data.GetMethod("Current", BindingFlags.NonPublic | BindingFlags.Static)!;
bool Ready() => (bool)current.Invoke(null, new object[] { game })!;
int format = (int)data.GetField("Format", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic)!.GetValue(null)!;
Require(!Ready(), "Data without its facts called ready");
File.WriteAllText(Path.Combine(facts, "format"), format.ToString());
Require(Ready() && (bool)needsInstall.GetValue(null)!, "Converted data masked a missing game DLL");
AssemblyLoadContext.Default.LoadFromAssemblyPath(payload);
Require(gameAssembly.GetProperty("Game")!.GetValue(null) == null, "Test unexpectedly called Find");
Require((bool)needsInstall.GetValue(null)!, "Loaded game without its converted Resources skipped the first start");
var resources = assembly.GetType("PcPlatform.PcResources", true)!;
resources.GetField("installed", BindingFlags.NonPublic | BindingFlags.Static)!.SetValue(null, RuntimeHelpers.GetUninitializedObject(resources));
var atStart = gameAssembly.GetField("installedAtStart", BindingFlags.NonPublic | BindingFlags.Static)!;
atStart.SetValue(null, (bool?)false);
Require((bool)needsInstall.GetValue(null)!, "A stale install (new release over an old one) skipped the first start");
atStart.SetValue(null, (bool?)true);
Require(!(bool)needsInstall.GetValue(null)!, "Command startup ignored the already loaded game assembly");
Pass("actual bootstrap gate: marker/absent game, legacy diagnostic boundary, loaded game without Find, Resources gate, stale install");

// The registered shader writer (ShaderRewriters): its identity versions converted data; the guard lets only it reuse output.
var rewriters = assembly.GetType("PcConvert.ShaderRewriters", true)!;
var rewriterType = assembly.GetType("PcConvert.IShaderRewriter", true)!;
object NewWriter() => typeof(DispatchProxy).GetMethod("Create", 2, Type.EmptyTypes)!.MakeGenericMethod(rewriterType, typeof(NoWriter)).Invoke(null, null)!;
var defaultField = rewriters.GetField("Default")!;
var identityField = rewriters.GetField("DefaultIdentity")!;
var create = rewriters.GetMethod("Create")!;
var isDefault = rewriters.GetMethod("IsDefault")!;
Require(Ready(), "Pack-converted data not ready with no writer registered");
Require(create.Invoke(null, null) == null, "No registered writer still made one");
var funcType = typeof(Func<>).MakeGenericType(rewriterType);
defaultField.SetValue(null, System.Linq.Expressions.Expression.Lambda(funcType, System.Linq.Expressions.Expression.Convert(
    System.Linq.Expressions.Expression.Invoke(System.Linq.Expressions.Expression.Constant((Func<object>)NewWriter)), rewriterType)).Compile());
identityField.SetValue(null, "converter 1");
Require(!Ready(), "Pack-converted data reused by the registered writer");
File.WriteAllText(Path.Combine(facts, "shaders"), "converter 1");
Require(Ready(), "The registered writer's own data not ready");
identityField.SetValue(null, "converter 2");
Require(!Ready(), "Data of another writer identity reused");
object made = create.Invoke(null, null)!, other = NewWriter();
Require((bool)isDefault.Invoke(null, new[] { made })! && !(bool)isDefault.Invoke(null, new[] { other })!, "Default writer identity not tracked");
var guard = assembly.GetType("PcConvert.ShaderRewriteOutputGuard", true)!.GetMethod("RequireFresh")!;
guard.Invoke(null, new[] { game, made });
try { guard.Invoke(null, new[] { game, other }); Require(false, "An injected writer reused existing output"); }
catch (TargetInvocationException e) when (e.InnerException is InvalidOperationException) { }
defaultField.SetValue(null, null); identityField.SetValue(null, null);
File.Delete(Path.Combine(facts, "shaders"));
Require(Ready(), "Unregistering the writer did not restore the pack identity");
Pass("actual shader writer registration: identity in the data file, pack/other-writer data converted again, guard only for the default");

// PcMods.ShadersStale (shaders-2): a mod with shaders converted by another writer than the registered one asks for a re-import.
var stale = assembly.GetType("PcPlatform.PcMods", true)!.GetMethod("ShadersStale", BindingFlags.NonPublic | BindingFlags.Static)!;
bool Stale(string json) => (bool)stale.Invoke(null, new[] { assembly.GetType("PcConvert.Json", true)!.GetMethod("Parse")!.Invoke(null, new object[] { json })! })!;
defaultField.SetValue(null, null); identityField.SetValue(null, null);
Require(!Stale("{\"format\":1}") && !Stale("{\"shaders\":null,\"shader_objects\":5}"), "Pack player: a pack-converted or old mod called stale");
Require(Stale("{\"shaders\":\"converter 1\",\"shader_objects\":5}"), "Pack player: a converter-made mod not flagged");
defaultField.SetValue(null, System.Linq.Expressions.Expression.Lambda(funcType, System.Linq.Expressions.Expression.Convert(
    System.Linq.Expressions.Expression.Invoke(System.Linq.Expressions.Expression.Constant((Func<object>)NewWriter)), rewriterType)).Compile());
identityField.SetValue(null, "converter 2");
Require(Stale("{\"shaders\":null,\"shader_objects\":5}") && Stale("{\"shaders\":\"converter 1\",\"shader_objects\":5}"),
        "Converter player: a mod from the pack / an older converter not flagged");
Require(!Stale("{\"shaders\":\"converter 2\",\"shader_objects\":5}") && !Stale("{\"shaders\":null,\"shader_objects\":0}"),
        "Converter player: a current mod or one without shaders flagged");
defaultField.SetValue(null, null); identityField.SetValue(null, null);
Pass("actual mod shader identity: pack/older-converter mods with shaders flagged, current and shader-less ones not");

// EnsureRegistered: the headless --prepare run starts at SubsystemRegistration, maybe before the converter's registration;
// the first Identity/Create runs it (build 10's first start used the pack because of that order).
{
    var probedField = rewriters.GetField("registrationProbed", BindingFlags.NonPublic | BindingFlags.Static)!;
    var identityProp = rewriters.GetProperty("Identity")!;
    bool hasConverter = assembly.GetType("Lustre.ShaderConvert.Registration", false) != null;
    defaultField.SetValue(null, null); identityField.SetValue(null, null); probedField.SetValue(null, false);
    var id = (string?)identityProp.GetValue(null);
    Require(hasConverter ? id != null && id.StartsWith("Lustre.ShaderConvert:") : id == null,
            "EnsureRegistered: identity " + (id ?? "null") + " with" + (hasConverter ? "" : "out") + " the converter compiled in");
    Require((bool)probedField.GetValue(null)!, "EnsureRegistered: not marked as probed");
    defaultField.SetValue(null, null); identityField.SetValue(null, null);
    Require(identityProp.GetValue(null) == null, "EnsureRegistered: probed twice");
    Pass("actual converter registration on first use (" + (hasConverter ? "converter compiled in: " + id : "no converter: the pack") + ")");
}

// SetupLock: a second setup on the same data folder (another thread, as another window's) is refused with a message; a nested take
// on the thread that holds it (the first start's install with --data on the player folder) is let in and releases nothing; the lock
// is free again afterwards.
// (TryTake has two overloads: the one with only the message)
var setupLock = assembly.GetType("PcConvert.SetupLock", true)!.GetMethod("TryTake", new[] { typeof(string), typeof(string).MakeByRefType() })!;
IDisposable? Take(string root, out string? why) { object?[] v = { root, null }; var h = (IDisposable?)setupLock.Invoke(null, v); why = (string?)v[1]; return h; }
string lockRoot = Path.Combine(work, "lock-data");
var held1 = Take(lockRoot, out var why1);
Require(held1 != null && why1 == null, "First setup did not get the lock");
var nestedSetup = Take(lockRoot, out var whyNested);
Require(nestedSetup != null && whyNested == null, "A nested take on the holding thread was refused: " + whyNested);
nestedSetup?.Dispose();
IDisposable? held2 = null; string? why2 = null;
var otherSetup = new System.Threading.Thread(() => held2 = Take(lockRoot, out why2));
otherSetup.Start(); otherSetup.Join();
Require(held2 == null && why2 != null && why2.Contains("already setting up"), "A second setup on the same data folder (another thread) was let in after a nested release");
held2?.Dispose();
held1?.Dispose();
var held3 = Take(lockRoot, out _);
Require(held3 != null, "The lock was not released");
held3?.Dispose();
Pass("actual setup lock: nested take on the holding thread let in, another thread refused with a message, released after use");

// SaveLock: one backup / import / restore per save folder at a time, each in a staging folder of its
// own. Two operations on one save folder: the second (another thread, then another copy of the player = another window) is
// refused while the first stages and installs; the save ends as the first one's, and no staging folder is left.
{
    var saveLock = assembly.GetType("PcConvert.SaveLock", true)!;
    var takeSave = saveLock.GetMethod("TryTake", new[] { typeof(string), typeof(string).MakeByRefType() })!;
    var stageName = saveLock.GetMethod("StageName")!;
    IDisposable? TakeSave(MethodInfo m, string dir, out string? why) { object?[] v = { dir, null }; var h = (IDisposable?)m.Invoke(null, v); why = (string?)v[1]; return h; }
    string saveDir = Path.Combine(work, "save-lock"), folder = Path.Combine(saveDir, "nn", "save", "0100000011D90000", "user");
    Directory.CreateDirectory(folder);
    File.WriteAllText(Path.Combine(folder, "SaveData.bin"), "old");
    string? refusedThread = null, refusedWindow = null;
    bool nestedOk = false;
    var staged = new System.Threading.ManualResetEventSlim();
    var second = new System.Threading.Thread(() => {
        staged.Wait();
        var h = TakeSave(takeSave, saveDir, out refusedThread);
        if (h != null) { h.Dispose(); refusedThread = null; }
    });
    second.Start();
    using (var held = TakeSave(takeSave, saveDir, out var whyFirst))
    {
        Require(held != null && whyFirst == null, "The first save operation did not get the save lock");
        using (var nested = TakeSave(takeSave, saveDir, out _)) nestedOk = nested != null;     // (a restore's import on the same thread)
        string stage = (string)stageName.Invoke(null, new object?[] { folder, "import", "" })!;
        Require(stage != (string)stageName.Invoke(null, new object?[] { folder, "import", "" })!, "Two staging names are the same");
        Directory.CreateDirectory(stage);
        File.WriteAllText(Path.Combine(stage, "SaveData.bin"), "first");
        staged.Set();
        second.Join();
        // another window: the player assembly loaded again (its own in-process table, so only the lock file can refuse it)
        var window = new AssemblyLoadContext("second-window").LoadFromAssemblyPath(player);
        var otherWindow = TakeSave(window.GetType("PcConvert.SaveLock", true)!.GetMethod("TryTake", new[] { typeof(string), typeof(string).MakeByRefType() })!, saveDir, out refusedWindow);
        if (otherWindow != null) { otherWindow.Dispose(); refusedWindow = null; }
        File.Move(Path.Combine(stage, "SaveData.bin"), Path.Combine(folder, "SaveData.bin"), true);
        Directory.Delete(stage);
    }
    Require(nestedOk, "A nested save-lock take on the holding thread was refused");
    Require(refusedThread != null && refusedThread.Contains("in another window"), "A second save operation (another thread) was let in: " + refusedThread);
    Require(refusedWindow != null && refusedWindow.Contains("in another window"), "A second save operation (another window) was let in: " + refusedWindow);
    Require(File.ReadAllText(Path.Combine(folder, "SaveData.bin")) == "first", "The save is not the first operation's");
    Require(Directory.GetDirectories(Path.GetDirectoryName(folder)!).Length == 1, "A staging folder was left beside the save folder");
    var again = TakeSave(takeSave, saveDir, out _);
    Require(again != null, "The save lock was not released");
    again?.Dispose();
    Pass("actual save lock: a second backup / import / restore (thread or window) refused with a message, own staging, released after use");
}

if (failures > 0) { Console.WriteLine(failures + " check(s) failed"); return 1; }
return 0;

public class NoWriter : DispatchProxy { protected override object? Invoke(MethodInfo? m, object?[]? a) => throw new NotSupportedException(); }
