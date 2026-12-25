// WwiseVorbis: a tone of our own (left 441 Hz from 0.05 s on, right 882 Hz, 0.25 s), written by libvorbis and packed as Wwise packs it; and damaged
// copies of it, which must end as "unreadable", quickly and without much memory.
using System;
using System.IO;
using PcConvert;

static class WwiseSoundChecks
{
    const string Tone =
        "UklGRrgDAABXQVZFZm10IEIAAAD//wIAIlYAAIcNAAAAAAAAMAAAAAAAAACJFQAAAAAAAAAAAAAAAAAAAAAAAKcAAAAAAAAAAAAAAAAAAAAAAAAACgpkYXRhYgMAAKUAJBFIMAECCSiw" +
        "AAMNOPAABBFIMAECCSiwAAMNOPAABEjx1JNPPwEVlFBDEYWGUUcFBiJkJhAogAIDGQBwgJAgBQAUFhhKF7oghAjSRZDFAxdO3HjihhM6tAYiZCZAKIYICdkAMEFRIR0ALC4wShe6IIQI" +
        "0kWQxQMXTtx44oYTOrSAAAAA4AMAHwAACQYQEBHNXIbGBkeHxwdIiMgICSCAAAAAAAAAIgBWXQfH/qGHm7JXB54dAAAAAAD4o5X2rbTbrXwyoHzmMwEAFgBmZdvH/mTDTXlfCDAAAAAA" +
        "AADI+58AmwCxwsT5AgALZmXbx/5kw015Xwg2B/2/3D0e+br3u7mnDznm0R/9///KoxxTp8oxdYLl6jNHTnTo0gHA6+2mH8xyMO8G201vN0MHsxysrj2+3fSjP4aOHS8Hq2uPbzf96I+h" +
        "Y8fL8atrj19d24/+GDp2vBysrj1+ddOP/hg6drwcP689vl3b2x9Dx46Xg9Xd8aubfnQzdOz40MG8FjgAuTl3FDWA/mCFWdrBvj/pdc+h94oYMwAHYAAA4AAAWAkAwB3HoNX/d3qnVQAA" +
        "fQdEp5mNrYTCIwEuALu5ZG9MAJInwCztYN+f9Lrn0HtFjBkQwAAAAAAAAFbqewDUGOic/ypUBwCQPwAtALu5ZK90AMkHYZZ2sO9Pet1z6L0ixgwIYAAAAAAAAP1+ABBu2DXhZmsAAP4E" +
        "AC4Au7lkb0wAkifALO1g35/0uufQe0WMGRDAAAAAAAAAVhwGAFRvdck1MjoCAPAHAC0Au7lkr1QAySfALO1g35/0uufQe0WMGRDAAAAAAAAA7A8ADn/XkmbRKgCA/AkALQC7uWRvTACS" +
        "J8As7WDfn/S659B7RYwZEMAAAAAAAABW6nsA1KjefckCAIC+AQAtALu5ZK9UAMknwCztYN+f9Lrn0HtFjBkQwAAAAAAAAOwHAG6YRQ+ttgYAcH4HACkAu7lkzyqA5AswSzvY9ye97jn0" +
        "PhFDNvj/ll8AMAAAAAAAIDyGAABc3gBfAK00czULgP5GhVLY4f+jf7qMZbCh2PEH2xqWJ788WQAYgD8AIL7r+FwGoqIA+U4jl+0BvXp/AUSu365/dPle+bwcLRqz6Jjrjrld/+i872W0" +
        "HJVWrVXjdr9Nn4pCpMcE";

    internal static void Run()
    {
        void Expect(bool ok, string what) { if (!ok) throw new Exception("Wwise sound: " + what); }
        var wem = Convert.FromBase64String(Tone);
        var (rate, channels, pcm) = WwiseVorbis.Decode(wem);
        Expect(rate == 22050 && channels == 2 && pcm.Length == 2 * 5513, $"{rate} Hz, {channels} channels, {pcm.Length / 2} samples");
        double error = 0, tone = 0, silence = 0;
        for (int i = 0; i < pcm.Length / 2; i++)
        {
            double t = i / 22050.0, left = t > 0.05 ? 0.5 * Math.Sin(2 * Math.PI * 441 * t) : 0, right = 0.25 * Math.Sin(2 * Math.PI * 882 * t);
            if (t is > 0.06 and < 0.24) { error += Math.Pow(pcm[2 * i] / 32767.0 - left, 2) + Math.Pow(pcm[2 * i + 1] / 32767.0 - right, 2); tone += left * left + right * right; }
            if (t < 0.02) silence = Math.Max(silence, Math.Abs(pcm[2 * i] / 32767.0));
        }
        Expect(error < tone / 50, $"the tone (error {error / tone:0.0000} of its energy)");
        Expect(silence < 0.02, $"nothing before it ({silence:0.000})");
        var wave = NatDexMoveMedia.DecodeWave(wem);
        var (waveRate, waveChannels, back) = NatDexMoveMedia.Wave(wave);
        Expect(waveRate == rate && waveChannels == channels && back.AsSpan().SequenceEqual(pcm), "as a WAVE file");

        int data = 20 + 0x42 + 8;
        void Unreadable(string what, byte[] bytes)
        {
            long memory = GC.GetAllocatedBytesForCurrentThread();
            try { WwiseVorbis.Decode(bytes); }
            catch (Exception e) when (SourceFiles.Unreadable(e))
            {
                Expect(GC.GetAllocatedBytesForCurrentThread() - memory < 4_000_000, what + " asks for too much memory");
                return;
            }
            throw new Exception("Wwise sound: " + what + " was taken");
        }
        byte[] With(int at, params byte[] v) { var x = (byte[])wem.Clone(); v.CopyTo(x, at); return x; }
        for (int n = 0; n < wem.Length; n += 7) Unreadable("cut at " + n, wem[..n]);
        foreach (int v in new[] { -1, int.MaxValue, 19_999_999 }) Unreadable("a length of " + v, With(20 + 0x18, BitConverter.GetBytes(v)));
        foreach (int at in new[] { 0x28, 0x2c }) foreach (int v in new[] { -1, int.MaxValue }) Unreadable("a place of " + v, With(20 + at, BitConverter.GetBytes(v)));
        foreach (byte v in new byte[] { 0, 5, 14, 255 }) Unreadable("block sizes of " + v, With(20 + 0x40, v, v));
        Unreadable("nine channels", With(22, 9, 0));
        Unreadable("no sound at all", new byte[5000]);
        // the first codebook's number: 10 bits after the count
        string why = null;
        try { NatDexMoveMedia.DecodeWave(With(data + 3, 0xff, (byte)(wem[data + 4] | 3)), "/x/ew0833.bnk"); }
        catch (Exception e) { why = SourceFiles.Why(e); }
        Expect(why != null && why.Contains("ew0833.bnk has a sound that cannot be decoded: Unknown Vorbis codebook 1023"), "an unknown codebook: " + why);
        var random = new Random(4);
        for (int k = 0; k < 2000; k++)
        {
            var x = (byte[])wem.Clone();
            for (int j = 0; j <= k % 5; j++) x[data + random.Next(x.Length - data)] = (byte)random.Next(256);
            try { WwiseVorbis.Decode(x); } catch (Exception e) when (SourceFiles.Unreadable(e)) { }
        }
    }
}
