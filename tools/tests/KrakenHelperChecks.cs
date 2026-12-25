// The desktop Kraken helper beside the game (DesktopKraken): one process for all blocks; missing, blocked or removed in the middle of an
// import stops the import with a message that names the file; data it refuses is an ordinary "cannot be read"; none is left running. The
// stand-in is a Python script that speaks the protocol of native/ooz/lustre_ooz.cpp.
using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using PcConvert;

static class KrakenHelperChecks
{
    // argv: serve. The first data byte after the block's two head bytes says what to do with it.
    const string StandIn = @"#!/usr/bin/env python3
import os, struct, sys, time
here = os.path.dirname(os.path.abspath(__file__))
with open(here + '/pids', 'a') as f: f.write('%d\n' % os.getpid())
i, o = sys.stdin.buffer, sys.stdout.buffer
o.write(b'LUSTOOZ1'); o.flush()
while True:
    head = i.read(8)
    if len(head) < 8: break
    n, size = struct.unpack('<II', head)
    block = i.read(n)
    do = chr(block[2])
    if do == 'r': o.write(b'\1\0\0\0'); o.flush(); sys.exit(2)
    if do == 'x' or do == 'o' and not os.path.exists(here + '/once'): open(here + '/once', 'w').close(); os._exit(9)
    if do == 'g': os.remove(__file__); os._exit(9)
    if do == 's': time.sleep(30)
    o.write(b'\0\0\0\0' + block[3:4] * size); o.flush()
";

    internal static void Run()
    {
        if (OperatingSystem.IsWindows()) return;
        void Expect(bool ok, string what) { if (!ok) throw new Exception("Kraken helper: " + what); }
        string root = Path.Combine(Path.GetTempPath(), "lustre-kraken-" + Guid.NewGuid().ToString("N")), folder = Path.Combine(root, "Resources", "ooz"), exe = Path.Combine(folder, "ooz");
        Directory.CreateDirectory(folder);
        try
        {
            DesktopKraken New() => new DesktopKraken(folder);
            byte[] Block(char what, int size = 4) { var b = new byte[size]; b[0] = 0x8c; b[1] = 6; b[2] = (byte)what; b[3] = (byte)'z'; return b; }
            Exception Fails(Action a) { try { a(); return null; } catch (Exception e) { return e; } }
            void Script(string text, bool runs = true)
            {
                File.WriteAllText(exe, text);
                File.SetUnixFileMode(exe, UnixFileMode.UserRead | UnixFileMode.UserWrite | (runs ? UnixFileMode.UserExecute : 0));
            }
            bool Alive(int id) { try { return !File.ReadAllText("/proc/" + id + "/stat").Contains(") Z "); } catch (IOException) { return false; } }

            using (var helper = New())
                foreach (var use in new Action[] { helper.Require, () => helper.Decode(Block('d'), 3) })
                {
                    File.Delete(exe);
                    Expect(Fails(use) is KrakenHelperException { Message: var gone } && gone.Contains("The file ooz is missing") && gone.Contains(exe) && gone.Contains("Nothing was changed"), "missing");
                    Script(StandIn, false);
                    Expect(Fails(use) is KrakenHelperException { Message: var blocked } && blocked.Contains(exe + " could not be started (Permission denied)"), "may not run");
                    Script("#!/bin/sh\necho usage\nexit 1\n");
                    Expect(Fails(use) is KrakenHelperException { Message: var other } && other.Contains("is not this version's"), "another program");
                }
            Script(StandIn);
            using (var helper = New())
            {
                helper.Require();
                for (int i = 1; i < 50; i++) Expect(helper.Decode(Block('d'), i).Length == i, "block " + i);
                // (far more than a pipe holds, both ways)
                Expect(helper.Decode(Block('d', 9_000_000), 20_000_000) is var large && large.Length == 20_000_000 && large.All(b => b == 'z'), "a large block");
                Expect(helper.Started == 1 && helper.Blocks == 50, "one process for all (" + helper.Started + ")");
                Expect(Fails(() => helper.Decode(Block('r'), 3)) is InvalidDataException && helper.Started == 1, "refused");
                Expect(helper.Decode(Block('d'), 3).Length == 3 && helper.Started == 2, "a new one after it");
                Expect(helper.Decode(Block('o'), 3).Length == 3 && helper.Started == 3, "started again once");
                Expect(Fails(() => helper.Decode(Block('x'), 3)) is InvalidDataException && helper.Started == 4, "gone twice at one block");
                Expect(Fails(() => helper.Decode(new byte[] { 1, 2, 3 }, 3)) is InvalidDataException, "no Kraken block");
                int before = helper.Started;
                var parts = new byte[8][];
                Parallel.For(0, 8, new ParallelOptions { MaxDegreeOfParallelism = 4 }, i => parts[i] = helper.Decode(Block('d', 300_000), 1_000_000 + i));
                Expect(parts.Select((p, i) => p.Length == 1_000_000 + i).All(x => x) && helper.Started - before <= 4, "several threads");
            }
            using (var helper = New())
            {
                helper.Patience = 400;
                Expect(Fails(() => helper.Decode(Block('s'), 3)) is TimeoutException, "no answer in time");
                helper.Decode(Block('d'), 3);
            }
            using (var helper = New())
            {
                helper.Require();
                Expect(Fails(() => helper.Decode(Block('g'), 3)) is KrakenHelperException { Message: var gone } && gone.Contains("is missing"), "removed while it ran");
            }
            var closed = New();
            closed.Dispose();
            Expect(Fails(closed.Require) is ObjectDisposedException, "closed");
            var ids = File.ReadAllLines(Path.Combine(folder, "pids")).Select(int.Parse).ToList();
            Expect(ids.Count >= 8 && !ids.Any(Alive), "none left running");
        }
        finally { Directory.Delete(root, true); }
    }
}
