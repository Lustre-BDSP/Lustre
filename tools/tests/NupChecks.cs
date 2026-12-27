// NupFile on packages made by test_nup.py: NupChecks <package> <folder>. Prints the files' names, or what the player reads when it cannot be used.
using System;
using System.IO;
using System.Threading;
using PcConvert;

static class NupChecks
{
    static int Main(string[] args)
    {
        if (!NupFile.Is(args[0])) { Console.WriteLine("not taken for one"); return 3; }
        try
        {
            var nup = new NupFile(args[0]);
            int calls = 0;
            if (args.Length > 2) { Console.WriteLine(nup.Unpack(args[1], () => Interlocked.Increment(ref calls) > int.Parse(args[2]))); return 0; }
            bool whole = nup.Unpack(args[1], null, (done, all) => Interlocked.Increment(ref calls));
            Console.WriteLine(whole + " " + nup.Size + " " + calls + "\n" + string.Join("\n", nup.Names));
            return 0;
        }
        catch (InvalidDataException e) { Console.WriteLine(e.Message); return 2; }
    }
}
