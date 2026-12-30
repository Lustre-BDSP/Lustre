// GameFiles without Unity, on the copies test_game_files.py makes: GameFilesChecks <Data folder, or .nup file> <diamond|pearl> [movies]
// Prints what was looked for, what is hidden and missing, and the files a preparation would take.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using PcConvert;
using PcPlatform;

static class GameFilesChecks
{
    static int Main(string[] a)
    {
        IDisposable package = null;
        string data = a[0];
        if (NupFile.Is(data)) { string root = data + "/content"; package = new NupFile(() => File.OpenRead(a[0])).Mount(root); data = root + "/romfs/Data"; }
        using (package)
        {
            var g = GameFiles.Look(data, a[1] == "pearl", a.Length > 2);
            Console.WriteLine("needed\t" + g.Needed);
            foreach (string f in g.Hidden) Console.WriteLine("hidden\t" + f);
            foreach (string f in g.Missing) Console.WriteLine("missing\t" + f);
            foreach (string f in g.Bundles ?? Enumerable.Empty<string>().ToList()) Console.WriteLine("bundle\t" + f);
            foreach (string folder in new[] { GameFiles.Bank, GameFiles.Movie })
                if (PackFolders.Exists(g.At(folder)))
                    foreach (string f in g.Below(folder)) Console.WriteLine("copied\t" + f.Substring(data.Length + 1).Replace('\\', '/') + "\t" + PackFiles.Length(f));
        }
        foreach (string text in new[] { PcCopyWords.Missing, PcCopyWords.MissingInFile, PcCopyWords.Damaged, PcCopyWords.Cannot, PcCopyWords.Again, PcCopyWords.MakeAgain, PcCopyWords.Quit,
                                         PcCopyWords.NoThread, PcCopyWords.UseComputer, PcCopyWords.FromComputer, PcCopyWords.NotMade, PcCopyWords.AndMore, PcCopyWords.Without })
            for (int i = -1; i < 8; i++) Console.WriteLine("words\t" + PcCopyWords.In(i, text, 5961, 14053));
        // (the page about parts the game has to do without: six by name, the others counted)
        for (int i = -1; i < 8; i++)
        {
            string page = PcCopyWords.Lost(i, Enumerable.Range(1, 9).Select(n => "part" + n).ToList()), one = PcCopyWords.Lost(i, new List<string> { "part1" });
            if (!page.Contains("part6\n") || page.Contains("part7") || !page.Contains("3") || page.Contains("{") || !one.Contains("part1\n\n") || one.Contains(PcCopyWords.In(i, PcCopyWords.AndMore, 3)))
                throw new Exception("the page about missing parts, language " + i + ": " + page);
        }
        return 0;
    }
}
