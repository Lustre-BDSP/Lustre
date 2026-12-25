// Lustre.Porter: part of the edit layer's porter, a library of the player's developer command --build-editlayer
// (tools/editlayer/devtools).
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Diagnostics;
using System.Text;
using System.Text.Json;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Lustre.Porter;

sealed class Line
{
    public string Text = ""; public bool IsReturn, HasReturn, InLambda, IsCondition; public List<string> Calls = new(); public SyntaxToken First, Last;
}

sealed class Unit
{
    public string Member, GraftKey, Norm, Header; public int Line; public bool IsIterator, IsStatic; public List<Line> Lines = new(); public SyntaxNode Decl, BodyNode;
}

sealed class Side
{
    public Dictionary<string, Unit> Units = new();
    public SyntaxNode Root;
    public Side(string text, CSharpParseOptions opts)
    {
        var tree = CSharpSyntaxTree.ParseText(text, opts);
        var root = tree.GetRoot(); Root = root;
        foreach (var m in root.DescendantNodes().OfType<MemberDeclarationSyntax>())
        {
            if (m is BaseNamespaceDeclarationSyntax or GlobalStatementSyntax) continue;
            int line = tree.GetLineSpan(m.Span).StartLinePosition.Line + 1;
            string path = TypePath(m, out var ns);
            string Prefix() => (ns.Length > 0 ? ns + "." : "") + path;
            void Add(string key, Unit u) { u.Decl ??= m; var k = key; int n = 0; while (Units.ContainsKey(k)) k = key + "#" + (++n); u.Line = line; Units[k] = u; }
            bool isStatic = m.Modifiers.Any(x => x.IsKind(SyntaxKind.StaticKeyword)) || m.Modifiers.Any(x => x.IsKind(SyntaxKind.ConstKeyword));
            switch (m)
            {
                case BaseMethodDeclarationSyntax bm:
                {
                    var name = bm switch
                    {
                        MethodDeclarationSyntax md => (md.ExplicitInterfaceSpecifier != null ? Side.LastName(md.ExplicitInterfaceSpecifier.Name) + "." : "") + md.Identifier.ValueText + (md.TypeParameterList != null ? "`" + md.TypeParameterList.Parameters.Count : ""),
                        ConstructorDeclarationSyntax => isStatic ? ".cctor" : ".ctor",
                        DestructorDeclarationSyntax => "Finalize",
                        OperatorDeclarationSyntax od => OperatorName(od),
                        ConversionOperatorDeclarationSyntax cv => cv.ImplicitOrExplicitKeyword.IsKind(SyntaxKind.ImplicitKeyword) ? "op_Implicit" : "op_Explicit",
                        _ => "?" };
                    var ps = bm.ParameterList.Parameters.Select(p => ParamName(p)).ToList();
                    var gk = Prefix() + "::" + name + "(" + string.Join(",", ps) + ")";
                    var u = Body((SyntaxNode)bm.Body ?? bm.ExpressionBody, gk, "method");
                    if (bm is ConstructorDeclarationSyntax cd && cd.Initializer != null) u.Norm = Norm(cd.Initializer) + " " + u.Norm;
                    u.Member = bm is ConstructorDeclarationSyntax ? "ctor" : "method"; u.Decl = bm;
                    u.IsIterator = bm.DescendantNodes().Any(n => n is YieldStatementSyntax);
                    Add(Prefix() + "::M:" + name + "(" + string.Join(",", ps) + ")", u);
                    break;
                }
                case BasePropertyDeclarationSyntax bp:
                {
                    string pname = (bp.ExplicitInterfaceSpecifier != null ? Side.LastName(bp.ExplicitInterfaceSpecifier.Name) + "." : "") + bp switch { PropertyDeclarationSyntax p => p.Identifier.ValueText, IndexerDeclarationSyntax => "Item", EventDeclarationSyntax e => e.Identifier.ValueText, _ => "?" };
                    var ip = bp is IndexerDeclarationSyntax ix ? ix.ParameterList.Parameters.Select(p => ParamName(p)).ToList() : null;
                    string Acc(string prefix) => Prefix() + "::" + (pname.Contains('.') ? pname[..(pname.LastIndexOf('.') + 1)] + prefix + pname[(pname.LastIndexOf('.') + 1)..] : prefix + pname) + (ip != null ? "(" + string.Join(",", ip) + ")" : pname.Contains('.') ? (prefix == "set_" ? "(?)" : "()") : "");
                    if (bp is PropertyDeclarationSyntax { ExpressionBody: { } eb })
                    {
                        var u = Body(eb, Acc("get_"), "get"); u.Member = "property"; Add(Acc("get_"), u);
                    }
                    else if (bp.AccessorList != null)
                    {
                        foreach (var acc in bp.AccessorList.Accessors)
                        {
                            var pre = acc.Keyword.Text switch { "get" => "get_", "set" => "set_", "add" => "add_", "remove" => "remove_", "init" => "set_", _ => acc.Keyword.Text + "_" };
                            var u = Body((SyntaxNode)acc.Body ?? acc.ExpressionBody, Acc(pre), pre);
                            u.Member = acc.Body == null && acc.ExpressionBody == null ? "auto_accessor" : "property"; u.Decl = acc;
                            if (u.Member == "auto_accessor") u.Norm = "auto";
                            u.IsIterator = acc.DescendantNodes().Any(n => n is YieldStatementSyntax);
                            Add(Acc(pre), u);
                        }
                    }
                    if (bp is PropertyDeclarationSyntax { Initializer: { } pinit })
                        Add(Prefix() + "::P:" + pname + "=init", new Unit { Member = "field", Norm = Norm(pinit), Header = Norm(bp.Type), IsStatic = isStatic });
                    break;
                }
                case FieldDeclarationSyntax fd:
                    foreach (var v in fd.Declaration.Variables)
                        Add(Prefix() + "::F:" + v.Identifier.Text, new Unit { Member = "field", Norm = v.Initializer == null ? "" : Norm(v.Initializer),
                            Header = Norm(fd.Declaration.Type) + " " + string.Join(" ", fd.Modifiers.Select(x => x.Text)), IsStatic = isStatic,
                            GraftKey = Prefix() + "::" + v.Identifier.ValueText });
                    break;
                case EventFieldDeclarationSyntax ef:
                    foreach (var v in ef.Declaration.Variables)
                        Add(Prefix() + "::E:" + v.Identifier.Text, new Unit { Member = "eventfield", Norm = v.Initializer == null ? "" : Norm(v.Initializer), Header = Norm(ef.Declaration.Type), IsStatic = isStatic,
                            GraftKey = Prefix() + "::" + v.Identifier.ValueText });
                    break;
                case EnumMemberDeclarationSyntax em:
                    Add(Prefix() + "::F:" + em.Identifier.Text, new Unit { Member = "enummember", Norm = em.EqualsValue == null ? "" : Norm(em.EqualsValue), GraftKey = Prefix() + "::" + em.Identifier.ValueText });
                    break;
                case BaseTypeDeclarationSyntax td:
                {
                    var tk = (ns.Length > 0 ? ns + "." : "") + (path.Length > 0 ? path + "." : "") + td.Identifier.Text + (td is TypeDeclarationSyntax { TypeParameterList: { } tp } ? "`" + tp.Parameters.Count : "");
                    Add(tk + "::T", new Unit { Member = "type", Norm = "type", GraftKey = tk });
                    break;
                }
                case DelegateDeclarationSyntax dd:
                {
                    var dk = (ns.Length > 0 ? ns + "." : "") + (path.Length > 0 ? path + "." : "") + dd.Identifier.Text + (dd.TypeParameterList != null ? "`" + dd.TypeParameterList.Parameters.Count : "");
                    Add(dk + "::T", new Unit { Member = "type", Norm = "type", GraftKey = dk });
                }
                    break;
            }
        }
    }

    // Type::Ns.IFace.Member(...) -> Type::IFace.Member(...)
    public static string ExplicitShort(string key)
    {
        int c = key.IndexOf("::"); if (c < 0) return null;
        var member = key[(c + 2)..]; int p = member.IndexOf('('); var head = p < 0 ? member : member[..p];
        var parts = head.Split('.'); if (parts.Length < 2) return null;
        return key[..(c + 2)] + parts[^2] + "." + parts[^1] + (p < 0 ? "" : member[p..]);
    }

    public static string LastName(NameSyntax n) => n switch { QualifiedNameSyntax q => q.Right.Identifier.ValueText, AliasQualifiedNameSyntax a => a.Name.Identifier.ValueText, SimpleNameSyntax s => s.Identifier.ValueText, _ => n.ToString() };

    static string TypePath(SyntaxNode m, out string ns)
    {
        var types = m.Ancestors().OfType<BaseTypeDeclarationSyntax>().Reverse()
            .Select(t => t.Identifier.Text + (t is TypeDeclarationSyntax { TypeParameterList: { } tp } ? "`" + tp.Parameters.Count : "")).ToList();
        ns = string.Join(".", m.Ancestors().OfType<BaseNamespaceDeclarationSyntax>().Reverse().Select(n => n.Name.ToString()));
        return string.Join(".", types);
    }

    static string OperatorName(OperatorDeclarationSyntax od)
    {
        int n = od.ParameterList.Parameters.Count;
        return od.OperatorToken.Text switch
        {
            "+" => n == 1 ? "op_UnaryPlus" : "op_Addition", "-" => n == 1 ? "op_UnaryNegation" : "op_Subtraction", "*" => "op_Multiply", "/" => "op_Division",
            "%" => "op_Modulus", "==" => "op_Equality", "!=" => "op_Inequality", "<" => "op_LessThan", ">" => "op_GreaterThan", "<=" => "op_LessThanOrEqual",
            ">=" => "op_GreaterThanOrEqual", "!" => "op_LogicalNot", "~" => "op_OnesComplement", "++" => "op_Increment", "--" => "op_Decrement",
            "&" => "op_BitwiseAnd", "|" => "op_BitwiseOr", "^" => "op_ExclusiveOr", "<<" => "op_LeftShift", ">>" => "op_RightShift",
            "true" => "op_True", "false" => "op_False", _ => "op_" + od.OperatorToken.Text };
    }

    // a parameter as graft's Keys.Of names it: the type's last metadata name, & for ref/out/in
    static string ParamName(ParameterSyntax p)
    {
        var t = TypeName(p.Type);
        if (p.Modifiers.Any(x => x.IsKind(SyntaxKind.RefKeyword) || x.IsKind(SyntaxKind.OutKeyword) || x.IsKind(SyntaxKind.InKeyword))) t += "&";
        return t;
    }

    public static string TypeName(TypeSyntax t) => t switch
    {
        null => "?",
        PredefinedTypeSyntax pt => pt.Keyword.Text switch
        {
            "int" => "Int32", "uint" => "UInt32", "short" => "Int16", "ushort" => "UInt16", "long" => "Int64", "ulong" => "UInt64", "byte" => "Byte",
            "sbyte" => "SByte", "float" => "Single", "double" => "Double", "bool" => "Boolean", "char" => "Char", "string" => "String",
            "object" => "Object", "decimal" => "Decimal", "void" => "Void", _ => pt.Keyword.Text },
        NullableTypeSyntax => "Nullable`1",
        ArrayTypeSyntax at => TypeName(at.ElementType) + string.Concat(at.RankSpecifiers.Select(_ => "[]")),
        PointerTypeSyntax ptr => TypeName(ptr.ElementType) + "*",
        GenericNameSyntax g => g.Identifier.Text + "`" + g.TypeArgumentList.Arguments.Count,
        QualifiedNameSyntax q => TypeName(q.Right),
        AliasQualifiedNameSyntax aq => TypeName(aq.Name),
        IdentifierNameSyntax id => id.Identifier.Text,
        TupleTypeSyntax tt => "ValueTuple`" + tt.Elements.Count,
        RefTypeSyntax rt => TypeName(rt.Type) + "&",
        _ => t.ToString() };

    static string Norm(SyntaxNode n) => n == null ? "" : string.Join(" ", n.DescendantTokens().Select(t => t.Text));

    // a body as token lines: a line ends after ; (outside parentheses) and { } stand alone; per line its call names
    static Unit Body(SyntaxNode body, string graftKey, string what)
    {
        var u = new Unit { GraftKey = graftKey, Norm = Norm(body), BodyNode = body };
        if (body == null) return u;
        if (body is ArrowExpressionClauseSyntax arrow)
        {
            u.Lines.Add(new Line { Text = "{" });
            var l = new Line { Text = (what == "set_" ? "" : "return ") + Norm(arrow.Expression), IsReturn = what != "set_", HasReturn = what != "set_" };
            l.Calls.AddRange(CallsIn(arrow.Expression.DescendantTokens()));
            l.InLambda = arrow.Expression.DescendantNodesAndSelf().Any(IsLambda);
            u.Lines.Add(l);
            u.Lines.Add(new Line { Text = "}" });
            return u;
        }
        var cur = new List<SyntaxToken>();
        int paren = 0;
        void Flush()
        {
            if (cur.Count == 0) return;
            var l = new Line { Text = string.Join(" ", cur.Select(t => t.Text)), First = cur[0], Last = cur[^1] };
            l.IsReturn = cur[0].IsKind(SyntaxKind.ReturnKeyword);
            l.HasReturn = cur.Any(t => t.IsKind(SyntaxKind.ReturnKeyword) && !t.Parent!.AncestorsAndSelf().TakeWhile(a => a != body).Any(IsLambda));
            l.IsCondition = cur[0].Kind() is SyntaxKind.IfKeyword or SyntaxKind.WhileKeyword or SyntaxKind.ElseKeyword || l.Text.Contains(" ? ") || l.Text.Contains("&&") || l.Text.Contains("||");
            l.InLambda = cur.Any(t => t.Parent != null && t.Parent.AncestorsAndSelf().TakeWhile(a => a != body).Any(IsLambda));
            l.Calls.AddRange(CallsIn(cur));
            u.Lines.Add(l);
            cur.Clear();
        }
        foreach (var t in body.DescendantTokens())
        {
            if (t.IsKind(SyntaxKind.OpenBraceToken) || t.IsKind(SyntaxKind.CloseBraceToken))
            {
                // braces of initializers / lambdas inside an expression stay on the line
                if (t.Parent is BlockSyntax or SwitchStatementSyntax or SwitchSectionSyntax)
                {
                    Flush(); cur.Add(t); Flush(); continue;
                }
            }
            if (t.IsKind(SyntaxKind.OpenParenToken)) paren++;
            if (t.IsKind(SyntaxKind.CloseParenToken)) paren--;
            cur.Add(t);
            if (t.IsKind(SyntaxKind.SemicolonToken) && paren == 0) Flush();
            if (t.IsKind(SyntaxKind.ColonToken) && t.Parent is CaseSwitchLabelSyntax or DefaultSwitchLabelSyntax) Flush();
        }
        Flush();
        return u;
    }

    static bool IsLambda(SyntaxNode a) => a is LambdaExpressionSyntax or AnonymousMethodExpressionSyntax or LocalFunctionStatementSyntax;

    static IEnumerable<string> CallsIn(IEnumerable<SyntaxToken> tokens)
    {
        foreach (var t in tokens)
        {
            if (!t.IsKind(SyntaxKind.IdentifierToken)) continue;
            var name = t.Parent as SimpleNameSyntax;
            if (name == null) continue;
            SyntaxNode e = name;
            if (e.Parent is MemberAccessExpressionSyntax ma && ma.Name == e) e = ma;
            else if (e.Parent is MemberBindingExpressionSyntax mb && mb.Name == e) e = mb;
            if (e.Parent is InvocationExpressionSyntax inv && inv.Expression == e) yield return t.Text;
            else if (name.Parent is ObjectCreationExpressionSyntax || name.Parent is QualifiedNameSyntax { Parent: ObjectCreationExpressionSyntax } q && q.Right == name)
                yield return ".ctor:" + t.Text;
        }
    }
}

static class Lcs
{
// LCS diff -> hunks (i0, i1, j0, j1): a[i0..i1) replaced by b[j0..j1)
public static List<(int, int, int, int)> Diff(List<string> a, List<string> b)
{
    int n = a.Count, m = b.Count;
    var L = new int[n + 1, m + 1];
    for (int i = n - 1; i >= 0; i--)
        for (int j = m - 1; j >= 0; j--)
            L[i, j] = a[i] == b[j] ? L[i + 1, j + 1] + 1 : Math.Max(L[i + 1, j], L[i, j + 1]);
    var res = new List<(int, int, int, int)>();
    int x = 0, y = 0, si = -1, sj = -1;
    while (x < n || y < m)
    {
        if (x < n && y < m && a[x] == b[y])
        {
            if (si >= 0) { res.Add((si, x, sj, y)); si = -1; }
            x++; y++;
        }
        else
        {
            if (si < 0) { si = x; sj = y; }
            if (y < m && (x == n || L[x, y + 1] >= L[x + 1, y])) y++; else x++;
        }
    }
    if (si >= 0) res.Add((si, n, sj, m));
    return res;
}

}
