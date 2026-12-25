// Lustre.Graft: Generated.cs - pairs the compiler-generated members of two assemblies.
// One copy for the player's first-run conversion (Lustre.Player) and the developers' edit layer tools
// (tools/editlayer): change it here, never in a second copy.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using AsmResolver.DotNet;
using AsmResolver.DotNet.Code.Cil;
using AsmResolver.DotNet.Signatures;
using AsmResolver.PE.DotNet.Cil;

namespace Lustre.Graft;

// Compiler-generated members whose names differ between the dump (Cpp2IL) and the player (uDPR compiled by Unity): the numbers in
// <X>d__N, <>c__DisplayClassN_M, <P>b__N_M, <P>g__F|N_M count members in source order, and the restored source orders and counts
// them differently. What does carry over: the parent method's name (<P>), a closure's captured-variable field names, signatures,
// and the body (what it calls, reads, the strings it uses). Matched per outer type, one to one:
//   types   <>c by name; <P>d__N by P (several for one P - overloads - in order of N); <>c__DisplayClass by its field-name set (and
//           field types), ties in order of N_M
//   methods in matched types by name, except lambdas/local functions <P>b__.. / <P>g__F|..: same P (and F), same signature, ties by
//           body similarity (the multiset of callees, fields and strings, generated names left out), a match needing a clear lead
// The renames apply to type names (Universe.Find, Lookup.Key) and to method references (Mapper.Method), so a spliced parent body
// that builds the closure and passes its lambda reaches the player's versions too.
sealed class GeneratedMap
{
    public readonly Dictionary<string, string> TypeNames = new(); // source full name -> player full name
    public readonly Dictionary<MethodDefinition, MethodDefinition> Methods = new(); // source -> player
    // (2026-12-01) <>c's cached delegates: (source type full name, "<>9__N_M") -> the player's "<>9__N'_M'", through the lambda match
    public readonly Dictionary<(string, string), string> FieldRenames = new();
    public int TypesMatched, MethodsMatched, Ambiguous;
    // (2026-12-04) where each generated member comes from (Anchors.cs): pairs are made per creating method first, and two members
    // different methods make are never each other's. PokemonStatusWazaItem's two Setup overloads each build a {wazaNo} closure:
    // by name and fields alone the game's 14_0 (made by Setup(PokemonParam,..)) went to the player's 14_0 (made by its
    // Setup(WazaNo,..)), and the spliced Setup(WazaNo) built the other overload's closure and ran its lambda.
    // GRAFT_NO_ANCHORS=1 pairs as before (to measure; graft paircheck still checks).
    public readonly Anchors SourceAnchors, TargetAnchors;
    static readonly bool UseAnchors = Environment.GetEnvironmentVariable("GRAFT_NO_ANCHORS") == null;

    // a source member and a player member: made by the same ordinary method (the anchors' roots: the path below it may differ
    // where IL2CPP inlined a small lambda or local function - GiftContentsPanel's DelaySetup iterator is created right in the
    // game's Setup), by different ones (and one module has the other's creating method, so it is no method the port renamed or
    // re-signed), or not known
    public Provenance Compare(IMemberDefinition source, IMemberDefinition target)
    {
        var a = SourceRoot(source);
        var b = TargetRoot(target);
        if (a == null || b == null) return Provenance.Unknown;
        if (a == b) return Provenance.Same;
        return TargetAnchors.OrdinaryKeys.Contains(a) || SourceAnchors.OrdinaryKeys.Contains(b) ? Provenance.Different : Provenance.Unknown;
    }

    string? SourceRoot(IMemberDefinition member) => member switch { TypeDefinition t => SourceAnchors.Of(t), MethodDefinition m => SourceAnchors.Of(m), _ => null } is { } a ? Anchors.Root(a) : null;
    string? TargetRoot(IMemberDefinition member) => member switch { TypeDefinition t => TargetAnchors.Of(t), MethodDefinition m => TargetAnchors.Of(m), _ => null } is { } a ? Anchors.Root(a) : null;

    bool Crossed(IMemberDefinition source, IMemberDefinition target) => UseAnchors && Compare(source, target) == Provenance.Different;

    static bool IsGenerated(string name) => name.Contains('<');

    // "<Parent>b__12_3" -> ("Parent", "b", ""); "<Parent>g__Local|5_0" -> ("Parent", "g", "Local"); "<Parent>d__7" -> ("Parent", "d", "")
    static (string parent, string kind, string local)? Parse(string name)
    {
        if (!name.StartsWith('<'))
            return null;
        // (2026-12-02) a generated member of a generated member - a local function's iterator <<P>g__F|N_M>d - closes at the
        // '>' matching the first '<'; its parent is the local function <P>g__F without the renumbered |N_M
        var close = -1;
        for (int i = 0, depth = 0; i < name.Length; i++)
            if (name[i] == '<') depth++;
            else if (name[i] == '>' && --depth == 0) { close = i; break; }
        if (close < 0 || close + 1 >= name.Length)
            return null;
        var parent = name[1..close];
        // a plain name needs something after its kind letter ("<>c" is no generated member); the iterator of a local function
        // ends right at it (<<P>g__F|N_M>d, no ordinal of its own)
        if (close + 2 >= name.Length && !parent.StartsWith('<'))
            return null;
        if (parent.StartsWith('<') && parent.LastIndexOf('|') is var pipe and > 0)
            parent = parent[..pipe];
        var kind = name[close + 1].ToString();
        var local = "";
        if (kind == "g")
        {
            var bar = name.IndexOf('|', close);
            local = bar > close + 4 ? name[(close + 4)..bar] : "";
        }
        return (parent, kind, local);
    }

    static int Order(string name)
    {
        // the numbers after the last "__": "12_3" -> 12*1000+3 (only to order ties)
        var i = name.LastIndexOf("__", StringComparison.Ordinal);
        if (i < 0) return 0;
        var digits = new string(name[(i + 2)..].Where(c => char.IsDigit(c) || c == '_').ToArray()).Split('_', StringSplitOptions.RemoveEmptyEntries);
        var n = 0;
        foreach (var d in digits.Take(2))
            n = n * 1000 + (int.TryParse(d, out var v) ? v : 0);
        return n;
    }

    public GeneratedMap(ModuleDefinition source, ModuleDefinition target)
    {
        var targetTypes = target.GetAllTypes().ToDictionary(t => t.FullName, t => t);
        var sourceTypes = source.GetAllTypes().ToList();
        SourceAnchors = new Anchors(source);
        TargetAnchors = new Anchors(target);
        // outer (non-generated) source types present in the player: their generated nested types, recursively
        var pending = new Queue<(TypeDefinition s, TypeDefinition t)>();
        foreach (var s in sourceTypes.Where(t => !IsGenerated(t.Name!)))
            if (targetTypes.TryGetValue(s.FullName, out var t))
                pending.Enqueue((s, t));
        var visited = new HashSet<TypeDefinition>();
        while (pending.Count > 0)
        {
            var (s, t) = pending.Dequeue();
            if (!visited.Add(s))
                continue;
            foreach (var (ns, nt) in MatchNested(s, t))
            {
                if (Environment.GetEnvironmentVariable("GRAFT_TRACE_GENERATED") is { } traceFilter && ns.FullName.Contains(traceFilter))
                    Console.Error.WriteLine($"generated {ns.FullName} -> {nt.FullName}");
                TypeNames[ns.FullName] = nt.FullName;
                TypesMatched++;
                pending.Enqueue((ns, nt));
            }
        }
        // types matched by name too (generated types whose names agree) count for the renames applied to signatures
        Lookup.Rename = TypeNames;
        Lookup.SourceModule = source;
        foreach (var s in sourceTypes)
        {
            var tName = TypeNames.GetValueOrDefault(s.FullName) ?? s.FullName;
            if (!targetTypes.TryGetValue(tName, out var t))
                continue;
            MatchMethods(s, t);
        }
        UseSites(sourceTypes, targetTypes);
        Leftovers(sourceTypes, targetTypes);
        CachedDelegateFields(sourceTypes, targetTypes);
    }

    // (2026-12-02) lambdas the body comparison cannot tell apart (IL2CPP inlined what the player's lambdas call - eight
    // Poketch button handlers of 300+ instructions against 4; LightStone's x => x.IsActive twins): a parent method paired with
    // its player twin creates its delegates in the same order. The k-th delegate creation (ldftn of a generated lambda +
    // newobj of the delegate type + the call that takes it) in our parent pairs with the k-th in the player's when the two
    // sequences have the same length and the same delegate types and consumers at every position, every lambda already paired
    // sits at its twin's position, and each new pair has the same parent, kind and signature. Anything else: no pairs.
    void UseSites(List<TypeDefinition> sourceTypes, Dictionary<string, TypeDefinition> targetTypes)
    {
        var takenAll = new HashSet<MethodDefinition>(Methods.Values);
        foreach (var s in sourceTypes)
        {
            var tName = TypeNames.GetValueOrDefault(s.FullName) ?? s.FullName;
            if (!targetTypes.TryGetValue(tName, out var t)) continue;
            foreach (var parent in s.Methods.Where(m => m.CilMethodBody != null))
            {
                var twin = Methods.GetValueOrDefault(parent)
                    ?? (IsGenerated(parent.Name!) ? null : Lookup.Method(t, parent.Name!, parent.Signature!, parent.GenericParameters.Count));
                if (twin?.CilMethodBody == null) continue;
                var ours = Creations(parent);
                var theirs = Creations(twin);
                if (Environment.GetEnvironmentVariable("GRAFT_TRACE_CREATIONS") is { } creationFilter && parent.Name!.ToString().Contains(creationFilter))
                    Console.Error.WriteLine($"creations {s.FullName}::{parent.Name}\n  ours:   {string.Join(" | ", ours.Select(c => c.lambda.Name + " " + c.consumer))}\n  theirs: {string.Join(" | ", theirs.Select(c => c.lambda.Name + " " + c.consumer))}");
                if (ours.Count == 0 || ours.Count != theirs.Count || !ours.Zip(theirs).All(p => p.First.consumer == p.Second.consumer)) continue;
                var pairs = new Dictionary<MethodDefinition, MethodDefinition>();
                var ok = true;
                foreach (var ((a, _), (b, _)) in ours.Zip(theirs))
                {
                    if (Methods.TryGetValue(a, out var known)) { ok &= known == b; continue; }
                    if (pairs.TryGetValue(a, out var earlier)) { ok &= earlier == b; continue; }
                    if (takenAll.Contains(b) || pairs.ContainsValue(b) || Parse(a.Name!) is not { } pa || Parse(b.Name!) is not { } pb
                        || pa.parent != pb.parent || pa.kind != pb.kind || pa.local != pb.local || SigKey(a) != SigKey(b)
                        || a.IsStatic != b.IsStatic || a.DeclaringType!.FullName is var ad && (TypeNames.GetValueOrDefault(ad) ?? ad) != b.DeclaringType!.FullName
                        || Crossed(a, b))
                    { ok = false; break; }
                    pairs[a] = b;
                }
                // the dump's block order is not the source's (Cpp2IL lays blocks out as the native code does): a position pairing the
                // bodies contradict - another lambda of the set strictly closer to ours, or to theirs - is no proof (GMSController
                // OnFinishedTradeDemo creates its b__26_2 before b__26_1 where the player creates b__39_1 before b__39_2)
                ok &= pairs.All(p => pairs.Values.All(o => o == p.Value || Similarity(p.Key, o) <= Similarity(p.Key, p.Value))
                                     && pairs.Keys.All(o => o == p.Key || Similarity(o, p.Value) <= Similarity(p.Key, p.Value)));
                if (!ok) continue;
                foreach (var (a, b) in pairs)
                {
                    if (Environment.GetEnvironmentVariable("GRAFT_TRACE_USESITE") != null)
                        Console.Error.WriteLine($"usesite {a.DeclaringType!.FullName}::{a.Name} -> {b.Name} (in {parent.Name})");
                    Methods[a] = b; takenAll.Add(b); MethodsMatched++;
                }
            }
        }
    }

    // (2026-12-05, gap-pairing r2) what every rule above leaves unpaired, over the whole module, to a fixpoint: a pair made by one
    // rule can settle another's tie. Each rule pairs only what is unique or provably equivalent, never across creating methods
    // (Crossed). Viewer.CreateLoadMenu (the debug viewer: one field and one battle Pokemon menu built alike, lambdas renumbered
    // 46_N -> 52_M in another order) is the case. GRAFT_NO_LEFTOVERS=1 skips it (to measure).
    public int LeftoverMatched;
    void Leftovers(List<TypeDefinition> sourceTypes, Dictionary<string, TypeDefinition> targetTypes)
    {
        if (Environment.GetEnvironmentVariable("GRAFT_NO_LEFTOVERS") != null) return;
        var taken = new HashSet<MethodDefinition>(Methods.Values);
        taken.UnionWith(MergedTaken);
        var typePairs = sourceTypes.Select(s => (s, t: targetTypes.GetValueOrDefault(TypeNames.GetValueOrDefault(s.FullName) ?? s.FullName)))
            .Where(p => p.t != null).Select(p => (p.s, t: p.t!)).ToList();
        for (var round = 0; round < 8; round++)
        {
            var before = Methods.Count;
            foreach (var (s, t) in typePairs) SiteGaps(s, t, taken);
            foreach (var (s, t) in typePairs)
                foreach (var key in s.Methods.Where(m => !Methods.ContainsKey(m) && Parse(m.Name!) is { kind: "b" or "g" })
                             .Select(m => Parse(m.Name!)!.Value).Distinct().ToList())
                {
                    var ours = s.Methods.Where(m => Parse(m.Name!) is { } p && p == key).ToList();
                    var candidates = t.Methods.Where(x => Parse(x.Name!) is { } p && p == key).ToList();
                    var had = Methods.Count;
                    DeepPairs(ours, candidates, taken);
                    IdenticalClasses(ours, candidates, taken);
                    DeepOrder(ours, candidates, taken);
                    TwinElimination(ours, candidates, taken);
                    LeftoverMatched += Methods.Count - had;
                }
            if (Methods.Count == before) break;
        }
    }

    void Pair(MethodDefinition a, MethodDefinition b, HashSet<MethodDefinition> taken, string rule)
    {
        if (Environment.GetEnvironmentVariable("GRAFT_TRACE_LEFTOVER") != null)
            Console.Error.WriteLine($"{rule} {a.DeclaringType!.FullName}::{a.Name} -> {b.Name}");
        Methods[a] = b; taken.Add(b); MethodsMatched++;
    }

    // (a) creation sites. In a parent paired with its twin, the delegate creations (ldftn) of ordinary named methods and of lambdas
    // already paired are fixed points; per lane (the class the lambdas live in: the dump moves the <>c cached-delegate creations to
    // cold blocks at the end, the instance ones stay in place) the fixed points must form the very same sequence on both sides.
    // Between two consecutive fixed points, the unpaired lambdas of the lane pair by position when both gaps are equally long and
    // agree at every position in signature, parent, kind and class, and no other lambda of the parent's gaps is closer in body to
    // either side of a pair. CreateLoadMenu: OnRequestCharacter, [46_10, 46_11], OnRequestFieldPokemon on our side;
    // OnRequestCharacter, [52_1, 52_2], OnRequestFieldPokemon on the player's (selected => OnSelectPokemonChanged(selected, 0)
    // and its battle twin (selected, 1) differ only by the inlined constant - the place tells them apart).
    void SiteGaps(TypeDefinition s, TypeDefinition t, HashSet<MethodDefinition> taken)
    {
        foreach (var parent in s.Methods.Where(m => m.CilMethodBody != null))
        {
            var twin = Methods.GetValueOrDefault(parent)
                ?? (IsGenerated(parent.Name!) ? null : Lookup.Method(t, parent.Name!, parent.Signature!, parent.GenericParameters.Count));
            if (twin?.CilMethodBody == null) continue;
            var ours = Ftns(parent); var theirs = Ftns(twin);
            if (ours == null || theirs == null) continue;
            var gapO = ours.Where(m => IsLambda(m) && !Methods.ContainsKey(m)).ToList();
            var gapT = theirs.Where(m => IsLambda(m) && !taken.Contains(m)).ToList();
            if (gapO.Count == 0 || gapT.Count == 0) continue;
            var proposed = new Dictionary<MethodDefinition, MethodDefinition?>();
            var conflicted = new HashSet<MethodDefinition>();   // proposed two targets: none, for the rest of this scan
            foreach (var lane in gapO.Select(m => LaneO(m)).Distinct().ToList())
            {
                bool GapO(MethodDefinition m) => IsLambda(m) && !Methods.ContainsKey(m);
                bool GapT(MethodDefinition m) => IsLambda(m) && !taken.Contains(m);
                // (a named method's delegate made twice in a row with nothing between counts once: the dump unswitches loops -
                // CreateLoadMenu's cave loop on groupMenu == null makes OnRequestField's delegate in both copies)
                List<MethodDefinition> Collapse(IEnumerable<MethodDefinition> seq, Func<MethodDefinition, bool> gap)
                {
                    var list = new List<MethodDefinition>();
                    foreach (var m in seq)
                        if (gap(m) || IsLambda(m) || list.Count == 0 || list[^1] != m) list.Add(m);
                    return list;
                }
                var seqO = Collapse(ours.Where(m => !IsLambda(m) || LaneO(m) == lane), GapO);
                var seqT = Collapse(theirs.Where(m => !IsLambda(m) || m.DeclaringType!.FullName == lane), GapT);
                var anchorsO = seqO.Where(m => !GapO(m)).Select(m => IsLambda(m) ? "p:" + Methods[m].FullName : Named(m, true)).ToList();
                var anchorsT = seqT.Where(m => !GapT(m)).Select(m => IsLambda(m) ? "p:" + m.FullName : Named(m, false)).ToList();
                if (Environment.GetEnvironmentVariable("GRAFT_TRACE_SITEGAP") is { } sgFilter && parent.Name!.ToString().Contains(sgFilter))
                    Console.Error.WriteLine($"sitegap-lane {parent.Name} {lane}\n  ours:   {string.Join(" ", seqO.Select(m => GapO(m) ? "?" + m.Name : IsLambda(m) ? Methods[m].Name : m.Name))}\n  theirs: {string.Join(" ", seqT.Select(m => GapT(m) ? "?" + m.Name : m.Name))}");
                if (!anchorsO.SequenceEqual(anchorsT)) continue;
                List<List<MethodDefinition>> Gaps(List<MethodDefinition> seq, Func<MethodDefinition, bool> gap)
                {
                    var list = new List<List<MethodDefinition>> { new() };
                    foreach (var m in seq) { if (gap(m)) list[^1].Add(m); else list.Add(new()); }
                    return list;
                }
                foreach (var (go, gt) in Gaps(seqO, GapO).Zip(Gaps(seqT, GapT)))
                {
                    if (go.Count == 0 || go.Count != gt.Count) continue;
                    if (!go.Zip(gt).All(p => Parse(p.First.Name!) is { } pa && Parse(p.Second.Name!) is { } pb && pa == pb
                            && SigKey(p.First) == SigKey(p.Second) && p.First.IsStatic == p.Second.IsStatic && !Crossed(p.First, p.Second)))
                        continue;
                    foreach (var (a, b) in go.Zip(gt))
                    {
                        if (conflicted.Contains(a)) continue;
                        if (proposed.TryGetValue(a, out var earlier) && earlier != b) { proposed[a] = null; conflicted.Add(a); }   // created twice, two places: none
                        else proposed[a] = b;
                    }
                }
            }
            var pairs = proposed.Where(p => p.Value != null).Select(p => (a: p.Key, b: p.Value!)).ToList();
            pairs = pairs.Where(p => pairs.Count(q => q.b == p.b) == 1).ToList();
            // (shallow and deep: the deep features carry the constants - UgFatherHealing's ChangeState lambdas store state 3 / 4
            // where the player's call ChangeState(3) / (4))
            double Sim(MethodDefinition x, MethodDefinition y) => Math.Max(Similarity(x, y), Dice(DeepFeatures(x), DeepFeatures(y)));
            foreach (var (a, b) in pairs)
            {
                var own = Sim(a, b);
                if (pairs.Any(q => q.b != b && SigKey(q.b) == SigKey(a) && (Sim(a, q.b) > own || Sim(q.a, b) > own))) continue;
                if (Methods.ContainsKey(a) || taken.Contains(b)) continue;
                Pair(a, b, taken, "sitegap");
            }
        }

        string LaneO(MethodDefinition m) => TypeNames.GetValueOrDefault(m.DeclaringType!.FullName) ?? m.DeclaringType!.FullName;
        string Named(MethodDefinition m, bool source) => "n:" + (source ? LaneO(m) : m.DeclaringType!.FullName) + "::" + m.Name + "/" + m.Signature!.ParameterTypes.Count;
    }

    static bool IsLambda(MethodDefinition m) => Parse(m.Name!) is { kind: "b" or "g" };

    // the methods a body makes delegates of (ldftn / ldvirtftn), in code order; null when one is not a definition of this module
    static List<MethodDefinition>? Ftns(MethodDefinition method)
    {
        var list = new List<MethodDefinition>();
        foreach (var i in method.CilMethodBody!.Instructions)
            if (i.OpCode.Code is CilCode.Ldftn or CilCode.Ldvirtftn)
            {
                if (i.Operand is not MethodDefinition d) return null;
                list.Add(d);
            }
        return list;
    }

    // (b) identical bodies. Ours left unpaired in one (parent, kind, local, signature) bucket that have the very same body form a
    // class, and so do the player's; a class of ours pairs with a class of theirs of the same size when the two are each other's
    // best match by body (shallow or deep) with a lead >= 0.2 over every other class on both sides: any one-to-one assignment
    // inside is then the same splice (eight `__ => "<a menu text>"` of CreateLoadMenu, 46_6/12/15/... -> 52_3/6/10/...);
    // in name order.
    void IdenticalClasses(List<MethodDefinition> ours, List<MethodDefinition> candidates, HashSet<MethodDefinition> taken)
    {
        foreach (var sig in ours.Where(a => !Methods.ContainsKey(a)).GroupBy(SigKey).ToList())
        {
            var A = sig.GroupBy(Canon).Select(g => g.OrderBy(m => Order(m.Name!)).ToList()).ToList();
            var B = candidates.Where(b => !taken.Contains(b) && SigKey(b) == sig.Key).GroupBy(Canon)
                .Select(g => g.OrderBy(m => Order(m.Name!)).ToList()).ToList();
            double Sc(List<MethodDefinition> x, List<MethodDefinition> y) => Math.Max(Similarity(x[0], y[0]),
                Math.Max(Dice(DeepFeatures(x[0]), DeepFeatures(y[0])), Dice(DeepFeatures(x[0], 0, true), DeepFeatures(y[0], 0, true))));
            foreach (var x in A.Where(c => c.Count > 1).ToList())
            {
                var best = B.OrderByDescending(y => Sc(x, y)).FirstOrDefault();
                if (best == null || best.Count != x.Count) continue;
                var own = Sc(x, best);
                if (own < 0.5 || B.Any(y => y != best && Sc(x, y) > own - 0.2) || A.Any(o => o != x && Sc(o, best) > own - 0.2)) continue;
                if (x.Zip(best).Any(p => Crossed(p.First, p.Second))) continue;
                foreach (var (a, b) in x.Zip(best)) Pair(a, b, taken, "identical");
                B.Remove(best);
            }
        }
    }

    // a body as text: instructions without nops and jumps to the very next one, operands spelled out, plus the locals' types
    static string Canon(MethodDefinition m)
    {
        if (m.CilMethodBody is not { } body) return "";
        var code = body.Instructions;
        var parts = new List<string>();
        for (var i = 0; i < code.Count; i++)
        {
            var x = code[i];
            if (x.OpCode.Code == CilCode.Nop) continue;
            if (x.OpCode.Code is CilCode.Br or CilCode.Br_S && x.Operand is ICilLabel l && i + 1 < code.Count && l.Offset == code[i + 1].Offset) continue;
            parts.Add(x.OpCode.Mnemonic + " " + (x.Operand is ICilLabel lb ? "@" + lb.Offset : x.Operand?.ToString()));
        }
        return string.Join("\n", parts) + "|" + string.Join(",", body.LocalVariables.Select(v => v.VariableType.FullName));
    }

    // (c) source order with the deep comparison, where the parent's numbering lines up: at least two pairs of the group already,
    // all in the same order on both sides (CreateCameraMenu 48_0..4,6,8,10 -> 54_0..4,6,8,10); then as many of ours as of theirs
    // left in a signature bucket pair in order when each scores >= 0.3 (a lone pair >= 0.5) and no other is better by 0.1, and
    // the order stays the same (the clearColorR / G / B setters 48_5/7/9 -> 54_5/7/9, which the dump's struct copy ties).
    void DeepOrder(List<MethodDefinition> ours, List<MethodDefinition> candidates, HashSet<MethodDefinition> taken)
    {
        var established = ours.Where(a => Methods.TryGetValue(a, out var b) && candidates.Contains(b)).Select(a => (a, b: Methods[a])).ToList();
        static bool Monotonic(IEnumerable<(MethodDefinition a, MethodDefinition b)> ps)
        {
            var l = ps.OrderBy(p => Order(p.a.Name!)).Select(p => Order(p.b.Name!)).ToList();
            return l.Zip(l.Skip(1)).All(z => z.First < z.Second);
        }
        if (established.Count < 2 || !Monotonic(established)) return;
        foreach (var sig in ours.Where(a => !Methods.ContainsKey(a)).GroupBy(SigKey).ToList())
        {
            var mine = sig.OrderBy(m => Order(m.Name!)).ToList();
            var free = candidates.Where(b => !taken.Contains(b) && SigKey(b) == sig.Key).OrderBy(m => Order(m.Name!)).ToList();
            if (mine.Count != free.Count) continue;
            double D(MethodDefinition a, MethodDefinition b) => Dice(DeepFeatures(a, 0, true), DeepFeatures(b, 0, true));
            var zip = mine.Zip(free).Select(p => (a: p.First, b: p.Second)).ToList();
            if (!zip.All(p => D(p.a, p.b) is var own && own >= (mine.Count == 1 ? 0.5 : 0.3) && free.All(o => D(p.a, o) <= own + 0.1)
                              && !Crossed(p.a, p.b)) || !Monotonic(established.Concat(zip))) continue;
            foreach (var (a, b) in zip) { Pair(a, b, taken, "deeporder"); established.Add((a, b)); }
        }
    }

    // (d) twins by elimination. A lambda of ours with twins - the same body but for integer constants and which field of a type it
    // uses - all paired but it, whose partners are twins of the player's the same way, a class of the same size with exactly one
    // left: that one (CreateLoadMenu's battle-menu 46_31 = the field-menu 46_13 but _battlePokemonMenu / 1, paired 46_13 -> 52_4;
    // 52_4's twin left is 52_26 = OnShinyColorChanged(selected, 1)).
    void TwinElimination(List<MethodDefinition> ours, List<MethodDefinition> candidates, HashSet<MethodDefinition> taken)
    {
        foreach (var a in ours.Where(a => !Methods.ContainsKey(a)).ToList())
        {
            var shapeA = Shape(a);
            var classA = ours.Where(o => SigKey(o) == SigKey(a) && Shape(o) == shapeA).ToList();
            if (classA.Count < 2 || classA.Count(o => !Methods.ContainsKey(o)) != 1) continue;
            var partners = classA.Where(o => o != a).Select(o => Methods[o]).ToList();
            if (!partners.All(candidates.Contains)) continue;
            var shapeB = Shape(partners[0]);
            if (!partners.All(p => Shape(p) == shapeB)) continue;
            var classB = candidates.Where(c => SigKey(c) == SigKey(a) && Shape(c) == shapeB).ToList();
            var left = classB.Where(c => !taken.Contains(c)).ToList();
            if (classB.Count != classA.Count || left.Count != 1 || !partners.All(classB.Contains) || Crossed(a, left[0])) continue;
            Pair(a, left[0], taken, "twin");
        }
    }

    static string Shape(MethodDefinition m)
    {
        var list = new List<string>();
        if (m.CilMethodBody == null) return "";
        foreach (var i in m.CilMethodBody.Instructions)
        {
            if (i.IsLdcI4() || i.OpCode.Code == CilCode.Ldc_I8) continue;
            if (i.Operand is MemberReference { IsField: true } or FieldDefinition && i.Operand is IFieldDescriptor f)
            { if (!ValueTypeField(f)) list.Add("ft:" + Normalise(f.Signature?.FieldType.FullName ?? "")); continue; }
            list.AddRange(Features1(i));
        }
        return string.Join(" ", list.OrderBy(x => x, StringComparer.Ordinal));
    }

    // the delegate creations of a body: (the generated lambda, its delegate type + the method the delegate is passed to)
    static List<(MethodDefinition lambda, string consumer)> Creations(MethodDefinition method)
    {
        var list = new List<(MethodDefinition, string)>();
        var code = method.CilMethodBody!.Instructions;
        for (var i = 0; i < code.Count; i++)
        {
            if (code[i].OpCode.Code is not (CilCode.Ldftn or CilCode.Ldvirtftn)) continue;
            if (code[i].Operand is not MethodDefinition lambda || Parse(lambda.Name!) is not { kind: "b" or "g" }) return new();   // a generic or foreign one: give up
            var ctor = i + 1 < code.Count && code[i + 1].OpCode.Code == CilCode.Newobj && code[i + 1].Operand is IMethodDescriptor c ? Normalise(c.DeclaringType!.FullName) : "?";
            // the consumer: the first call (or field store) after the creation - after the store into a <>9__N delegate cache
            // (renumbered, on the way to the real consumer), and, where the delegate goes into a local first (the dump's code
            // always does), after that local's next load along the code's unconditional jumps
            var body = method.CilMethodBody!;
            CilInstruction? next = null;
            CilLocalVariable? held = null;   // the local the delegate went into, until it is loaded again
            for (int j = i + 2, steps = 0; j < code.Count && next == null && steps < 5000; steps++)
            {
                var x = code[j];
                if (x.OpCode.Code is CilCode.Br or CilCode.Br_S && x.Operand is ICilLabel { Offset: var target })
                {
                    j = code.ToList().FindIndex(y => y.Offset == target);   // follow the jump (a cached-delegate join sits before the creation)
                    if (j < 0) break;
                    continue;
                }
                if (held == null && x.IsStloc()) held = x.GetLocalVariable(body.LocalVariables);
                else if (held != null && x.IsLdloc() && x.GetLocalVariable(body.LocalVariables) == held) held = null;
                else if (held == null && (x.OpCode.Code is CilCode.Call or CilCode.Callvirt or CilCode.Newobj or CilCode.Ret
                    || x.OpCode.Code is CilCode.Stfld or CilCode.Stsfld && x.Operand is IFieldDescriptor cache && !((string)cache.Name!.ToString()).StartsWith("<>9__")))
                    next = x;
                j++;
            }
            var consumer = next?.Operand is IMethodDescriptor callee ? Normalise(callee.DeclaringType?.FullName ?? "") + "::" + (string)callee.Name!.ToString()
                : next?.Operand is IFieldDescriptor f ? "f:" + Normalise((string)f.Name!.ToString()) : next?.OpCode.Code.ToString() ?? "?";
            list.Add((lambda, ctor + " -> " + consumer));
        }
        return list;
    }

    // <>9__N_M caches the delegate of the lambda <P>b__N_M: its player name follows that lambda's match
    void CachedDelegateFields(List<TypeDefinition> sourceTypes, Dictionary<string, TypeDefinition> targetTypes)
    {
        // (2026-12-02) and a closure's (<>c__DisplayClass): its cached delegates <>9__K of its own lambdas <P>b__K
        foreach (var s in sourceTypes.Where(t => t.Name == "<>c" || IsDisplayClass(t)))
        {
            if (!TypeNames.TryGetValue(s.FullName, out var tName) || !targetTypes.TryGetValue(tName, out var t)) continue;
            foreach (var field in s.Fields)
            {
                var name = (string)field.Name!.ToString();
                if (!name.StartsWith("<>9__")) continue;
                var suffix = name["<>9__".Length..];
                var lambda = s.Methods.FirstOrDefault(m => ((string)m.Name!.ToString()).EndsWith(">b__" + suffix));
                if (lambda == null || !Methods.TryGetValue(lambda, out var mapped)) continue;
                var mappedName = (string)mapped.Name!.ToString();
                var at = mappedName.LastIndexOf(">b__", StringComparison.Ordinal);
                if (at < 0) continue;
                var targetField = "<>9__" + mappedName[(at + 4)..];
                if (t.Fields.Any(f => f.Name == targetField)) FieldRenames[(s.FullName, name)] = targetField;
            }
        }
    }

    IEnumerable<(TypeDefinition, TypeDefinition)> MatchNested(TypeDefinition s, TypeDefinition t)
    {
        var sGen = s.NestedTypes.Where(n => IsGenerated(n.Name!)).ToList();
        var tGen = t.NestedTypes.Where(n => IsGenerated(n.Name!)).ToList();
        var taken = new HashSet<TypeDefinition>();
        // (2026-12-04) closures and iterators per creating method first: ours and the player's made by one method pair among
        // themselves by the rules of Core (so the siblings _0/_1 of one method stay together); the rest - creator unknown on a side,
        // or no counterpart made by the same method - afterwards, never with a member a different method makes
        // (what a method's part leaves of ours unpaired stays so: the rest has the others - creator unknown, or no counterpart -
        // against all the player's left, as before)
        var doneRoots = new HashSet<string>();
        var paired = new HashSet<TypeDefinition>();
        if (UseAnchors)
            foreach (var byCreator in sGen.Where(n => (IsDisplayClass(n) || Parse(n.Name!) is { kind: "d" }) && SourceRoot(n) != null)
                         .GroupBy(n => SourceRoot(n)!).ToList())
            {
                // (one whose creator is not known may be this method's as well)
                var theirs = tGen.Where(x => !taken.Contains(x) && (TargetRoot(x) == byCreator.Key
                    || TargetRoot(x) == null && (IsDisplayClass(x) || Parse(x.Name!) is { kind: "d" }))).ToList();
                if (!theirs.Any(x => TargetRoot(x) == byCreator.Key)) continue;
                doneRoots.Add(byCreator.Key);
                foreach (var pair in Core(s, t, byCreator.ToList(), theirs, taken, true).ToList())
                {
                    sGen.Remove(pair.Item1); paired.Add(pair.Item1);
                    yield return pair;
                }
            }
        bool Done(string? root) => root != null && doneRoots.Contains(root);
        var restS = sGen.Where(n => !((IsDisplayClass(n) || Parse(n.Name!) is { kind: "d" }) && Done(SourceRoot(n)))).ToList();
        foreach (var pair in Core(s, t, restS, tGen, taken, true))
        {
            paired.Add(pair.Item1);
            yield return pair;
        }
        foreach (var pair in MergedClosures(s, tGen, taken))
        {
            paired.Add(pair.Item1);
            yield return pair;
        }
        foreach (var pair in CacheShapeClosures(s.NestedTypes.Where(n => IsGenerated(n.Name!) && !paired.Contains(n)).ToList(), tGen, taken))
            yield return pair;
    }

    // (2026-12-05, gap-pairing) after every other rule (MergedClosures included: a merge explains a cache difference better)
    IEnumerable<(TypeDefinition, TypeDefinition)> CacheShapeClosures(List<TypeDefinition> sGen, List<TypeDefinition> tGen, HashSet<TypeDefinition> taken)
    {
        if (Environment.GetEnvironmentVariable("GRAFT_NO_CACHESHAPE") != null) yield break;
    // (2026-12-05, gap-pairing) the two compilers cache different sets of delegates in a closure: the game's put a lambda that
        // uses only `this` on the outer class, uDPR's into the closure with one more <>9__N cache (DigFossilController.OnUpdate's
        // <>c__DisplayClass72_0 {StartResult, StoneBoxResult, <>4__this, 3 caches} vs the player's 70_0 with 4 caches). Still unpaired
        // closures pair by their captured fields (names and types, the caches left out) + their lambdas' parents, unique on both
        // sides (one of ours, one of theirs per key) and Fit; their lambdas then pair by name / signature / body as in any pair.
        // GRAFT_NO_CACHESHAPE=1 skips it (to measure).
        foreach (var group in sGen.Where(n => n.Name!.ToString().StartsWith("<>c__DisplayClass"))
                     .GroupBy(x => CapturedShape(x) + "|" + Parents(x)).ToList())
        {
            if (Parents(group.First()).Length == 0 || CapturedShape(group.First()).Length == 0) continue;
            var candidates = tGen.Where(x => !taken.Contains(x) && x.Name!.ToString().StartsWith("<>c__DisplayClass")
                                             && CapturedShape(x) + "|" + Parents(x) == group.Key).ToList();
            var ours = group.ToList();
            if (ours.Count != 1 || candidates.Count != 1) continue;
            var (a, b) = (ours[0], candidates[0]);
            if (Crossed(a, b)) continue;
            if (Environment.GetEnvironmentVariable("GRAFT_TRACE_DEEP") != null)
                Console.Error.WriteLine($"cacheshape {a.FullName} -> {b.Name}");
            taken.Add(b);
            yield return (a, b);
        }
        // (2026-12-05) a closure of a parent our port edits captures more: uDPR-port fields beside the game's (UgOpcManager /
        // ColiseumOpcManager / UnionOpcManager.CreateCharacter: + pcLook, pcL, onLoaded). Ours pairs with the player's when every
        // captured field of ours (name and type) is one of theirs, the lambda parents agree, and the match is unique both ways (one
        // candidate superset for ours, no other of ours fits that candidate). Our bodies only touch fields the player's has.
        var left = sGen.Where(n => n.Name!.ToString().StartsWith("<>c__DisplayClass") && !TypeNames.ContainsKey(n.FullName)
                                   && !taken.Contains(n) && CapturedShape(n).Length > 0 && Parents(n).Length > 0).ToList();
        bool Fits(TypeDefinition a, TypeDefinition b) => Parents(a) == Parents(b) && CapturedSet(a) is var x && CapturedSet(b) is var y
            && x.IsProperSubsetOf(y);
        var supers = tGen.Where(x => !taken.Contains(x) && x.Name!.ToString().StartsWith("<>c__DisplayClass")).ToList();
        foreach (var a in left.ToList())
        {
            var fit = supers.Where(b => !taken.Contains(b) && Fits(a, b)).ToList();
            if (fit.Count != 1 || left.Count(o => o != a && Fits(o, fit[0])) > 0 || Crossed(a, fit[0])) continue;
            if (Environment.GetEnvironmentVariable("GRAFT_TRACE_DEEP") != null)
                Console.Error.WriteLine($"supershape {a.FullName} -> {fit[0].Name}");
            taken.Add(fit[0]);
            yield return (a, fit[0]);
        }
    }


    // the pairing rules of MatchNested over a part of the nested types (sGen loses what pairs, taken gains the player's side); in
    // the last part (`last`) a group that does not pair counts as ambiguous
    IEnumerable<(TypeDefinition, TypeDefinition)> Core(TypeDefinition s, TypeDefinition t, List<TypeDefinition> sGen, List<TypeDefinition> tGen,
        HashSet<TypeDefinition> taken, bool last)
    {
        // (2026-12-04) no rule pairs members different methods make
        bool Fit(IEnumerable<(TypeDefinition a, TypeDefinition b)> pairs) => pairs.All(p => !Crossed(p.a, p.b) && LinksAgree(p.a, p.b));
        // same name (<>c, and any whose numbering happens to agree) - but only when the shape agrees too
        foreach (var n in sGen.ToList())
        {
            var same = tGen.FirstOrDefault(x => x.Name == n.Name && !taken.Contains(x));
            // (2026-12-01) <>c - one per class - by name alone: its cached-delegate fields <>9__N_M carry the renumbered ordinals,
            // mapped afterwards through their lambdas (CachedDelegateFields)
            // (2026-12-02) a closure only when its fields' types and its lambdas' parents agree as well: the player's
            // <>c__DisplayClass341_0 (ModelRotate, iPtrObj:ObjectEntity) is not our 341_0 (ParticleMovePosition, iPtrObj:BtlvEffectInstance)
            if (same != null && (n.Name == "<>c" || FieldNames(n) == FieldNames(same)
                    && (!n.Name!.ToString().StartsWith("<>c__DisplayClass") || FieldShape(n) == FieldShape(same) && Parents(n) == Parents(same)))
                && Fit([(n, same)]))
            {
                taken.Add(same);
                sGen.Remove(n);
                yield return (n, same);
            }
        }
        // iterators/async: by parent name, ties in order
        foreach (var group in sGen.Where(n => Parse(n.Name!) is { kind: "d" }).GroupBy(n => Parse(n.Name!)!.Value.parent).ToList())
        {
            var candidates = tGen.Where(x => !taken.Contains(x) && Parse(x.Name!) is { kind: "d" } p && p.parent == group.Key)
                .OrderBy(x => Order(x.Name!)).ToList();
            var ours = group.OrderBy(x => Order(x.Name!)).ToList();
            if (candidates.Count != ours.Count || !Fit(ours.Zip(candidates)))
                continue;
            foreach (var (a, b) in ours.Zip(candidates))
            {
                taken.Add(b);
                sGen.Remove(a);
                yield return (a, b);
            }
        }
        // closures: first by captured fields AND the parent methods their lambdas name (<Parent>b__..: survives renumbering;
        // many closures of one class capture the same fields), ties in order; the rest by captured fields alone, as before
        var closureSet = new HashSet<TypeDefinition>();
        var closurePairs = new List<(TypeDefinition, TypeDefinition)>();
        foreach (var group in sGen.Where(n => n.Name!.ToString().StartsWith("<>c__DisplayClass")).GroupBy(x => FieldShape(x) + "|" + Parents(x)).ToList())
        {
            var candidates = tGen.Where(x => !taken.Contains(x) && x.Name!.ToString().StartsWith("<>c__DisplayClass") && FieldShape(x) + "|" + Parents(x) == group.Key)
                .OrderBy(x => Order(x.Name!)).ToList();
            var ours = group.OrderBy(x => Order(x.Name!)).ToList();
            if (Parents(ours[0]).Length == 0 || candidates.Count != ours.Count || !Fit(ours.Zip(candidates))) continue;
            foreach (var (a, b) in ours.Zip(candidates))
            {
                taken.Add(b); closureSet.Add(a);
                closurePairs.Add((a, b));
                yield return (a, b);
            }
        }
        // (2026-12-01) uDPR renamed captured locals (iPtrPoke -> pokeModel): closures still unmatched pair by their lambdas' parents
        // and the field TYPES alone, one to one per group, each field mapped to the one of its type (types unique in both)
        // (2026-12-02) the lambdas' parent names identify a closure well enough on their own: a pair unique on both sides by field
        // types + parents matches even when another closure of the type has our field names (iPtrObj:BtlvEffectInstance in
        // ParticleMovePosition vs our DprParticleMultiplyColorSet's, whose player twin calls it `particle`)
        var renamedSet = new HashSet<TypeDefinition>();
        foreach (var group in sGen.Where(n => n.Name!.ToString().StartsWith("<>c__DisplayClass") && !closureSet.Contains(n))
                     .GroupBy(x => TypeShape(x) + "|" + Parents(x)).ToList())
        {
            if (Parents(group.First()).Length == 0) continue;
            var candidates = tGen.Where(x => !taken.Contains(x) && x.Name!.ToString().StartsWith("<>c__DisplayClass") && TypeShape(x) + "|" + Parents(x) == group.Key).ToList();
            var ours = group.ToList();
            if (ours.Count != 1 || candidates.Count != 1) continue;
            var (a, b) = (ours[0], candidates[0]);
            var renames = FieldsByType(a, b);
            if (renames == null || !Fit([(a, b)])) continue;
            foreach (var (from, to) in renames) if (from != to) FieldRenames[(a.FullName, from)] = to;
            taken.Add(b); closureSet.Add(a); renamedSet.Add(a);
            closurePairs.Add((a, b));
            yield return (a, b);
        }
        // (2026-12-02) an enclosing closure with no lambda of its own (captured by a nested one through CS$<>8__locals1): paired
        // through the nested pair's field of that type - the two closure types the matched pair points at - when field types agree
        foreach (var (a, b) in closurePairs.ToList())
            foreach (var field in a.Fields)
            {
                if (s.NestedTypes.FirstOrDefault(n => n.FullName == field.Signature!.FieldType.FullName) is not { } inner
                    || !sGen.Contains(inner) || closureSet.Contains(inner)) continue;
                var twinName = b.Fields.Where(f => f.Name == field.Name).Select(f => f.Signature!.FieldType.FullName).FirstOrDefault();
                var twin = t.NestedTypes.FirstOrDefault(n => n.FullName == twinName);
                if (twin == null || taken.Contains(twin) || TypeShape(inner) != TypeShape(twin) || !Fit([(inner, (TypeDefinition)twin)])) continue;
                var renames = FieldsByType(inner, twin);
                if (renames == null) continue;
                foreach (var (from, to) in renames) if (from != to) FieldRenames[(inner.FullName, from)] = to;
                taken.Add(twin); closureSet.Add(inner);
                closurePairs.Add((inner, (TypeDefinition)twin));
                yield return (inner, twin);
            }
        foreach (var group in sGen.Where(n => n.Name!.ToString().StartsWith("<>c__DisplayClass") && !closureSet.Contains(n)).GroupBy(FieldShape).ToList())
        {
            var candidates = tGen.Where(x => !taken.Contains(x) && x.Name!.ToString().StartsWith("<>c__DisplayClass") && FieldShape(x) == group.Key)
                .OrderBy(x => Order(x.Name!)).ToList();
            var ours = group.OrderBy(x => Order(x.Name!)).ToList();
            if (candidates.Count != ours.Count || !Fit(ours.Zip(candidates)))
            {
                if (last) Ambiguous += ours.Count;
                continue;
            }
            foreach (var (a, b) in ours.Zip(candidates))
            {
                taken.Add(b);
                yield return (a, b);
            }
        }
    }

    IEnumerable<(TypeDefinition, TypeDefinition)> MergedClosures(TypeDefinition s, List<TypeDefinition> tGen, HashSet<TypeDefinition> taken)
    {
        // (2026-12-02) closures the player's compiler merged: uDPR's source declares the captured locals of nested scopes in one
        // scope (decompiled code hoists declarations), so where the game has <>c__DisplayClass17_0 {file, drawType, setter} and
        // 17_1 {assetPath, CS$<>8__locals1 -> 17_0} the player has one 16_0 {file, assetPath, drawType, setter}. Every one of our
        // closures whose lambdas the player's closure has (same names: a parent's lambdas are counted across all its closures,
        // and same signatures), with the closures they reach through CS$<>8__locals links, all map to it when their captured
        // fields together are its fields (by name, or one to one by type where uDPR renamed them). The link fields and cached
        // delegates (<>9__N) the player's type lacks are added to it (Mapper.Field); the members must be spliced together
        // (Universe.Groups).
        var leftT = tGen.Where(x => IsDisplayClass(x) && !taken.Contains(x)).ToList();
        var leftS = s.NestedTypes.Where(n => IsDisplayClass(n) && !TypeNames.ContainsKey(n.FullName)).ToList();
        foreach (var p in leftT)
        {
            List<TypeDefinition>? merged = null;
            // first by the lambdas' very names (where the numbering agrees: two closures of one shape, each with its lambda), then
            // by parent and signature
            foreach (var byName in new[] { true, false })
                if ((merged = TryMerge(p, byName)) != null) break;
            if (merged == null) continue;
            foreach (var m in merged) { Merged[m] = p; leftS.Remove(m); }
            taken.Add(p);
            foreach (var m in merged) yield return (m, p);
        }

        List<TypeDefinition>? TryMerge(TypeDefinition p, bool byName)
        {
            var lambdasOf = (TypeDefinition x) => x.Methods.Where(m => Parse(m.Name!) is { kind: "b" or "g" }).ToList();
            bool Fits(MethodDefinition m) => p.Methods.Any(q => Parse(q.Name!) is { } pq && Parse(m.Name!) is { } pm
                && pq.parent == pm.parent && pq.kind == pm.kind && pq.local == pm.local && SigKey(q) == SigKey(m) && (!byName || q.Name == m.Name));
            var members = leftS.Where(x => !Merged.ContainsKey(x) && lambdasOf(x).Count > 0 && lambdasOf(x).All(Fits) && !Crossed(x, p)).ToList();
            if (members.Count == 0) return null;
            for (var grown = true; grown;)
            {
                grown = false;
                foreach (var m in members.ToList())
                    foreach (var link in m.Fields.Where(f => f.Name!.ToString().StartsWith("CS$<>8__locals")))
                        if (leftS.FirstOrDefault(x => x.FullName == link.Signature!.FieldType.FullName) is { } outer && !members.Contains(outer)
                            && !Merged.ContainsKey(outer) && lambdasOf(outer).All(Fits) && !Crossed(outer, p))
                        { members.Add(outer); grown = true; }
            }
            var ours = members.SelectMany(m => m.Fields.Where(f => !LinkOrCache(f.Name!)).Select(f => (Owner: m, Field: f))).ToList();
            var theirs = p.Fields.Where(f => !LinkOrCache(f.Name!)).ToList();
            if (ours.Count != theirs.Count || ours.Select(o => o.Field.Name!.ToString()).Distinct().Count() != ours.Count) return null;
            string Shape(FieldDefinition f) => Normalise(f.Signature!.FieldType.FullName);
            var renames = new List<(TypeDefinition, string, string)>();
            var sameNames = ours.All(o => theirs.Any(t2 => t2.Name == o.Field.Name && Shape(t2) == Shape(o.Field)));
            if (!sameNames)
            {
                if (ours.GroupBy(o => Shape(o.Field)).Any(g => g.Count() != 1) || theirs.GroupBy(Shape).Any(g => g.Count() != 1)) return null;
                var paired = ours.Select(o => (o, t2: theirs.FirstOrDefault(t2 => Shape(t2) == Shape(o.Field)))).ToList();
                if (paired.Any(x => x.t2 == null)) return null;
                foreach (var (o, t2) in paired)
                    if (o.Field.Name != t2!.Name) renames.Add((o.Owner, o.Field.Name!.ToString(), t2.Name!.ToString()));
            }
            // the player's lambdas must all be ours, one to one (a player closure with more lambdas holds code the dump does not
            // have here): per signature in source order, similarity not against it
            var ourLambdas = members.SelectMany(lambdasOf).ToList();
            var theirLambdas = lambdasOf(p);
            if (ourLambdas.Count != theirLambdas.Count) return null;
            var pairs = new List<(MethodDefinition, MethodDefinition)>();
            foreach (var bySig in ourLambdas.GroupBy(m => (Parse(m.Name!)!.Value.parent, Parse(m.Name!)!.Value.kind, Parse(m.Name!)!.Value.local, SigKey(m))))
            {
                var mine = bySig.OrderBy(m => Order(m.Name!)).ToList();
                var pool = theirLambdas.Where(q => Parse(q.Name!) is { } pq && (pq.parent, pq.kind, pq.local, SigKey(q)) == bySig.Key)
                    .OrderBy(q => Order(q.Name!)).ToList();
                if (pool.Count != mine.Count) return null;
                if (byName) pool = mine.Select(m => pool.First(q => q.Name == m.Name)).ToList();
                else if (mine.Count > 1 && !mine.Zip(pool).All(x => Similarity(x.First, x.Second) is var own
                        && pool.All(o => Similarity(x.First, o) <= own + 0.1)))
                    return null;
                pairs.AddRange(mine.Zip(pool));
            }
            foreach (var (owner, from, to) in renames) FieldRenames[(owner.FullName, from)] = to;
            foreach (var (a, b) in pairs) { Methods[a] = b; MergedTaken.Add(b); }
            return members;
        }
    }

    static bool IsDisplayClass(TypeDefinition t) => t.Name!.ToString().StartsWith("<>c__DisplayClass");
    static bool LinkOrCache(string name) => name.StartsWith("CS$<>8__locals") || name.StartsWith("<>9__");
    // our closures mapped many to one onto a closure the player's compiler merged (MatchNested), source -> player
    public readonly Dictionary<TypeDefinition, TypeDefinition> Merged = new();
    readonly HashSet<MethodDefinition> MergedTaken = new();

    // the parent methods named by a closure's lambdas / local functions (<Parent>b__N_M, <Parent>g__F|N_M), sorted
    static string Parents(TypeDefinition t) => string.Join(",", t.Methods.Select(m => m.Name!.ToString())
        .Where(n => n.StartsWith('<') && n.IndexOf('>') > 1).Select(n => n[1..n.IndexOf('>')]).Distinct().OrderBy(n => n, StringComparer.Ordinal));

    // (2026-12-02) a closure's cached delegate <>9__N carries its lambda's ordinal, which the two compilers number differently:
    // the name without it (CachedDelegateFields maps it through the lambda's match)
    static string FieldName(FieldDefinition f) => f.Name!.ToString() is var n && n.StartsWith("<>9__") ? "<>9__" : n;

    // (2026-12-05, gap-pairing r2) two closures linked (CS$<>8__localsN) to outer closures that capture nothing in common are not
    // one closure: the game's Viewer.AddInstanceItem <>c__DisplayClass62_4 {indices, indices2, CS$<>8__locals4 -> 62_3 {settingMenu}}
    // took the player's 63_4 {indices, indices2, CS$<>8__locals4 -> 63_0 {fieldCharacterEntity, playable, ...}} by its field names
    // (the link's number happened to agree) where its twin is 63_3 (62_3 + 62_4 merged) and 63_4's is our 62_5 (-> 62_0). Refused
    // only when both sides link and no linked pair shares the type of a captured field (links, caches and <>4__this left out;
    // by type: uDPR renames captured locals, DprModelParticlePlay value -> macro; a merged or superset outer closure still shares).
    static bool LinksAgree(TypeDefinition a, TypeDefinition b)
    {
        if (!IsDisplayClass(a) || !IsDisplayClass(b)) return true;
        List<HashSet<string>> Outer(TypeDefinition t) => t.Fields.Where(f => f.Name!.ToString().StartsWith("CS$<>8__locals"))
            .Select(f => t.DeclaringType?.NestedTypes.FirstOrDefault(n => n.FullName == f.Signature!.FieldType.FullName))
            .Where(d => d != null).Select(d => d!.Fields.Where(f => !LinkOrCache(f.Name!.ToString()) && f.Name != "<>4__this")
                .Select(f => Normalise(f.Signature!.FieldType.FullName)).ToHashSet()).ToList();
        var x = Outer(a); var y = Outer(b);
        if (x.Count == 0 || y.Count == 0 || x.All(o => o.Count == 0) || y.All(o => o.Count == 0)) return true;
        return x.Any(o => y.Any(q => o.Overlaps(q)));
    }

    // the captured fields only (FieldShape without the <>9__N delegate caches)
    static string CapturedShape(TypeDefinition t) => string.Join(",", t.Fields.Where(f => !f.Name!.ToString().StartsWith("<>9__"))
        .Select(f => FieldName(f) + ":" + Normalise(f.Signature!.FieldType.FullName)).OrderBy(n => n, StringComparer.Ordinal).ToList());

    static HashSet<string> CapturedSet(TypeDefinition t) => t.Fields.Where(f => !f.Name!.ToString().StartsWith("<>9__"))
        .Select(f => FieldName(f) + ":" + Normalise(f.Signature!.FieldType.FullName)).ToHashSet();

    static string FieldNames(TypeDefinition t) => string.Join(",", t.Fields.Select(FieldName).OrderBy(n => n, StringComparer.Ordinal).ToList());

    // field names and (generated names normalised) types
    static string FieldShape(TypeDefinition t) => string.Join(",", t.Fields
        .Select(f => FieldName(f) + ":" + Normalise(f.Signature!.FieldType.FullName)).OrderBy(n => n, StringComparer.Ordinal).ToList());

    // the field types alone (names left out), sorted
    static string TypeShape(TypeDefinition t) => string.Join(",", t.Fields
        .Select(f => Normalise(f.Signature!.FieldType.FullName)).OrderBy(n => n, StringComparer.Ordinal).ToList());

    // source field name -> target field name by type, when every type occurs once in each; null otherwise
    static List<(string, string)>? FieldsByType(TypeDefinition a, TypeDefinition b)
    {
        var aBy = a.Fields.GroupBy(f => Normalise(f.Signature!.FieldType.FullName)).ToList();
        var bBy = b.Fields.GroupBy(f => Normalise(f.Signature!.FieldType.FullName)).ToDictionary(g => g.Key, g => g.ToList());
        var result = new List<(string, string)>();
        foreach (var g in aBy)
        {
            if (g.Count() != 1 || !bBy.TryGetValue(g.Key, out var match) || match.Count != 1) return null;
            result.Add(((string)g.First().Name!.ToString(), (string)match[0].Name!.ToString()));
        }
        return result;
    }

    static string Normalise(string name) => System.Text.RegularExpressions.Regex.Replace(name, @"<[^>]*>[a-z]__[A-Za-z0-9_|]*", "<gen>");

    void MatchMethods(TypeDefinition s, TypeDefinition t)
    {
        var taken = new HashSet<MethodDefinition>();
        var lambdas = new List<MethodDefinition>();
        taken.UnionWith(MergedTaken);
        foreach (var m in s.Methods)
        {
            if (Methods.ContainsKey(m)) { MethodsMatched++; continue; }   // merged closures' lambdas, paired in MatchNested
            var exact = Lookup.Method(t, m.Name!, m.Signature!, m.GenericParameters.Count);
            if (exact != null && !IsGenerated(m.Name!))
                continue; // the ordinary lookup finds it
            // (2026-12-01) inside a matched closure (<>c__DisplayClass) a lambda named <P>b__K / <P>g__F|K - no _M part - counts
            // within that closure: the same name is the same lambda
            var closureLocal = exact != null && ((string)s.Name!.ToString()).StartsWith("<>c__DisplayClass")
                && Parse(m.Name!) is { kind: "b" or "g" } && !((string)m.Name!.ToString())[(((string)m.Name!.ToString()).LastIndexOf("__", StringComparison.Ordinal) + 2)..].Contains('_');
            // (2026-12-02) ... unless the body says otherwise: the K count across all the parent's closures, so one closure's b__2
            // is the player's b__4 when the player numbers two more lambdas before it (UIWazaManage.OnUpdate)
            if (closureLocal && t.Methods.Any(o => o != exact && Parse(o.Name!) is { } po && Parse(m.Name!) is { } pm && po.parent == pm.parent
                    && po.kind == pm.kind && SigKey(o) == SigKey(m) && Similarity(m, o) > Similarity(m, exact!)))
                closureLocal = false;
            if (exact != null && (Parse(m.Name!) is not { kind: "b" or "g" } || closureLocal))
            {
                Methods[m] = exact;
                taken.Add(exact);
                MethodsMatched++;
                continue;
            }
            if (Parse(m.Name!) is { kind: "b" or "g" })
                lambdas.Add(m);
        }
        // lambdas / local functions: same parent (and local name), same signature; ties by body similarity
        foreach (var group in lambdas.GroupBy(m => (Parse(m.Name!)!.Value.parent, Parse(m.Name!)!.Value.kind, Parse(m.Name!)!.Value.local)))
        {
            var candidates = t.Methods.Where(x => !taken.Contains(x) && Parse(x.Name!) is { } p && p.parent == group.Key.parent
                                                  && p.kind == group.Key.kind && p.local == group.Key.local).ToList();
            var ours = group.ToList();
            // (2026-12-04) per creating method first (the anchors' roots, Compare): ours and the player's that one method makes, by
            // the rules below among themselves; then the rest (a pair two different methods make is undone below)
            // (what a method's part leaves of ours unpaired stays so: the rest has the others - creator unknown, or no counterpart -
            // against all the player's left, as before)
            var doneRoots = new HashSet<string>();
            IEnumerable<(List<MethodDefinition> mine, string? root)> Parts(List<MethodDefinition> bucket, string sigKey)
            {
                doneRoots.Clear();
                if (UseAnchors)
                    foreach (var byRoot in bucket.Where(m => SourceRoot(m) != null).GroupBy(m => SourceRoot(m)!).ToList())
                        if (candidates.Any(c => !taken.Contains(c) && SigKey(c) == sigKey && TargetRoot(c) == byRoot.Key))   // (else: the rest)
                        {
                            doneRoots.Add(byRoot.Key);
                            yield return (byRoot.Where(m => !Methods.ContainsKey(m)).ToList(), byRoot.Key);
                        }
                yield return (bucket.Where(m => !Methods.ContainsKey(m) && !(SourceRoot(m) is { } r && doneRoots.Contains(r))).ToList(), null);
            }
            // signature buckets
            foreach (var sig in ours.GroupBy(m => SigKey(m)))
            foreach (var (partMine, root) in Parts(sig.ToList(), sig.Key))
            {
                if (Environment.GetEnvironmentVariable("GRAFT_TRACE_SIM") is { } simFilter && sig.Any(m => m.DeclaringType!.FullName.Contains(simFilter)))
                    foreach (var a in partMine)
                        foreach (var b in candidates.Where(c => SigKey(c) == sig.Key))
                            Console.Error.WriteLine($"sim {a.Name} ~ {b.Name} = {Similarity(a, b):F2}  [{string.Join(" ", Features(a))}] [{string.Join(" ", Features(b))}]");
                // (a candidate whose creator is not known may be this method's as well)
                var pool = candidates.Where(c => !taken.Contains(c) && SigKey(c) == sig.Key && (root == null || TargetRoot(c) is null || TargetRoot(c) == root)).ToList();
                var mine = partMine;
                if (mine.Count == 0) continue;
                if (pool.Count == 0)
                    continue;
                if (mine.Count == 1 && pool.Count == 1)
                {
                    Methods[mine[0]] = pool[0];
                    taken.Add(pool[0]);
                    MethodsMatched++;
                    continue;
                }
                // (2026-12-02) as many of ours as of theirs, and similarity no reason against it: in source order (the ordinals
                // shift between the two compilers, their order within one parent does not) - two lambdas whose bodies differ only by
                // what the dump inlined (<.ctor>b__17_0 / _1 set m_translationOffset / m_rotationOffset where the player calls the
                // setters) pair by position
                var free = pool.Where(b => !taken.Contains(b)).OrderBy(b => Order(b.Name!)).ToList();
                if (mine.Count > 1 && free.Count == mine.Count)
                {
                    var ordered = mine.OrderBy(m => Order(m.Name!)).ToList();
                    var fits = ordered.Zip(free).All(p => Similarity(p.First, p.Second) is var own && own >= 0.3
                        && free.All(o => Similarity(p.First, o) <= own + 0.1));
                    if (fits)
                    {
                        foreach (var (a, b) in ordered.Zip(free))
                        {
                            if (Environment.GetEnvironmentVariable("GRAFT_TRACE_ORDER") != null)
                                Console.Error.WriteLine($"order {a.DeclaringType!.FullName}::{a.Name} -> {b.Name} own {Similarity(a, b):F2} best-other {free.Where(o => o != b).Select(o => Similarity(a, o)).DefaultIfEmpty(0).Max():F2}");
                            Methods[a] = b; taken.Add(b); MethodsMatched++;
                        }
                        continue;
                    }
                }
                // (2026-12-02) a lambda whose player twin keeps its very name, and whose body is at least as close to it as to any
                // other candidate: two identical bodies (`x => x.Order` twice, b__469_1 / b__470_1) tie on similarity, and the
                // name, unchanged where the numbering agrees, decides
                foreach (var a in mine.ToList())
                {
                    if (pool.FirstOrDefault(b => b.Name == a.Name && !taken.Contains(b)) is not { } same) continue;
                    var own = Similarity(a, same);
                    // a tie decides by name only for <P>b__N_M names (N, the parent's ordinal in its class, agreeing says the
                    // numbering lines up there); a closure's own <P>b__K counts across all the parent's closures and shifts
                    var name = (string)a.Name!.ToString();
                    var aligned = name[(name.LastIndexOf("__", StringComparison.Ordinal) + 2)..].Contains('_');
                    if (own < 0.5 || pool.Any(b => b != same && !taken.Contains(b) && (aligned ? Similarity(a, b) > own : Similarity(a, b) >= own))) continue;
                    Methods[a] = same;
                    taken.Add(same);
                    mine.Remove(a);
                    MethodsMatched++;
                }
                if (mine.Count == 1 && pool.Count(b => !taken.Contains(b)) == 1)
                {
                    var last = pool.First(b => !taken.Contains(b));
                    if (Similarity(mine[0], last) >= 0.5) { Methods[mine[0]] = last; taken.Add(last); MethodsMatched++; }
                    continue;
                }
                // several: best body similarity first, each needing a clear lead over its runner-up
                var scored = (from a in mine from b in pool select (a, b, score: Similarity(a, b))).OrderByDescending(x => x.score).ToList();
                var usedA = new HashSet<MethodDefinition>();
                foreach (var (a, b, score) in scored)
                {
                    if (usedA.Contains(a) || taken.Contains(b))
                        continue;
                    var runnerUp = scored.Where(x => x.a == a && x.b != b && !taken.Contains(x.b)).Select(x => x.score).DefaultIfEmpty(0).Max();
                    if (score < 0.5 || score - runnerUp < 0.1)
                    {
                        Ambiguous++;
                        usedA.Add(a);
                        continue;
                    }
                    Methods[a] = b;
                    usedA.Add(a);
                    taken.Add(b);
                    MethodsMatched++;
                }
                // (2026-12-02) one of ours and one of theirs left in the bucket after the rest paired: each other's
                var leftMine = mine.Where(a => !Methods.ContainsKey(a)).ToList();
                var leftPool = pool.Where(b => !taken.Contains(b)).ToList();
                if (leftMine.Count == 1 && leftPool.Count == 1 && mine.Count > 1)
                {
                    Methods[leftMine[0]] = leftPool[0];
                    taken.Add(leftPool[0]);
                    MethodsMatched++;
                    Ambiguous--;
                }
            }
            // (2026-12-02) the one lambda / local function of its parent (and local name) on both sides, left unpaired because uDPR
            // wrote an enum as its underlying type (FieldConnector's local CheckWallDir returns DIR in the game, int in the port):
            // the same values on the IL stack, so each other's when the signatures agree with enums read as their underlying types
            var ourLeft = ours.Where(a => !Methods.ContainsKey(a)).ToList();
            var theirLeft = candidates.Where(b => !taken.Contains(b)).ToList();
            if (ours.Count == 1 && ourLeft.Count == 1 && candidates.Count == 1 && theirLeft.Count == 1
                && SigKey(ourLeft[0]) != SigKey(theirLeft[0]) && LooseSigKey(ourLeft[0]) == LooseSigKey(theirLeft[0]))
            {
                Methods[ourLeft[0]] = theirLeft[0];
                taken.Add(theirLeft[0]);
                MethodsMatched++;
            }
            // (2026-12-04) a pair that two different methods make is no pair (left unpaired: its parent is not spliced either)
            foreach (var a in ours)
                if (Methods.TryGetValue(a, out var b) && Crossed(a, b))
                {
                    if (Environment.GetEnvironmentVariable("GRAFT_TRACE_CROSSED") != null)
                        Console.Error.WriteLine($"crossed {a.DeclaringType!.FullName}::{a.Name} -> {b.Name}: {SourceAnchors.Of(a)} vs {TargetAnchors.Of(b)}");
                    Methods.Remove(a); taken.Remove(b); MethodsMatched--; Ambiguous++;
                }
            DeepPairs(ours, candidates, taken);
        }
    }

    // (2026-12-05, gap-pairing) what the rules above leave unpaired in one (parent, kind, local) group, by a deeper body comparison:
    // DeepFeatures adds the integer constants the body loads and reads a direct call of a small ordinary method of the same assembly
    // as that method's own features (IL2CPP inlined DigFossilController.SetState into <ResultDirection>b__74_0 - our lambda stores
    // gameState = 3 where the player's calls SetState(3); `x => SetState(3)` and `x => SetState(5)` tie without the constants).
    // A pair needs the same signature, mutual best, a score >= 0.8 and a lead >= 0.2 over every other candidate on both sides,
    // and no different creating method (Crossed); anything less stays unpaired. GRAFT_NO_DEEP=1 skips it (to measure).
    static readonly bool UseDeep = Environment.GetEnvironmentVariable("GRAFT_NO_DEEP") == null;
    public int DeepMatched;
    // To a fixpoint: a pair made takes both out, and the lead is measured again among what is left (Viewer's
    // <Start>b__45_0 -> 51_0 = 0.86 was refused only because our 45_15, paired to 51_15 at 1.00 in the same pass, scored 0.67 against
    // 51_0). Then a second tier for what still ties: the deep features plus the value-type fields the body stores / loads (the
    // ViewerSettings clearColorR / G / B getters and setters differ only by Color.r / g / b, which the first tier leaves out because
    // the dump spells struct copies out member by member). The second tier runs only on what the first leaves, same thresholds.
    void DeepPairs(List<MethodDefinition> ours, List<MethodDefinition> candidates, HashSet<MethodDefinition> taken)
    {
        if (!UseDeep) return;
        for (var tier = 0; tier < 2; tier++)
            while (DeepPass(ours, candidates, taken, tier == 1)) tier = 0;
    }

    bool DeepPass(List<MethodDefinition> ours, List<MethodDefinition> candidates, HashSet<MethodDefinition> taken, bool valueFields)
    {
        var mine = ours.Where(a => !Methods.ContainsKey(a)).ToList();
        var pool = candidates.Where(b => !taken.Contains(b)).ToList();
        if (mine.Count == 0 || pool.Count == 0) return false;
        var score = new Dictionary<(MethodDefinition, MethodDefinition), double>();
        foreach (var a in mine) foreach (var b in pool)
            if (SigKey(a) == SigKey(b)) score[(a, b)] = Dice(DeepFeatures(a, 0, valueFields), DeepFeatures(b, 0, valueFields));
        double S(MethodDefinition a, MethodDefinition b) => score.GetValueOrDefault((a, b), -1);
        if (Environment.GetEnvironmentVariable("GRAFT_TRACE_DEEPSCORE") is { } dsFilter)
            foreach (var ((a, b), v) in score)
                if (a.DeclaringType!.FullName.Contains(dsFilter))
                    Console.Error.WriteLine($"dscore{(valueFields ? "2" : "")} {a.Name} ~ {b.Name} = {v:F2} [{string.Join(" ", DeepFeatures(a, 0, valueFields))}] [{string.Join(" ", DeepFeatures(b, 0, valueFields))}]");
        var made = new List<(MethodDefinition, MethodDefinition)>();
        foreach (var a in mine)
        {
            var best = pool.OrderByDescending(b => S(a, b)).FirstOrDefault();
            if (best == null || S(a, best) < 0.8) continue;
            var own = S(a, best);
            if (pool.Any(o => o != best && S(a, o) > own - 0.2) || mine.Any(o => o != a && S(o, best) > own - 0.2)) continue;
            if (Crossed(a, best)) continue;
            made.Add((a, best));
        }
        // (each pair is mutual best with a lead over everything unpaired at the start of the pass, so the pairs of one pass are disjoint)
        foreach (var (a, best) in made)
        {
            if (Environment.GetEnvironmentVariable("GRAFT_TRACE_DEEP") != null)
                Console.Error.WriteLine($"deep{(valueFields ? "2" : "")} {a.DeclaringType!.FullName}::{a.Name} -> {best.Name} {S(a, best):F2}");
            Methods[a] = best; taken.Add(best); MethodsMatched++; DeepMatched++;
        }
        return made.Count > 0;
    }

    static double Dice(List<string> x, List<string> y)
    {
        if (x.Count + y.Count == 0) return 0;   // nothing to tell them apart: no proof
        var left = x.GroupBy(f => f).ToDictionary(g => g.Key, g => g.Count());
        var common = 0;
        foreach (var f in y)
            if (left.TryGetValue(f, out var n) && n > 0) { left[f] = n - 1; common++; }
        return 2.0 * common / (x.Count + y.Count);
    }

    static List<string> DeepFeatures(MethodDefinition m, int depth = 0, bool valueFields = false)
    {
        var list = new List<string>();
        if (m.CilMethodBody == null) return list;
        foreach (var i in m.CilMethodBody.Instructions)
        {
            if (i.IsLdcI4()) { list.Add("c:" + i.GetLdcI4Constant()); continue; }
            if (valueFields && i.OpCode.Code is CilCode.Stfld or CilCode.Ldfld or CilCode.Ldflda && i.Operand is IFieldDescriptor vf && ValueTypeField(vf))
            { list.Add((i.OpCode.Code == CilCode.Stfld ? "vst:" : "vld:") + Normalise(vf.DeclaringType?.FullName ?? "") + "::" + vf.Name); continue; }
            if (i.OpCode.Code == CilCode.Ldc_I8 && i.Operand is long l8) { list.Add("c:" + l8); continue; }
            if (depth == 0 && i.OpCode.Code is CilCode.Call or CilCode.Callvirt && i.Operand is MethodDefinition callee
                && callee.DeclaringModule == m.DeclaringModule && !callee.IsVirtual && !IsGenerated(callee.Name!)
                && TrivialAccessorField(callee) == null && callee.CilMethodBody is { } cb && cb.Instructions.Count <= 16)
            {
                list.AddRange(DeepFeatures(callee, 1, valueFields).Where(f => !f.StartsWith("c:")));
                continue;
            }
            list.AddRange(Features1(i));
        }
        return list;
    }

    static string LooseSigKey(MethodDefinition m) => (m.IsStatic ? "s:" : "i:") + Loose(m.Signature!.ReturnType, m) + "(" +
        string.Join(",", m.Signature.ParameterTypes.Select(p => Loose(p, m))) + ")";

    // an enum as its underlying type (only plain enum types; anything else as SigKey reads it)
    static string Loose(TypeSignature t, MethodDefinition m) =>
        t is TypeDefOrRefSignature { IsValueType: true } e && m.DeclaringModule?.RuntimeContext is { } context
            && e.Type.TryResolve(context, out var d) && d.IsEnum && d.GetEnumUnderlyingType() is { } u
            ? u.FullName : Normalise(Lookup.Key(t));

    static string SigKey(MethodDefinition m) => (m.IsStatic ? "s:" : "i:") + Normalise(Lookup.Key(m.Signature!.ReturnType)) + "(" +
        string.Join(",", m.Signature.ParameterTypes.Select(p => Normalise(Lookup.Key(p)))) + ")";

    // Dice coefficient over the multiset of what the body names: callees, fields, types created, strings
    static double Similarity(MethodDefinition a, MethodDefinition b)
    {
        var x = Features(a);
        var y = Features(b);
        // (2026-12-02) two bodies that name nothing (`x => !x`): nothing tells them apart, nothing against them
        if (x.Count + y.Count == 0)
            return 1;
        var common = 0;
        var left = x.GroupBy(f => f).ToDictionary(g => g.Key, g => g.Count());
        foreach (var f in y)
            if (left.TryGetValue(f, out var n) && n > 0)
            {
                left[f] = n - 1;
                common++;
            }
        return 2.0 * common / (x.Count + y.Count);
    }

    // keyed by the module the reference is read in and its full name: a source and a player method of the same name are two entries
    static readonly Dictionary<(ModuleDefinition? Module, string Name), IFieldDescriptor?> Accessors = new();
    internal static void ReleaseStatics() { Accessors.Clear(); Accessors.TrimExcess(); }

    // `get_X => this.f` / `set_X(v) => this.f = v` (ldarg.0; ldfld f; ret | ldarg.0; ldarg.1; stfld f; ret)
    static IFieldDescriptor? TrivialAccessorField(IMethodDescriptor method)
    {
        if (method.Name?.ToString() is not { } name || !(name.StartsWith("get_") || name.StartsWith("set_"))) return null;
        lock (Accessors)
        {
            var key = (method.ContextModule, method.FullName);
            if (Accessors.TryGetValue(key, out var known)) return known;
            IFieldDescriptor? field = null;
            try
            {
                if (method.ContextModule?.RuntimeContext is { } context && method.TryResolve(context, out var definition)
                    && definition.CilMethodBody is { } body)
                {
                    var code = body.Instructions.Where(i => i.OpCode.Code != CilCode.Nop).ToList();
                    if (code.Count == 3 && code[0].OpCode.Code == CilCode.Ldarg_0 && code[1].OpCode.Code == CilCode.Ldfld && code[2].OpCode.Code == CilCode.Ret
                        || code.Count == 4 && code[0].OpCode.Code == CilCode.Ldarg_0 && code[1].OpCode.Code == CilCode.Ldarg_1
                           && code[2].OpCode.Code == CilCode.Stfld && code[3].OpCode.Code == CilCode.Ret)
                        field = code[^2].Operand as IFieldDescriptor;
                }
            }
            catch { }
            Accessors[key] = field;
            return field;
        }
    }

    static bool ValueTypeField(IFieldDescriptor f)
    {
        try { return f.DeclaringType is { } owner && f.ContextModule?.RuntimeContext is { } context && owner.TryResolve(context, out var type) && type.IsValueType; }
        catch { return false; }
    }

    static List<string> Features(MethodDefinition m)
    {
        var list = new List<string>();
        if (m.CilMethodBody == null)
            return list;
        foreach (var i in m.CilMethodBody.Instructions)
            list.AddRange(Features1(i));
        return list;
    }

    static List<string> Features1(CilInstruction i)
    {
        var list = new List<string>();
        switch (i.Operand)
        {
            case string s: list.Add("str:" + s); break;
            // (a MemberReference is both a method and a field descriptor: a field reference names a field)
            case MemberReference { IsField: true } fieldReference:
                if (!ValueTypeField(fieldReference)) list.Add("f:" + Normalise(fieldReference.DeclaringType?.FullName ?? "") + "::" + fieldReference.Name);
                break;
            // (2026-12-02) a trivial getter or setter the dump's IL2CPP inlined: the field it reads or writes
            case IMethodDescriptor d when TrivialAccessorField(d) is { } accessed: list.Add("f:" + Normalise(accessed.DeclaringType?.FullName ?? "") + "::" + accessed.Name); break;
            case IMethodDescriptor d: list.Add("m:" + Normalise(d.DeclaringType?.FullName ?? "") + "::" + Normalise(d.Name ?? "")); break;
            // (2026-12-02) not the fields of a value type: the dump spells struct copies out member by member (Vector4.x .. w
            // where the player passes the Vector4), which says nothing about what the lambda does
            case IFieldDescriptor f when !ValueTypeField(f): list.Add("f:" + Normalise(f.DeclaringType?.FullName ?? "") + "::" + f.Name); break;
        }
        return list;
    }
}
