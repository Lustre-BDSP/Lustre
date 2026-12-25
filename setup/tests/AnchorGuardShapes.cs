// setup/tests/AnchorGuardShapes.cs: the statement shapes AnchorGuardChecks.cs anchors in (compiled on its own, optimized and not).
public static class AnchorGuardShapes
{
    static bool Later(int x) => x > 1;
    static int Value(int x) => x * 3;
    static string Text() => "t";
    static void Use(int v) { }
    static void Use(string s) { }
    static void Then() { }

    public static void And(bool a) { if (a && Later(1)) Then(); Use(0); }
    public static void Or(bool a) { if (a || Later(1)) Then(); Use(0); }
    public static void Ternary(bool a) { int v = a ? Value(1) : 2; Use(v); }
    public static void Coalesce(string s) { Use(s ?? Text()); }
    public static void AfterReturn(bool a) { if (!a) return; if (Later(1)) Then(); Use(0); }
    public static void FirstOperand(bool a) { if (Later(1) && a) Then(); Use(0); }
    public static void ThenPart(bool a) { if (a) { Later(1); Then(); } Use(0); }
    public static void ValueThenTest(bool a) { if (!a) return; int v = Value(1); if (v > 2) Then(); Use(v); }
    // an if / else store joined by falling through, in either arm
    public static void IfElseStore(bool a) { int v; if (a) v = 2; else v = Value(1); Use(v); }
    public static void IfElseStoreMirror(bool a) { int v; if (a) v = Value(1); else v = 2; Use(v); }
    // early returns before the anchor's statement, bare or with a statement between
    public static int EarlyReturnBare(bool a) { if (!a) return 2; return Value(1); }
    public static int EarlyReturnFirst(bool a) { if (!a) return 2; Then(); return Value(1); }
    public static int EarlyReturnStore(bool a, int[] r) { if (!a) return 2; r[0] = 1; return Value(1); }
}
