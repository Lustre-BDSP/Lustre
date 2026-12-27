// The list of sounds of a 3DS game (.bcsar): which stream file each number plays, and in X and Y where it loops. Owned code.
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace PcMusic
{
    internal sealed class N3dsSoundList
    {
        public struct Sound
        {
            /// <summary>The stream's file as the game names it, "stream/bgm_xy_t_01.aac"; null: not a stream (a sequence or a wave).</summary>
            public string File;
            /// <summary>In samples; -1: not said here (a .bcstm says it itself).</summary>
            public long LoopStart, LoopEnd;
        }

        const int Streams = 0x2201, SoundTable = 0x2100, FileTable = 0x2106, Outside = 0x220D;
        const int MostSounds = 1 << 16;   // (the games: 2721, and their own tables number them with 16 bits)
        readonly byte[] b;
        public readonly Sound[] Sounds;

        public N3dsSoundList(byte[] data)
        {
            b = data;
            if (b.Length < 0x40 || b[0] != 'C' || b[1] != 'S' || b[2] != 'A' || b[3] != 'R') throw Broken();
            long info = -1;
            int parts = U16(0x10);
            for (int i = 0; i < parts && i < 8; i++) if (U16(0x14 + i * 12) == 0x2001) info = U32(0x18 + i * 12) + 8L;
            if (info < 0) throw Broken();
            long sounds = -1, files = -1;
            for (int i = 0; i < 8; i++)
            {
                int type = U16(info + i * 8);
                if (type == SoundTable) sounds = info + U32(info + i * 8 + 4);
                else if (type == FileTable) files = info + U32(info + i * 8 + 4);
            }
            if (sounds < 0 || files < 0) throw Broken();
            long count = U32(sounds), fileCount = U32(files);
            if (count > MostSounds || count > b.Length / 8 || fileCount > b.Length / 8) throw Broken();
            Sounds = new Sound[count];
            for (int i = 0; i < count; i++)
            {
                Sounds[i] = new Sound { LoopStart = -1, LoopEnd = -1 };
                long s = sounds + U32(sounds + 8 + i * 8L), file = U32(s);
                if (U16(s + 12) != Streams || file >= fileCount) continue;
                long f = files + U32(files + 8 + file * 8);
                if (U16(f) != Outside) continue;
                Sounds[i].File = Text(f + U32(f + 4));
                ReadLoop(s + U32(s + 16), ref Sounds[i]);
            }
        }

        // A word of bits says which values follow: 1 the coding (its second byte: it loops), 2 the loop's start, 4 its end. The newer games have no such words here.
        void ReadLoop(long detail, ref Sound s)
        {
            if (detail > b.Length - 0x14 || U16(detail + 4) != 0x0101) return;
            long place = detail + 12;
            if (U32(place) != 7 || place > b.Length - 16) return;
            if ((U32(place + 4) >> 8 & 0xFF) != 1) return;
            s.LoopStart = U32(place + 8);
            s.LoopEnd = U32(place + 12);
        }

        string Text(long at)
        {
            if (at < 0) throw Broken();
            long end = at;
            while (end < b.Length && b[end] != 0 && end - at < 256) end++;
            if (end >= b.Length) throw Broken();
            return Encoding.ASCII.GetString(b, (int)at, (int)(end - at));
        }

        int U16(long at) => at < 0 || at > b.Length - 2 ? throw Broken() : b[at] | b[at + 1] << 8;
        uint U32(long at) => at < 0 || at > b.Length - 4 ? throw Broken() : (uint)(b[at] | b[at + 1] << 8 | b[at + 2] << 16 | b[at + 3] << 24);
        static InvalidDataException Broken() => new InvalidDataException("The list of sounds in this copy is damaged.");
    }
}
