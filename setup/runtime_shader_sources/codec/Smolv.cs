// Lustre's format-based C# SMOL-V codec. NOT game code. SMOL-V format: Aras Pranckevicius, MIT.
// Port of the local Python reference, with bounded decoding and structural checks; no shader payloads are embedded.
using System;
using System.Collections.Generic;
using System.IO;

namespace Lustre.Shaders
{
    public static class Smolv
    {
        const uint Magic = 0x534d4f4c, SpirvMagic = 0x07230203;
        const int MaximumBytes = 64 * 1024 * 1024;
        static readonly int[] SwapPairs = { 71, 0, 61, 1, 62, 2, 65, 3, 79, 4, 72, 7, 248, 8, 59, 9, 133, 10, 129, 11, 32, 14, 127, 15 };

        static int Remap(int opcode)
        {
            for (int i = 0; i < SwapPairs.Length; i += 2)
            {
                if (opcode == SwapPairs[i]) return SwapPairs[i + 1];
                if (opcode == SwapPairs[i + 1]) return SwapPairs[i];
            }
            return opcode;
        }
        static int LengthAdjustment(int op) => op == 79 || op == 13 ? 4 : op == 71 ? 2 : op == 61 || op == 65 ? 3 : 0;
        static int DecorationExtra(uint decoration) => decoration == 0 || decoration >= 2 && decoration <= 5 ? 0 :
            decoration >= 29 && decoration <= 37 ? 1 : -1;
        static uint Zig(uint value) { int signed = unchecked((int)value); return unchecked((uint)((signed << 1) ^ (signed >> 31))); }
        static uint Unzig(uint value) => (value >> 1) ^ unchecked((uint)-(int)(value & 1));
        static uint Add(uint a, uint b) => unchecked(a + b);
        static uint Sub(uint a, uint b) => unchecked(a - b);
        static byte Flags(int op) => op < OpcodeTables.Flags.Length ? OpcodeTables.Flags[op] : (byte)0;
        static int Delta(int op) => op < OpcodeTables.Deltas.Length ? OpcodeTables.Deltas[op] : 0;
        static void Need(bool condition, string reason) { if (!condition) throw new InvalidDataException(reason); }

        sealed class Reader
        {
            readonly byte[] data;
            public int Position;
            public int Length => data.Length;
            public Reader(byte[] value) { data = value; }
            public byte Byte()
            {
                Need(Position < data.Length, "Truncated SMOL-V stream");
                return data[Position++];
            }
            public uint Word()
            {
                Need(Position <= data.Length - 4, "Truncated SMOL-V word");
                uint word = (uint)(data[Position] | data[Position + 1] << 8 | data[Position + 2] << 16 | data[Position + 3] << 24);
                Position += 4; return word;
            }
            public uint Varint()
            {
                uint value = 0;
                for (int shift = 0; shift <= 28; shift += 7)
                {
                    byte b = Byte();
                    Need(shift != 28 || b <= 15, "Overflowing SMOL-V varint");
                    value |= (uint)(b & 127) << shift;
                    if ((b & 128) == 0) return value;
                }
                throw new InvalidDataException("Overflowing SMOL-V varint");
            }
        }
        static void Word(List<byte> output, uint value)
        {
            output.Add((byte)value); output.Add((byte)(value >> 8)); output.Add((byte)(value >> 16)); output.Add((byte)(value >> 24));
        }
        static void Varint(List<byte> output, uint value)
        {
            while (value > 127) { output.Add((byte)((value & 127) | 128)); value >>= 7; }
            output.Add((byte)value);
        }
        static uint[] Words(byte[] input)
        {
            Need(input != null && input.Length >= 20 && input.Length <= MaximumBytes && input.Length % 4 == 0, "Invalid SPIR-V size");
            var result = new uint[input.Length / 4];
            var reader = new Reader(input);
            for (int i = 0; i < result.Length; i++) result[i] = reader.Word();
            Need(result[0] == SpirvMagic, "Not SPIR-V");
            return result;
        }

        public static byte[] Decode(byte[] input)
        {
            Need(input != null && input.Length >= 24 && input.Length <= MaximumBytes, "Invalid SMOL-V size");
            var reader = new Reader(input);
            Need(reader.Word() == Magic, "Not SMOL-V");
            uint version = reader.Word();
            Need(version >> 24 == 1, "Unsupported SMOL-V encoding version");
            uint generator = reader.Word(), bound = reader.Word(), schema = reader.Word(), size = reader.Word();
            Need(size >= 20 && size <= MaximumBytes && size % 4 == 0, "Invalid decoded SMOL-V size");
            int wordCount = (int)size / 4;
            var words = new List<uint>(wordCount) { SpirvMagic, version & 0x00ffffff, generator, bound, schema };
            uint previousResult = 0, previousDecoration = 0;
            while (reader.Position < reader.Length)
            {
                uint value = reader.Varint();
                int op = Remap((int)(((value >> 4) & 0xfff0) | (value & 15)));
                int count = (int)(((value >> 20) << 4) | ((value >> 4) & 15)) + 1 + LengthAdjustment(op);
                Need(count <= 65535 && count <= wordCount - words.Count, "Invalid SMOL-V instruction length");
                byte flags = Flags(op);
                var instruction = new List<uint>(count) { ((uint)count << 16) | (uint)(op == 13 ? 79 : op) };
                if ((flags & 2) != 0) instruction.Add(reader.Varint());
                if ((flags & 1) != 0) { previousResult = Add(previousResult, Unzig(reader.Varint())); instruction.Add(previousResult); }
                if (op == 71 || op == 72) { previousDecoration = Add(previousDecoration, Unzig(reader.Varint())); instruction.Add(previousDecoration); }
                if (op == 72)
                {
                    int members = reader.Byte();
                    Need(members > 0, "Empty SMOL-V member decoration group");
                    uint previousIndex = 0, previousOffset = 0;
                    for (int member = 0; member < members; member++)
                    {
                        previousIndex = Add(previousIndex, reader.Varint());
                        uint decoration = reader.Varint();
                        int extra = DecorationExtra(decoration);
                        if (extra < 0) { uint raw = reader.Varint(); Need(raw <= 65531, "Invalid SMOL-V decoration length"); extra = (int)raw; }
                        Need(4 + extra <= wordCount - words.Count, "SMOL-V decorations exceed decoded size");
                        words.Add(((uint)(4 + extra) << 16) | 72); words.Add(previousDecoration); words.Add(previousIndex); words.Add(decoration);
                        if (decoration == 35) { previousOffset = Add(previousOffset, reader.Varint()); words.Add(previousOffset); }
                        else for (int i = 0; i < extra; i++) words.Add(reader.Varint());
                    }
                    continue;
                }
                Need(instruction.Count <= count, "SMOL-V operands exceed instruction length");
                for (int i = 0; i < Delta(op) && instruction.Count < count; i++) instruction.Add(Sub(previousResult, Unzig(reader.Varint())));
                if (op == 13)
                {
                    Need(count >= 5 && count <= 9 && instruction.Count == 5, "Invalid compact SMOL-V swizzle");
                    byte swizzle = reader.Byte();
                    for (int i = 0; i < count - 5; i++) instruction.Add((uint)((swizzle >> (6 - 2 * i)) & 3));
                }
                else while (instruction.Count < count) instruction.Add((flags & 4) != 0 ? reader.Varint() : reader.Word());
                words.AddRange(instruction);
            }
            Need(words.Count == wordCount, "Decoded SMOL-V size does not match its header");
            var output = new List<byte>((int)size);
            foreach (uint word in words) Word(output, word);
            return output.ToArray();
        }

        static int InstructionSize(uint[] words, int at)
        {
            int size = (int)(words[at] >> 16);
            Need(size > 0 && size <= words.Length - at, "Invalid SPIR-V instruction length");
            return size;
        }
        public static byte[] Encode(byte[] input)
        {
            uint[] words = Words(input);
            var output = new List<byte>(input.Length);
            Word(output, Magic); Word(output, (words[1] & 0x00ffffff) | 1u << 24);
            Word(output, words[2]); Word(output, words[3]); Word(output, words[4]); Word(output, (uint)input.Length);
            uint previousResult = 0, previousDecoration = 0;
            int position = 5;
            while (position < words.Length)
            {
                int count = InstructionSize(words, position), op = (int)(words[position] & 65535);
                int swizzle = -1;
                if (op == 79 && count >= 5 && count <= 9)
                {
                    uint a = count > 5 ? words[position + 5] : 0, b = count > 6 ? words[position + 6] : 0;
                    uint c = count > 7 ? words[position + 7] : 0, d = count > 8 ? words[position + 8] : 0;
                    if (a < 4 && b < 4 && c < 4 && d < 4) { op = 13; swizzle = (int)((a << 6) | (b << 4) | (c << 2) | d); }
                }
                int length = count - 1 - LengthAdjustment(op), remapped = Remap(op);
                Need(length >= 0, "Invalid SPIR-V length for SMOL-V opcode");
                Varint(output, ((uint)(length >> 4) << 20) | ((uint)(remapped >> 4) << 8) | ((uint)(length & 15) << 4) | (uint)(remapped & 15));
                byte flags = Flags(op);
                int cursor = position + 1, end = position + count;
                int prefix = ((flags & 2) != 0 ? 1 : 0) + ((flags & 1) != 0 ? 1 : 0) + (op == 71 || op == 72 ? 1 : 0);
                Need(prefix <= end - cursor, "Truncated SPIR-V instruction prefix");
                if ((flags & 2) != 0) Varint(output, words[cursor++]);
                if ((flags & 1) != 0) { uint value = words[cursor++]; Varint(output, Zig(Sub(value, previousResult))); previousResult = value; }
                if (op == 71 || op == 72) { uint value = words[cursor++]; Varint(output, Zig(Sub(value, previousDecoration))); previousDecoration = value; }
                if (op == 72)
                {
                    Need(count >= 4, "Truncated SPIR-V member decoration");
                    uint target = words[position + 1], previousIndex = 0, previousOffset = 0;
                    int countAt = output.Count, members = 0, next = position; output.Add(0);
                    while (next < words.Length && members < 255)
                    {
                        int memberCount = InstructionSize(words, next);
                        if ((words[next] & 65535) != 72) break;
                        Need(memberCount >= 4, "Truncated SPIR-V member decoration");
                        if (words[next + 1] != target) break;
                        uint index = words[next + 2], decoration = words[next + 3];
                        Varint(output, Sub(index, previousIndex)); previousIndex = index; Varint(output, decoration);
                        int extra = DecorationExtra(decoration);
                        if (extra < 0) Varint(output, (uint)(memberCount - 4));
                        else Need(memberCount == extra + 4, "Invalid SPIR-V decoration length");
                        if (decoration == 35)
                        {
                            Varint(output, Sub(words[next + 4], previousOffset)); previousOffset = words[next + 4];
                        }
                        else for (int i = 4; i < memberCount; i++) Varint(output, words[next + i]);
                        next += memberCount; members++;
                    }
                    output[countAt] = (byte)members; position = next; continue;
                }
                for (int i = 0; i < Delta(op) && cursor < end; i++) Varint(output, Zig(Sub(previousResult, words[cursor++])));
                if (swizzle >= 0) output.Add((byte)swizzle);
                else while (cursor < end) { if ((flags & 4) != 0) Varint(output, words[cursor++]); else Word(output, words[cursor++]); }
                position = end;
            }
            return output.ToArray();
        }
    }
}
