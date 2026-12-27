// The number tables of AAC (ISO/IEC 14496-3): the twelve Huffman books and the widths of the frequency bands. Owned code.
//
// A book is kept the short way: its codes, sorted by length and then by value, are consecutive numbers, so how many codes each length has and the symbols in
// that order say everything. All twelve were checked code by code against another decoder.
using System;

namespace PcMusic
{
    internal sealed class AacBook
    {
        const int FastBits = 9;
        readonly ushort[] fast = new ushort[1 << FastBits];   // symbol << 4 | length, 0: a longer code
        readonly int[] first = new int[21], before = new int[21];
        readonly int[] counts;
        readonly short[] order;

        AacBook(int[] counts, short[] order)
        {
            this.counts = counts;
            this.order = order;
            int code = 0, seen = 0;
            for (int length = 1; length < counts.Length; length++)
            {
                code <<= 1;
                first[length] = code;
                before[length] = seen;
                for (int i = 0; i < counts[length]; i++, code++, seen++)
                    if (length <= FastBits)
                        for (int k = 0; k < 1 << (FastBits - length); k++) fast[(code << (FastBits - length)) + k] = (ushort)(order[seen] << 4 | length);
            }
        }

        /// <summary>The symbol at the reader's place.</summary>
        public int Read(ref AacBits bits)
        {
            int next = bits.Peek(19), f = fast[next >> (19 - FastBits)];
            if (f != 0) { bits.Skip(f & 15); return f >> 4; }
            for (int length = FastBits + 1; length < counts.Length; length++)
            {
                int i = (next >> (19 - length)) - first[length];
                if (i < counts[length]) { bits.Skip(length); return order[before[length] + i]; }
            }
            bits.Skip(19);   // (not reached: the books are complete)
            return 0;
        }

        /// <summary>Steps of the scale factors, 60 = no change.</summary>
        public static readonly AacBook Scale = new AacBook(new[] { 0, 1, 0, 1, 3, 2, 4, 3, 5, 4, 6, 6, 6, 5, 8, 4, 7, 3, 7, 46 }, new short[]
        {
            60, 59, 61, 58, 62, 57, 63, 56, 64, 55, 65, 66, 54, 67, 53, 68, 52, 69, 51, 70, 50, 49, 71, 72, 48, 73, 47, 74, 46, 76, 75, 77, 78, 45, 43, 44, 79,
            42, 41, 80, 40, 81, 39, 82, 38, 83, 37, 35, 85, 33, 36, 34, 84, 32, 87, 89, 30, 31, 86, 29, 26, 27, 28, 24, 88, 25, 22, 23, 90, 21, 19, 3, 1, 2, 0,
            98, 99, 100, 101, 102, 117, 97, 91, 92, 93, 94, 95, 96, 104, 111, 112, 113, 114, 115, 116, 110, 105, 106, 107, 108, 109, 118, 6, 8, 9, 10, 5, 103,
            120, 119, 4, 7, 15, 16, 18, 20, 17, 11, 12, 14, 13
        });

        public static readonly AacBook Spectrum1 = new AacBook(new[] { 0, 1, 0, 0, 0, 8, 0, 24, 0, 24, 8, 16 }, new short[]
        {
            40, 67, 13, 39, 49, 41, 37, 43, 31, 58, 22, 38, 46, 34, 42, 76, 36, 4, 28, 64, 48, 16, 44, 70, 32, 52, 50, 10, 68, 12, 66, 14, 30, 73, 19, 61, 51,
            47, 35, 33, 55, 65, 45, 25, 15, 7, 29, 59, 57, 21, 1, 27, 53, 69, 77, 23, 79, 5, 9, 75, 63, 11, 3, 17, 71, 60, 20, 24, 56, 80, 8, 72, 6, 0, 74, 62,
            26, 18, 2, 54, 78
        });

        public static readonly AacBook Spectrum2 = new AacBook(new[] { 0, 0, 0, 1, 1, 7, 24, 15, 19, 14 }, new short[]
        {
            40, 67, 13, 41, 37, 39, 31, 43, 49, 34, 22, 46, 42, 48, 38, 12, 58, 64, 4, 36, 70, 68, 32, 16, 50, 28, 14, 30, 10, 76, 52, 44, 66, 47, 65, 19, 33,
            61, 75, 71, 25, 29, 79, 15, 1, 11, 55, 73, 59, 21, 7, 17, 5, 3, 27, 69, 63, 45, 53, 23, 9, 51, 57, 35, 77, 60, 20, 56, 0, 24, 26, 80, 6, 62, 18, 8,
            72, 54, 2, 74, 78
        });

        public static readonly AacBook Spectrum3 = new AacBook(new[] { 0, 1, 0, 0, 4, 2, 6, 3, 5, 15, 15, 8, 9, 3, 3, 5, 2 }, new short[]
        {
            0, 27, 1, 9, 3, 36, 4, 12, 10, 30, 13, 28, 39, 40, 31, 37, 54, 2, 5, 63, 48, 7, 16, 45, 14, 66, 6, 21, 15, 18, 11, 57, 49, 22, 42, 43, 46, 33, 34,
            19, 67, 41, 64, 32, 8, 17, 75, 51, 29, 55, 25, 72, 52, 38, 58, 44, 76, 24, 23, 35, 73, 69, 78, 26, 79, 70, 50, 53, 20, 60, 47, 61, 68, 65, 80, 77,
            71, 59, 56, 74, 62
        });

        public static readonly AacBook Spectrum4 = new AacBook(new[] { 0, 0, 0, 0, 10, 6, 0, 9, 21, 8, 14, 11, 2 }, new short[]
        {
            40, 13, 37, 39, 31, 27, 36, 0, 4, 30, 28, 12, 1, 10, 3, 9, 67, 43, 49, 41, 66, 64, 48, 58, 16, 14, 42, 22, 32, 46, 38, 34, 63, 57, 45, 55, 11, 21, 5,
            15, 19, 29, 7, 33, 54, 2, 18, 6, 52, 76, 70, 44, 50, 68, 51, 75, 69, 25, 17, 73, 23, 61, 35, 79, 47, 59, 65, 53, 71, 77, 24, 72, 8, 60, 20, 56, 80,
            26, 78, 74, 62
        });

        public static readonly AacBook Spectrum5 = new AacBook(new[] { 0, 1, 0, 0, 4, 4, 0, 4, 12, 12, 12, 18, 10, 4 }, new short[]
        {
            40, 31, 49, 41, 39, 48, 32, 30, 50, 22, 42, 58, 38, 21, 59, 29, 51, 23, 57, 33, 47, 13, 67, 37, 43, 12, 52, 68, 28, 14, 66, 46, 34, 24, 60, 20, 56,
            11, 65, 25, 55, 69, 61, 15, 19, 36, 4, 77, 76, 3, 44, 75, 27, 53, 35, 5, 45, 64, 10, 16, 26, 2, 78, 54, 62, 70, 6, 18, 74, 63, 1, 7, 71, 17, 79, 73,
            9, 72, 8, 80, 0
        });

        public static readonly AacBook Spectrum6 = new AacBook(new[] { 0, 0, 0, 0, 9, 0, 16, 13, 8, 23, 8, 4 }, new short[]
        {
            40, 49, 39, 41, 31, 50, 32, 48, 30, 57, 59, 23, 21, 22, 33, 58, 47, 51, 38, 29, 42, 56, 24, 20, 60, 14, 68, 66, 34, 12, 52, 46, 28, 67, 13, 37, 43,
            69, 11, 25, 61, 65, 55, 19, 15, 70, 64, 10, 16, 45, 27, 77, 5, 3, 53, 75, 35, 36, 6, 2, 62, 18, 4, 78, 74, 26, 76, 54, 44, 9, 17, 63, 73, 71, 79, 7,
            1, 80, 8, 0, 72
        });

        public static readonly AacBook Spectrum7 = new AacBook(new[] { 0, 1, 0, 2, 1, 0, 4, 5, 10, 14, 15, 8, 4 }, new short[]
        {
            0, 8, 1, 9, 17, 10, 16, 2, 25, 11, 18, 24, 3, 19, 26, 12, 33, 13, 41, 27, 20, 4, 32, 34, 21, 42, 5, 49, 40, 14, 35, 29, 28, 43, 22, 50, 15, 30, 6,
            48, 36, 57, 37, 58, 44, 51, 23, 59, 52, 45, 38, 31, 56, 7, 53, 46, 60, 39, 47, 61, 62, 54, 55, 63
        });

        public static readonly AacBook Spectrum8 = new AacBook(new[] { 0, 0, 0, 1, 5, 7, 10, 14, 15, 8, 4 }, new short[]
        {
            9, 17, 8, 10, 1, 18, 0, 16, 2, 25, 11, 26, 19, 27, 33, 12, 34, 20, 24, 3, 35, 28, 42, 41, 21, 13, 43, 29, 36, 44, 4, 37, 32, 22, 50, 49, 14, 30, 51,
            45, 40, 52, 5, 38, 57, 58, 23, 53, 59, 15, 46, 31, 54, 60, 48, 39, 6, 61, 62, 55, 47, 56, 7, 63
        });

        public static readonly AacBook Spectrum9 = new AacBook(new[] { 0, 1, 0, 2, 1, 0, 4, 3, 8, 11, 20, 31, 38, 32, 14, 4 }, new short[]
        {
            0, 13, 1, 14, 27, 15, 26, 2, 40, 28, 16, 39, 3, 29, 41, 17, 53, 30, 18, 54, 42, 4, 52, 66, 31, 19, 43, 67, 79, 55, 5, 32, 65, 20, 44, 21, 105, 56,
            68, 80, 92, 6, 106, 34, 45, 33, 57, 118, 22, 93, 78, 69, 81, 107, 7, 119, 47, 58, 46, 8, 131, 82, 35, 70, 104, 91, 94, 132, 120, 108, 23, 95, 83, 71,
            60, 59, 48, 144, 73, 117, 109, 133, 36, 9, 145, 121, 84, 157, 61, 110, 24, 122, 134, 72, 96, 37, 25, 158, 146, 49, 74, 85, 111, 147, 10, 97, 159,
            130, 135, 62, 86, 38, 123, 124, 63, 143, 87, 50, 75, 112, 99, 161, 51, 148, 98, 160, 149, 136, 64, 100, 76, 11, 162, 88, 156, 137, 77, 101, 125, 12,
            150, 113, 126, 138, 102, 163, 89, 115, 151, 103, 90, 114, 139, 116, 127, 128, 129, 141, 165, 140, 152, 164, 153, 166, 167, 142, 154, 155, 168
        });

        public static readonly AacBook Spectrum10 = new AacBook(new[] { 0, 0, 0, 0, 3, 8, 14, 17, 25, 31, 41, 22, 8 }, new short[]
        {
            14, 15, 27, 28, 13, 1, 16, 41, 40, 29, 42, 26, 2, 30, 54, 17, 53, 0, 55, 43, 39, 3, 56, 31, 67, 18, 66, 68, 44, 69, 57, 80, 32, 81, 52, 79, 4, 19,
            45, 70, 82, 58, 83, 93, 46, 33, 71, 106, 94, 65, 92, 5, 105, 20, 107, 95, 59, 34, 84, 96, 21, 47, 108, 60, 72, 109, 73, 97, 85, 119, 78, 86, 120, 48,
            118, 35, 6, 110, 121, 61, 132, 22, 98, 111, 122, 99, 133, 74, 134, 36, 131, 49, 123, 87, 104, 62, 91, 145, 100, 146, 136, 23, 144, 124, 7, 112, 135,
            50, 75, 113, 148, 8, 147, 37, 101, 88, 137, 63, 24, 158, 125, 159, 149, 76, 160, 150, 161, 51, 89, 117, 138, 130, 157, 9, 64, 126, 162, 38, 114, 127,
            25, 151, 163, 102, 77, 90, 139, 115, 164, 10, 103, 143, 140, 152, 153, 11, 154, 128, 141, 156, 116, 165, 142, 129, 155, 167, 12, 166, 168
        });

        public static readonly AacBook Spectrum11 = new AacBook(new[] { 0, 0, 0, 0, 2, 6, 7, 16, 59, 55, 95, 43, 6 }, new short[]
        {
            0, 18, 288, 17, 1, 35, 19, 36, 20, 52, 53, 34, 37, 2, 54, 69, 21, 70, 38, 71, 55, 51, 3, 86, 87, 39, 72, 22, 88, 56, 89, 73, 104, 40, 103, 105, 57,
            23, 84, 67, 277, 275, 276, 106, 278, 68, 74, 4, 50, 90, 101, 279, 274, 280, 41, 121, 58, 107, 91, 118, 282, 122, 120, 281, 135, 33, 24, 75, 283, 123,
            284, 152, 273, 108, 169, 42, 92, 186, 285, 139, 138, 59, 85, 286, 203, 124, 76, 109, 125, 5, 140, 287, 220, 25, 137, 254, 93, 237, 60, 141, 126, 43,
            142, 155, 156, 271, 77, 110, 102, 157, 94, 143, 127, 26, 173, 6, 172, 154, 158, 78, 44, 159, 61, 111, 174, 144, 175, 160, 190, 27, 119, 176, 128, 62,
            95, 171, 79, 189, 223, 112, 224, 45, 272, 96, 192, 191, 161, 129, 145, 16, 81, 7, 64, 193, 222, 225, 207, 47, 226, 146, 113, 178, 177, 240, 208, 28,
            80, 188, 63, 30, 206, 130, 65, 97, 98, 242, 82, 194, 241, 209, 227, 210, 136, 195, 46, 162, 243, 115, 180, 257, 147, 163, 244, 179, 99, 196, 239, 48,
            114, 29, 229, 8, 228, 131, 211, 132, 258, 205, 116, 49, 260, 259, 31, 164, 83, 245, 149, 230, 148, 100, 66, 181, 197, 212, 261, 262, 150, 256, 133,
            153, 9, 166, 165, 213, 246, 183, 247, 214, 117, 134, 167, 263, 198, 201, 32, 182, 184, 232, 231, 200, 199, 151, 249, 233, 217, 264, 248, 170, 215,
            168, 10, 216, 187, 218, 185, 234, 13, 250, 265, 266, 202, 251, 221, 11, 235, 267, 268, 219, 238, 252, 236, 204, 253, 14, 12, 269, 255, 15, 270
        });

        /// <summary>By the number of the book; 0 has no codes.</summary>
        public static readonly AacBook[] Spectrum =
            { null, Spectrum1, Spectrum2, Spectrum3, Spectrum4, Spectrum5, Spectrum6, Spectrum7, Spectrum8, Spectrum9, Spectrum10, Spectrum11 };
    }

    /// <summary>Where the bands start, by the number of the sample rate (0: 96000 ... 12: 7350).</summary>
    internal static class AacBands
    {
        public static readonly int[] Rates = { 96000, 88200, 64000, 48000, 44100, 32000, 24000, 22050, 16000, 12000, 11025, 8000, 7350 };
        // the highest band that noise shaping (TNS) reaches
        public static readonly int[] TnsLong = { 31, 31, 34, 40, 42, 51, 46, 46, 42, 42, 42, 39, 39 };
        public static readonly int[] TnsShort = { 9, 9, 10, 14, 14, 14, 14, 14, 14, 14, 14, 14, 14 };

        // widths of the bands one after the other, "width x count"
        static readonly int[] Long96 = Starts("4x14 8x5 12x5 16x2 24x1 28x1 36x1 44x1 64x11", 1024);
        static readonly int[] Long64 = Starts("4x14 8x4 12x3 16x3 20x1 24x2 28x1 36x1 40x18", 1024);
        static readonly int[] Long48 = Starts("4x10 8x7 12x4 16x2 20x2 24x2 28x2 32x19 96x1", 1024);
        static readonly int[] Long32 = Starts("4x10 8x7 12x4 16x2 20x2 24x2 28x2 32x22", 1024);
        static readonly int[] Long24 = Starts("4x11 8x10 12x4 16x3 20x2 24x2 28x2 32x1 36x2 40x1 44x1 48x1 52x2 64x5", 1024);
        static readonly int[] Long16 = Starts("8x11 12x9 16x4 20x3 24x2 28x2 32x1 36x1 40x2 44x1 48x1 52x1 56x1 60x1 64x3", 1024);
        static readonly int[] Long8 = Starts("12x13 16x7 20x4 24x3 28x2 32x1 36x2 40x1 44x1 48x1 52x1 56x1 60x1 64x1 80x1", 1024);
        static readonly int[] Short96 = Starts("4x6 8x3 16x1 28x1 36x1", 128);
        static readonly int[] Short48 = Starts("4x5 8x3 12x3 16x3", 128);
        static readonly int[] Short24 = Starts("4x7 8x3 12x2 16x2 20x1", 128);
        static readonly int[] Short16 = Starts("4x8 8x2 12x2 16x1 20x2", 128);
        static readonly int[] Short8 = Starts("4x7 8x4 12x1 16x1 20x2", 128);

        public static readonly int[][] Long = { Long96, Long96, Long64, Long48, Long48, Long32, Long24, Long24, Long16, Long16, Long16, Long8, Long8 };
        public static readonly int[][] Short = { Short96, Short96, Short96, Short48, Short48, Short48, Short24, Short24, Short16, Short16, Short16, Short8, Short8 };

        static int[] Starts(string widths, int all)
        {
            var starts = new System.Collections.Generic.List<int> { 0 };
            foreach (string part in widths.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries))
            {
                int x = part.IndexOf('x'), width = int.Parse(part.Substring(0, x)), count = int.Parse(part.Substring(x + 1));
                for (int i = 0; i < count; i++) starts.Add(starts[starts.Count - 1] + width);
            }
            if (starts[starts.Count - 1] != all) throw new InvalidOperationException("The band widths " + widths + " do not fill " + all + ".");
            return starts.ToArray();
        }
    }
}
