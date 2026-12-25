// netstandard2.1 shims for the APIs Ryujinx's shader translator takes from .NET 7-10 (phase 1 probe; ours).
using System;
using System.IO;
using System.Numerics;

namespace System.Runtime.CompilerServices { static class IsExternalInit { } }
namespace System.Threading
{
    /// <summary>System.Threading.Lock (.NET 9) on Monitor, with the EnterScope the C# lock statement uses.</summary>
    public sealed class Lock
    {
        // Both EnterScope and an older compiler's lock lowering must use the same monitor object. The conversion is
        // intentional in this compatibility implementation, rather than mixing two different locking mechanisms.
#pragma warning disable CS9216
        public Scope EnterScope() { Monitor.Enter(this); return new Scope(this); }
        public ref struct Scope { readonly Lock _l; internal Scope(Lock l) { _l = l; } public void Dispose() => Monitor.Exit(_l); }
#pragma warning restore CS9216
    }
}

namespace System
{
    /// <summary>The UInt128 operations the translator uses (attribute component masks).</summary>
    public readonly struct UInt128 : IEquatable<UInt128>
    {
        readonly ulong _lo, _hi;
        public UInt128(ulong hi, ulong lo) { _hi = hi; _lo = lo; }
        public static UInt128 Zero => default;
        public static UInt128 One => new UInt128(0, 1);
        public static UInt128 MaxValue => new UInt128(ulong.MaxValue, ulong.MaxValue);
        public static UInt128 operator &(UInt128 a, UInt128 b) => new UInt128(a._hi & b._hi, a._lo & b._lo);
        public static UInt128 operator |(UInt128 a, UInt128 b) => new UInt128(a._hi | b._hi, a._lo | b._lo);
        public static UInt128 operator ^(UInt128 a, UInt128 b) => new UInt128(a._hi ^ b._hi, a._lo ^ b._lo);
        public static UInt128 operator ~(UInt128 a) => new UInt128(~a._hi, ~a._lo);
        public static UInt128 operator <<(UInt128 a, int n)
        {
            n &= 127;
            if (n == 0) return a;
            if (n >= 64) return new UInt128(a._lo << (n - 64), 0);
            return new UInt128((a._hi << n) | (a._lo >> (64 - n)), a._lo << n);
        }
        public static UInt128 operator >>(UInt128 a, int n)
        {
            n &= 127;
            if (n == 0) return a;
            if (n >= 64) return new UInt128(0, a._hi >> (n - 64));
            return new UInt128(a._hi >> n, (a._lo >> n) | (a._hi << (64 - n)));
        }
        public static bool operator ==(UInt128 a, UInt128 b) => a._hi == b._hi && a._lo == b._lo;
        public static bool operator !=(UInt128 a, UInt128 b) => !(a == b);
        public static implicit operator UInt128(ulong v) => new UInt128(0, v);
        public static explicit operator ulong(UInt128 v) => v._lo;
        public static UInt128 TrailingZeroCount(UInt128 v) => v._lo != 0 ? (ulong)BitOperations.TrailingZeroCount(v._lo) : (ulong)(64 + (v._hi == 0 ? 64 : BitOperations.TrailingZeroCount(v._hi)));
        public static explicit operator int(UInt128 v) => (int)v._lo;
        public bool Equals(UInt128 o) => this == o;
        public override bool Equals(object o) => o is UInt128 u && this == u;
        public override int GetHashCode() => HashCode.Combine(_lo, _hi);
    }
}

namespace Ryujinx.Common
{
    public static class BitUtils
    {
        public static int DivRoundUp(int value, int dividend) => (value + dividend - 1) / dividend;
    }
    public static class EmbeddedResources
    {
        public static string ReadAllText(string filename)
        {
            var asm = typeof(EmbeddedResources).Assembly;
            using var s = asm.GetManifestResourceStream(asm.GetName().Name + "." + filename.Replace('/', '.').Replace('\\', '.'));
            using var r = new StreamReader(s);
            return r.ReadToEnd();
        }
    }
}

namespace System.Numerics
{
    public static class BitOperations
    {
        public static int PopCount(uint v) { int c = 0; while (v != 0) { v &= v - 1; c++; } return c; }
        public static int PopCount(ulong v) { int c = 0; while (v != 0) { v &= v - 1; c++; } return c; }
        public static int TrailingZeroCount(uint v) { if (v == 0) return 32; int c = 0; while ((v & 1) == 0) { v >>= 1; c++; } return c; }
        public static int TrailingZeroCount(int v) => TrailingZeroCount((uint)v);
        public static int TrailingZeroCount(ulong v) { if (v == 0) return 64; int c = 0; while ((v & 1) == 0) { v >>= 1; c++; } return c; }
        public static int TrailingZeroCount(long v) => TrailingZeroCount((ulong)v);
        public static int LeadingZeroCount(uint v) { if (v == 0) return 32; int c = 0; while ((v & 0x80000000u) == 0) { v <<= 1; c++; } return c; }
        public static int LeadingZeroCount(ulong v) { if (v == 0) return 64; int c = 0; while ((v & 0x8000000000000000ul) == 0) { v <<= 1; c++; } return c; }
        public static int Log2(uint v) => 31 - LeadingZeroCount(v | 1);
        public static uint RotateLeft(uint v, int n) => (v << n) | (v >> (32 - n));
        public static ulong RotateLeft(ulong v, int n) => (v << n) | (v >> (64 - n));
    }
}

namespace System
{
    /// <summary>IEEE half: the conversions the translator uses (constant folding of half immediates).</summary>
    public readonly struct Half
    {
        readonly ushort _bits;
        Half(ushort b) { _bits = b; }
        internal static Half FromBits(ushort b) => new Half(b);
        public static explicit operator float(Half h)
        {
            int s = (h._bits >> 15) & 1, e = (h._bits >> 10) & 0x1f, m = h._bits & 0x3ff;
            float sign = s != 0 ? -1f : 1f;
            if (e == 0) return sign * m * (1f / 16777216f);
            if (e == 31) return m == 0 ? sign * float.PositiveInfinity : float.NaN;
            return sign * (1f + m / 1024f) * (float)Math.Pow(2, e - 15);
        }
        public static explicit operator double(Half h) => (float)h;
    }

    static class NetShimExtensions
    {
        extension(BitConverter)
        {
            public static Half UInt16BitsToHalf(ushort v) => Half.FromBits(v);
            public static unsafe uint SingleToUInt32Bits(float v) => *(uint*)&v;
            public static unsafe ulong DoubleToUInt64Bits(double v) => *(ulong*)&v;
        }
        extension(ArgumentOutOfRangeException)
        {
            public static void ThrowIfNotEqual(int value, int other, string name = null) { if (value != other) throw new ArgumentOutOfRangeException(name); }
        }

        public static Collections.Generic.IEnumerable<T> Order<T>(this Collections.Generic.IEnumerable<T> e) => Linq.Enumerable.OrderBy(e, x => x);
    }
}

namespace System.Threading
{
    public sealed partial class LockShim { }
}

namespace Ryujinx.Common.Utilities
{
    public static class BitfieldExtensions
    {
        public static bool Extract(this int value, int lsb) => ((value >> lsb) & 1) != 0;
        public static int Extract(this int value, int lsb, int length) => length >= 32 ? value >> lsb : (int)(((uint)value >> lsb) & ((1u << length) - 1));
        public static int ExtractSx(this int value, int lsb, int length) { int sh = 32 - length - lsb; return (value << sh) >> (32 - length); }
        public static bool Extract(this uint value, int lsb) => ((value >> lsb) & 1) != 0;
        public static uint Extract(this uint value, int lsb, int length) => length >= 32 ? value >> lsb : (value >> lsb) & ((1u << length) - 1);
        public static bool Extract(this ulong value, int lsb) => ((value >> lsb) & 1) != 0;
        public static ulong Extract(this ulong value, int lsb, int length) => length >= 64 ? value >> lsb : (value >> lsb) & ((1ul << length) - 1);
    }
}

static class NetShimGlobalExtensions
{
    public static System.Collections.ObjectModel.ReadOnlyDictionary<TK, TV> AsReadOnly<TK, TV>(this System.Collections.Generic.Dictionary<TK, TV> d) => new System.Collections.ObjectModel.ReadOnlyDictionary<TK, TV>(d);
}
