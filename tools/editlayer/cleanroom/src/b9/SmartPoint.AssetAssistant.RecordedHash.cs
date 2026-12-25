// Clean-room implementation of RecordedHash.SwapEndian(uint), RecordedHash.Parse(string) and RecordedHash.Equals(object),
// written only from the clean-room batch 9 spec and
// its interface.

using System;

namespace SmartPoint.AssetAssistant
{
    public partial struct RecordedHash
    {
        /// <summary>Reverses the byte order of a 32-bit value.</summary>
        private static uint SwapEndian(uint x)
        {
            return (x >> 24)
                | ((x >> 8) & 0x0000FF00u)
                | ((x << 8) & 0x00FF0000u)
                | (x << 24);
        }

        /// <summary>
        /// Reads a 128-bit file hash from its 32 hexadecimal digits; what follows them is ignored. Null or empty
        /// text gives the default value.
        /// </summary>
        /// <exception cref="FormatException">The text is too short or has another character among the digits.</exception>
        public static global::SmartPoint.AssetAssistant.RecordedHash Parse(string hashString)
        {
            const int DigitsPerPart = 8;
            const int DigitCount = 4 * DigitsPerPart;

            if (string.IsNullOrEmpty(hashString))
                return default;
            if (hashString.Length < DigitCount)
                throw new FormatException($"A file hash has {DigitCount} hexadecimal digits, not {hashString.Length}: \"{hashString}\"");

            var parts = new uint[DigitCount / DigitsPerPart];
            for (int i = 0; i < DigitCount; i++)
            {
                char digit = hashString[i];
                int value = digit switch
                {
                    >= '0' and <= '9' => digit - '0',
                    >= 'a' and <= 'f' => digit - 'a' + 10,
                    >= 'A' and <= 'F' => digit - 'A' + 10,
                    _ => throw new FormatException($"'{digit}' is not a hexadecimal digit, in the file hash \"{hashString}\""),
                };

                // The first byte of a part is its lowest one, but within a byte the first digit is the higher half:
                // the eight digits fill the half bytes 1, 0, 3, 2, 5, 4, 7, 6.
                int halfByte = (i % DigitsPerPart) ^ 1;
                parts[i / DigitsPerPart] |= (uint)value << (4 * halfByte);
            }

            return new global::SmartPoint.AssetAssistant.RecordedHash(parts[0], parts[1], parts[2], parts[3]);
        }

        /// <summary>True for a boxed RecordedHash with the same four parts; false for anything else.</summary>
        // OURS (review fix): the shipped method tested for a boxed UnityEngine.Hash128, then unboxed it as a RecordedHash - so it
        // threw InvalidCastException for a Hash128 and answered false for every RecordedHash, itself included.
        public override bool Equals(object reference)
        {
            if (!(reference is global::SmartPoint.AssetAssistant.RecordedHash other))
            {
                return false;
            }

            return u0 == other.u0 && u1 == other.u1 && u2 == other.u2 && u3 == other.u3;
        }
    }
}
