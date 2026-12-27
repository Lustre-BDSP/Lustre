// WwiseVorbis: a tone of our own (left 441 Hz from 0.05 s on, right 882 Hz, 0.25 s), written by libvorbis and packed as Wwise packs it; and damaged
// copies of it, which must end as "unreadable", quickly and without much memory.
// It has a single Vorbis mode; as in the games (721 of 721 such sounds), each audio packet still starts with one bit for it.
using System;
using System.IO;
using PcConvert;

static class WwiseSoundChecks
{
    const string Tone =
        "UklGRrgDAABXQVZFZm10IEIAAAD//wIAIlYAAIcNAAAAAAAAMAAAAAAAAACJFQAAAAAAAAAAAAAAAAAAAAAAAKcAAAAAAAAAAAAAAAAAAAAAAAAACgpkYXRhYgMAAKUAJBFIMAECCSiw" +
        "AAMNOPAABBFIMAECCSiwAAMNOPAABEjx1JNPPwEVlFBDEYWGUUcFBiJkJhAogAIDGQBwgJAgBQAUFhhKF7oghAjSRZDFAxdO3HjihhM6tAYiZCZAKIYICdkAMEFRIR0ALC4wShe6IIQI" +
        "0kWQxQMXTtx44oYTOrSAAAAA4AMAHwAACQYQEBHNXIbGBkeHxwdIiMgICSCAAAAAAAAAIgCsug6O/UMPN2WvDjw7AAAAAADwRyvtW2m3W/lkQPnMZwIAFgDMyraP/cmGm/K+EGAAAAAA" +
        "AACQ9z8BmwBihYnzBQAWzMq2j/3JhpvyvhBsDvp/uXs88nXvd3NPH3LMoz/6//+VRzmmTpVj6gTL1WeOnOjQpQOA19tNP5jlYN4NtpveboYOZjlYXXt8u+lHfwwdO14OVtce32760R9D" +
        "x46X41fXHr+6th/9MXTseDlYXXv86qYf/TF07Hg5fl57fLu2tz+Gjh0vB6u741c3/ehm6NjxoYN5LTgAcnPuKGoA/cEKs7SDfX/S655D7xUxZgAOwAAAwAEAsBIAgDuOQav/7/ROqwAA" +
        "+g6ITjMbWwmFRwIuAHZzyd6YACRPgFnawb4/6XXPofeKGDMggAEAAAAAAKzU9wCoMdA5/1WoDgAgfwAtAHZzyV7pAJIPwiztYN+f9Lrn0HtFjBkQwAAAAAAAAPr9ACDcsGvCzdYAAPwJ" +
        "AC4AdnPJ3pgAJE+AWdrBvj/pdc+h94oYMyCAAQAAAAAArDgMAKje6pJrZHQEAOAPAC0AdnPJXqkAkk+AWdrBvj/pdc+h94oYMyCAAQAAAAAA2B8AHP6uJc2iVQAA+RMALQB2c8nemAAk" +
        "T4BZ2sG+P+l1z6H3ihgzIIABAAAAAACs1PcAqFG9+5IFAAB9AwAtAHZzyV6pAJJPgFnawb4/6XXPofeKGDMggAEAAAAAANgPANwwix5abQ0A4PwOACkAdnPJnlUAyRdglnaw70963XPo" +
        "fSKGbPD/Lb8AYAAAAAAAQHgMAQC4vAFfAFpp5moWAP2NCqWww/9H/3QZy2BDseMPtjUsT355sgAwAH8AQHzX8bkMREUB8p1GLtsDevX+Aohcv13/6PK98nk5WjRm0THXHXO7/tF538to" +
        "OSqtWqvG7X6bPhWFSI8J";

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
