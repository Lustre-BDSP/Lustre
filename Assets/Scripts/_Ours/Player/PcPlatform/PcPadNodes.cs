#if !SWITCH
// PC platform layer: controllers that SDL missed when they were plugged in (Linux).
//
// SDL tries to open a new /dev/hidraw* node once. When that fails - the node is there a moment before the user may open it, or the
// system hands the device from one driver to another and makes the same node again (a Steam Controller's first plug-in after a
// start: hid-generic, then hid_steam) - SDL keeps the entry by its path and never tries again: the pad does nothing until it is
// unplugged. (SDL 3.4: HIDAPI_SetupDeviceDriver returns, HIDAPI_UpdateDeviceList only marks a known path as seen.)
//
// So: when a node that this user may open is new, made again or only now open to them, and SDL has no new pad after things have been
// quiet for a moment, SDL is asked to try its entries again (PcSdlPad: cheap, pads that work are left alone); when that brings
// nothing either, its controller part is started again - once per change, and never while a pad is in use.
// Windows and macOS do not hand nodes over like this; nothing runs there.
using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;

namespace PcPlatform
{
    /// <summary>When SDL should look again (no system calls here: the tests feed it nodes of their own).</summary>
    public sealed class PcPadWatch
    {
        public struct Node
        {
            public string Name;
            public long Stamp;          // when the node was made: the same name with another stamp is another node
            public bool Mine;           // this user may open it
        }

        public enum Act { None, TryAgain, Restart }

        public const float Quiet = 1.5f;        // seconds without a change before SDL's list is judged
        public const float InUse = 10f;         // a pad that gave input this recently is in use

        readonly Dictionary<string, Node> known = new Dictionary<string, Node>();
        bool first = true;
        int step;                       // 0 nothing to do, 1 a node to look after, 2 SDL has tried again
        float since;                    // the last change, or SDL's last try
        int connectsBefore;

        /// <summary>A change is being looked after: the nodes are to be read each time (their rights change without the folder's date).</summary>
        public bool Pending => step != 0;

        /// <summary>Whether the nodes are to be read at this look. The system gives a new node to the user a moment after it is there, and the
        /// folder's date does not tell: after a change they are read for a while.</summary>
        public bool Reads(float now, bool folderChanged)
        {
            if (folderChanged) readUntil = now + Settling;
            return Pending || now <= readUntil;
        }
        const float Settling = 10f;
        float readUntil = float.NegativeInfinity;

        /// <summary>nodes: every node there is now, null when nothing can have changed. connects: how many pads SDL has connected
        /// since the start. lastInput: when a connected pad last gave input (negative infinity: none connected, or never).</summary>
        public Act Step(float now, List<Node> nodes, int connects, float lastInput)
        {
            if (nodes != null)
            {
                bool added = false;
                foreach (var n in nodes)
                    if (n.Mine && !(known.TryGetValue(n.Name, out var k) && k.Mine && k.Stamp == n.Stamp))
                        added = true;
                bool changed = added || nodes.Count != known.Count;
                known.Clear();
                foreach (var n in nodes)
                    known[n.Name] = n;
                if (first)              // (what was there at the start: SDL has just looked)
                {
                    first = false;
                    return Act.None;
                }
                if (added)
                {
                    if (step == 0)
                        connectsBefore = connects;
                    step = 1;
                }
                if (changed)
                    since = now;
            }
            if (step == 0)
                return Act.None;
            if (connects > connectsBefore)      // (SDL took it)
            {
                step = 0;
                return Act.None;
            }
            if (now - since < Quiet)
                return Act.None;
            if (step == 1)
            {
                step = 2;
                since = now;
                return Act.TryAgain;
            }
            if (now - lastInput < InUse)
                return Act.None;                // (later, when the pad in use rests)
            step = 0;
            return Act.Restart;
        }
    }

    static class PcPadNodes
    {
        static readonly PcPadWatch watch = new PcPadWatch();
        static readonly List<PcPadWatch.Node> nodes = new List<PcPadWatch.Node>();
        static DateTime hidDate, inputDate;
        static bool off = !RuntimeInformation.IsOSPlatform(OSPlatform.Linux);

        [DllImport("libc.so.6", EntryPoint = "access")]
        static extern int Access(string path, int mode);
        const int ReadWrite = 6;

        /// <summary>Twice a second (PcSdlPad's scan). Two folder dates, and the nodes themselves only when one changed.</summary>
        public static PcPadWatch.Act Look(float now, int connects, float lastInput)
        {
            if (off)
                return PcPadWatch.Act.None;
            try
            {
                DateTime hid = File.GetLastWriteTimeUtc("/dev"), input = File.GetLastWriteTimeUtc("/dev/input");
                bool read = watch.Reads(now, hid != hidDate || input != inputDate);
                hidDate = hid;
                inputDate = input;
                if (read)
                {
                    nodes.Clear();
                    Add("/dev", "hidraw*");
                    Add("/dev/input", "event*");
                }
                return watch.Step(now, read ? nodes : null, connects, lastInput);
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException || e is DllNotFoundException || e is EntryPointNotFoundException)
            {
                off = true;
                PcConfig.Log("hid: the controllers' device files cannot be watched (" + e.Message + ")");
                return PcPadWatch.Act.None;
            }
        }

        static void Add(string folder, string pattern)
        {
            if (!Directory.Exists(folder))
                return;
            foreach (var path in Directory.GetFiles(folder, pattern))
                nodes.Add(new PcPadWatch.Node { Name = path, Stamp = File.GetCreationTimeUtc(path).Ticks, Mine = Access(path, ReadWrite) == 0 });
        }
    }
}
#endif
