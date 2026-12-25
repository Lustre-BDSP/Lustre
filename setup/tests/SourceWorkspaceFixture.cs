// Authored source-export fixture. No Unity or game dependencies.
using System;
using System.Collections.Generic;
namespace AuthoredWorkspace
{
    public class Sample
    {
        public int Field;
        public int Initialized = 13;
        public Sample(int value) { Field = value; }
        public int Explicit { get { return Field; } set { Field = value; } }
        public int Auto { get; set; } = 11;
        public int Add(int value) { return Field + value + 17; }
        public long Add(long value) { return Field + value + 19; }
        public T Identity<T>(T value) { return value; }
        public Func<int, int> Capture(int offset) { return value => Field + offset + value; }
        public IEnumerable<int> Iterate() { yield return Field; yield return 23; }
        public sealed class Inner { public int Read() { return 29; } }
    }
    public struct Counter
    {
        public int Value;
        internal static int Hidden(int value) { return value; }
        public int Increment() { return ++Value; }
        public static Counter operator +(Counter a, Counter b) { return new Counter { Value = a.Value + b.Value }; }
    }
}
