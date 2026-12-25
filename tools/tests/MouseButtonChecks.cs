// PcMouseButton against Unity's button state as it behaves: a click within one frame leaves "held" on until the next release, and a
// press in between is not reported (test_mouse_button.py).
using System;
using PcPlatform;

static class MouseButtonChecks
{
    static int bad;

    // frames: what the finger does in each ("" nothing, "d" down, "u" up, "du" a click within the frame);
    // want: "D" pressed, "H" held, "U" released in that frame ("." nothing)
    static void Run(string name, string[] frames, string[] want, bool queue = true)
    {
        var b = new PcMouseButton();
        bool unity = false;
        for (int i = 0; i < frames.Length; i++)
        {
            bool down = false, up = false;
            foreach (char c in frames[i])
            {
                if (queue) b.Queue(c == 'd');
                if (c == 'd') { down |= !unity; unity = true; }
                else { up = true; unity = false; }
            }
            if (down && up) unity = true;                 // Unity's fault
            b.Step(down, up, unity);
            string got = (b.Down ? "D" : "") + (b.Held ? "H" : "") + (b.Up ? "U" : "");
            if (got == "") got = ".";
            if (got != want[i]) { bad++; Console.Error.WriteLine(name + ", frame " + i + ": " + got + ", not " + want[i]); }
        }
    }

    static int Main()
    {
        Run("a normal click", new[] { "", "d", "", "u", "" }, new[] { ".", "DH", "H", "U", "." });
        Run("a click within a frame", new[] { "du", "", "", "" }, new[] { "DH", "U", ".", "." });
        Run("the click after it", new[] { "du", "", "d", "", "u", "" }, new[] { "DH", "U", "DH", "H", "U", "." });
        Run("two short ones", new[] { "du", "", "du", "", "" }, new[] { "DH", "U", "DH", "U", "." });
        Run("short, long, short, long", new[] { "du", "", "d", "u", "du", "", "d", "u" }, new[] { "DH", "U", "DH", "U", "DH", "U", "DH", "U" });
        // (without the event queue the press shows at its release: late, not lost)
        Run("no queue", new[] { "du", "", "d", "", "u", "" }, new[] { "DH", "U", ".", ".", "DH", "U" }, false);
        if (bad == 0) Console.Write("ok");
        return bad == 0 ? 0 : 1;
    }
}
