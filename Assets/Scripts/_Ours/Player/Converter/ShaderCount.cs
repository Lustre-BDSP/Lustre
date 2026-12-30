// PC platform layer: how many of the game's shaders are converted, while the writer is at work.
using System;
using System.Collections.Generic;
using System.Linq;

namespace PcConvert
{
    /// <summary>
    /// The shader writer takes a whole bundle and says nothing before it is through with it, which for the game's largest shader is a minute or more.
    /// It gives every shader its new bytes as soon as that one is done, so they can be counted from outside.
    /// </summary>
    public sealed class ShaderCount
    {
        sealed class Bundle
        {
            public long[] Sizes = Array.Empty<long>();
            public SerializedObject[] Shaders;               // (while the writer has them, in its order)
            public byte[][] Before;
            public bool[] Is = Array.Empty<bool>();          // (seen to be done; what it was before is let go of then)
            public bool Done;
            public int At = -1;                              // the one at work, as last looked at, and since when
            public double Since;
        }

        readonly Dictionary<string, Bundle> bundles = new Dictionary<string, Bundle>();
        readonly object gate = new object();

        /// <summary>A bundle with shaders of these sizes (of their data) belongs to the work; done: it is converted already.</summary>
        public void Add(string container, IEnumerable<long> sizes, bool done = false)
        {
            lock (gate) bundles[container] = new Bundle { Sizes = sizes.ToArray(), Done = done };
        }

        /// <summary>The writer gets this file's shaders now (Finished or Failed has to follow, or the bundle is begun again).</summary>
        public void Begin(string container, SerializedFile file)
        {
            lock (gate)
            {
                if (!bundles.TryGetValue(container, out var b)) return;
                b.Shaders = file.TableOrder.Where(o => o.ClassId == 48).ToArray();
                b.Before = b.Shaders.Select(o => o.Data).ToArray();
                b.Is = new bool[b.Shaders.Length];
                b.Sizes = b.Before.Select(d => (long)d.Length).ToArray();
                b.At = -1;
            }
        }

        public void Finished(string container)
        {
            lock (gate)
                if (bundles.TryGetValue(container, out var b)) { b.Done = true; b.Shaders = null; b.Before = null; }
        }

        /// <summary>The writer gave this file up: nothing of it is kept, and its shaders count as not done.</summary>
        public void Failed(string container)
        {
            lock (gate)
                if (bundles.TryGetValue(container, out var b)) { b.Shaders = null; b.Before = null; }
        }

        static bool Is(Bundle b, int i)
        {
            if (b.Done) return true;
            if (b.Shaders == null) return false;
            if (!b.Is[i] && !ReferenceEquals(b.Shaders[i].Data, b.Before[i])) { b.Is[i] = true; b.Before[i] = null; }
            return b.Is[i];
        }

        public int Bundles { get { lock (gate) return bundles.Count; } }
        public int Total { get { lock (gate) return bundles.Values.Sum(b => b.Sizes.Length); } }
        public int Done { get { lock (gate) return bundles.Values.Sum(b => Enumerable.Range(0, b.Sizes.Length).Count(i => Is(b, i))); } }

        /// <summary>How much of the work is done, 0 to 1, by the shaders' sizes. now: seconds of any clock; all: about how many the whole work takes one after
        /// another; piece: how far a piece of work is after so many seconds, when it takes about so many (for the shaders at work, which can be long ones).</summary>
        public double Part(double now, double all, Func<double, double, double> piece)
        {
            lock (gate)
            {
                double size = 0, done = 0;
                foreach (var b in bundles.Values) foreach (long s in b.Sizes) size += s;
                if (size <= 0) return 1;
                foreach (var b in bundles.Values)
                {
                    int at = -1;
                    for (int i = 0; i < b.Sizes.Length; i++)
                        if (Is(b, i)) done += b.Sizes[i];
                        else if (at < 0) at = i;
                    if (b.Shaders == null || at < 0) continue;
                    if (at != b.At) { b.At = at; b.Since = now; }
                    done += b.Sizes[at] * piece(now - b.Since, all * b.Sizes[at] / size);
                }
                return Math.Min(1, done / size);
            }
        }
    }
}
