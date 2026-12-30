// The line breaks of the options window's help texts (PcTextLines) with a made-up font: every letter as wide as its number here.
using System;
using PcPlatform;

static class TextLineChecks
{
    static void Need(bool ok, string what) { if (!ok) throw new Exception(what); }
    static float Width(string s) { float w = 0; foreach (char c in s) w += "il.,:' ".IndexOf(c) >= 0 ? 1 : "mwMW".IndexOf(c) >= 0 ? 3 : 2; return w; }

    static void Is(string text, float max, string first, string second, bool fits = true)
    {
        bool ok = PcTextLines.Split(text, max, Width, out string a, out string b);
        Need(ok == fits && a == first && b == second, "\"" + text + "\" at " + max + ": " + ok + " \"" + a + "\" | \"" + b + "\"");
    }

    static int Main()
    {
        Is("Short.", 40, "Short.", "");
        Is("", 40, "", "");
        // after a sentence when both parts fit, not as late as possible
        Is("On: it glows. Off: it does not glow", 50, "On: it glows.", "Off: it does not glow");
        // otherwise as late as it fits
        Is("On: every tree in the forest is blue", 40, "On: every tree in the", "forest is blue");
        // not one short word alone below
        Is("aaaa bbbb cccc dddd e", 36, "aaaa bbbb cccc", "dddd e");
        // the game's own full-width spaces
        Is("aaaaaaaa\u3000bbbbbbbb", 20, "aaaaaaaa", "bbbbbbbb");
        // no spaces in Japanese and Chinese: after a sentence, else after a comma
        Is("一二三四。五六，七八九", 14, "一二三四。", "五六，七八九");
        Is("一二，三四，五六七", 12, "一二，三四，", "五六七");
        // a short last word goes down alone when the earlier place would leave a second line that is too long
        Is("a：bbbbbbbbbbbbb cc", 30, "a：bbbbbbbbbbbbb", "cc");
        // too long for two lines, and one word wider than the box
        Is("aaaaaaaa bbbbbbbb cccccccc", 20, "aaaaaaaa", "bbbbbbbb cccccccc", false);
        Is("aaaaaaaaaaaaaaaaaaaaaaaa", 20, "aaaaaaaaaaaaaaaaaaaaaaaa", "", false);
        // written lines stay when they fit, else are broken anew
        string l1 = "one line", l2 = "another line";
        Need(PcTextLines.Lay(ref l1, ref l2, 40, Width) && l1 == "one line" && l2 == "another line", "lines that fit");
        l1 = "aaaa"; l2 = "bbbb cccc dddd";
        Need(PcTextLines.Lay(ref l1, ref l2, 20, Width) && l1 == "aaaa bbbb" && l2 == "cccc dddd", "lines broken anew: " + l1 + " | " + l2);
        Console.Write("ok");
        return 0;
    }
}
