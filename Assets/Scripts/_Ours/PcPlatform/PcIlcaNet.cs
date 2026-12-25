#if !SWITCH
using System;
using System.Numerics;
using System.Security.Cryptography;
using System.Text;
using UnityEngine;

namespace PcPlatform
{
    /// <summary>
    /// (PC) Answers for the game's own network library. The PC stands for a console without internet and without a paid online
    /// licence, whose storage for downloaded news exists and is empty. No member blocks.
    /// </summary>
    public static class PcIlcaNet
    {
        #region Error messages

        private static bool errorsQuiet;

        /// <summary>Keeps errors quiet (true) or shows them again (false).</summary>
        public static void ErrorViewerDispCancelControl(bool on)
        {
            errorsQuiet = on;
        }

        /// <summary>(PC) A log line in place of the console's error window.</summary>
        public static void ShowApplicationError(uint code, string dialog, string screen, string lang)
        {
            if (!errorsQuiet)
                PcConfig.Log($"[IlcaNet] application error {code} ({lang}): {dialog} / {screen}");
        }

        // A console result holds the module in its low 9 bits and the description in the 13 bits above.
        private static uint MakeResult(uint module, uint description)
        {
            return module | description << 9;
        }

        private static void ShowError(uint result)
        {
            if (!errorsQuiet)
                PcConfig.Log($"[IlcaNet] error 0x{result:X8} (module {result & 0x1FF}, description {result >> 9 & 0x1FFF})");
        }

        #endregion

        #region Clock

        /// <summary>Seconds since 1970-01-01 UTC. (PC) From the system's clock.</summary>
        public static long InternetCurrentTime()
        {
            return DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        }

        #endregion

        #region Online licence

        private const int LicenceCheckFailed = -3;
        private static readonly uint LicenceError = MakeResult(124, 59);

        private static bool licenceAsked;

        /// <summary>Starts the question whether the user has an online licence.</summary>
        public static bool LicLoadAsync(nn.account.UserHandle user)
        {
            licenceAsked = true;
            return true;
        }

        /// <summary>Whether the answer is there. (PC) At once, after the first question.</summary>
        public static bool LicWait()
        {
            return licenceAsked;
        }

        /// <summary>The answer. (PC) The question always fails.</summary>
        public static int LicGetKind()
        {
            ShowError(LicenceError);
            return LicenceCheckFailed;
        }

        #endregion

        #region Downloaded-news storage

        private const uint MaxNewsIndex = 99;           // highest folder and file number
        private const uint Success = 0;
        private static readonly uint AlreadyMounted = MakeResult(122, 4);

        private static bool newsMounted;
        private static uint newsMountResult = Success;
        private static bool newsRequestRunning;

        /// <summary>Mounts the storage; the Check functions tell how it went.</summary>
        public static void BcatMount()
        {
            newsMountResult = newsMounted ? AlreadyMounted : Success;
            newsMounted = true;
        }

        /// <summary>The last mount's outcome: 0 = success, -1 = an error, which is shown.</summary>
        public static int BcatMountCheck2()
        {
            if (newsMountResult == Success)
                return 0;
            ShowError(newsMountResult);
            return -1;
        }

        /// <summary>Shows the last mount's outcome, success too.</summary>
        public static void BcatMountCheck3()
        {
            ShowError(newsMountResult);
        }

        /// <summary>Unmounts the storage; the last mount's outcome stays readable.</summary>
        public static void BcatUnmount()
        {
            newsMounted = false;
        }

        /// <summary>Reads the list of news folders. (PC) There are none.</summary>
        public static void BcatEnumerateAll()
        {
            if (!newsMounted)
                throw new NnAbortException("BcatEnumerateAll: the news storage is not mounted");
        }

        /// <summary>A network request that is waited for. (PC) It ends at once, with no effect.</summary>
        public static void BcatGetStart2()
        {
        }

        /// <summary>Begins a request; false if one is under way.</summary>
        public static bool BcatGetStart2x1()
        {
            if (newsRequestRunning)
                return false;
            newsRequestRunning = true;
            return true;
        }

        /// <summary>Whether the request is over. (PC) Always.</summary>
        public static bool BcatGetStart2x2()
        {
            newsRequestRunning = false;
            return true;
        }

        /// <summary>The number of files in a folder. (PC) No folder can be opened: -3, or -1 for an invalid number.</summary>
        public static int BcatFileCountGet(uint dirNum)
        {
            return dirNum > MaxNewsIndex ? -1 : -3;
        }

        /// <summary>The file names of a folder. (PC) No folder can be opened: -3, or -2 for an invalid number.</summary>
        public static int BcatFileCountListGet(uint dirNum, byte[] fileNameArray)
        {
            return dirNum > MaxNewsIndex ? -2 : -3;
        }

        /// <summary>The size of a file. (PC) No file exists: -3, or -1 / -2 for an invalid folder / file number.</summary>
        public static long BcatFileSizeGet(uint dirNum, uint fileNum)
        {
            if (dirNum > MaxNewsIndex)
                return -1;
            return fileNum > MaxNewsIndex ? -2 : -3;
        }

        /// <summary>Reads a file. (PC) No file exists: -5, or -1 to -4 for the first invalid argument.</summary>
        public static int BcatFileRead(uint dirnum, uint filenum, byte[] data, int dataMaxSize)
        {
            if (dirnum > MaxNewsIndex)
                return -1;
            if (filenum > MaxNewsIndex)
                return -2;
            if (data == null)
                return -3;
            return dataMaxSize < 1 ? -4 : -5;
        }

        #endregion

        #region On-screen keyboard inside the picture

        private const int KeyboardOpen = 0;
        private const int KeyboardDecided = 1;
        private const int KeyboardClosed = 2;

        private static readonly StringBuilder keyboardText = new StringBuilder();
        private static uint keyboardMaxLength;
        private static int keyboardState = KeyboardClosed;

        /// <summary>Opens the keyboard with an empty text. (PC) A plain text entry with the real keyboard.</summary>
        public static void SwkbdInitialize(uint textMaxLength)
        {
            keyboardText.Clear();
            keyboardMaxLength = textMaxLength;
            keyboardState = KeyboardOpen;
        }

        /// <summary>
        /// Once per frame: takes the typed characters and gives the text as zero-terminated UTF-8, with its size without the zero.
        /// Returns 0 = still open, 1 = decided (Return or Escape), 2 = not open.
        /// </summary>
        public static int SwkbdUpdate(byte[] text, ref int size)
        {
            if (keyboardState == KeyboardOpen)
            {
                TypeCharacters(Input.inputString);
                if (Input.GetKeyDown(KeyCode.Escape))
                    keyboardState = KeyboardDecided;
            }

            byte[] utf8 = Encoding.UTF8.GetBytes(keyboardText.ToString());
            size = Math.Min(utf8.Length, text.Length - 1);
            while (size > 0 && size < utf8.Length && (utf8[size] & 0xC0) == 0x80)
                size--;             // do not cut inside a character
            Array.Copy(utf8, text, size);
            text[size] = 0;
            return keyboardState;
        }

        /// <summary>Closes the keyboard; its text stays until it is opened again.</summary>
        public static void SwkbdFinalize()
        {
            keyboardState = KeyboardClosed;
        }

        /// <summary>The keyboard's picture. (PC) There is none.</summary>
        public static bool SwkbdGetImage(out IntPtr buff, out int size)
        {
            buff = IntPtr.Zero;
            size = 0;
            return false;
        }

        // Characters outside the basic plane come as two units, which are added and removed together.
        private static void TypeCharacters(string typed)
        {
            foreach (char c in typed)
            {
                int length = keyboardText.Length;
                switch (c)
                {
                    case '\n':
                    case '\r':
                        keyboardState = KeyboardDecided;
                        return;
                    case '\b':
                        if (length > 0)
                            keyboardText.Length -= char.IsLowSurrogate(keyboardText[length - 1]) && length > 1 ? 2 : 1;
                        break;
                    case '\u001B':
                        break;      // the Escape key decides, it is no text
                    default:
                        bool fits = length + (char.IsHighSurrogate(c) ? 2 : 1) <= keyboardMaxLength;
                        bool orphan = char.IsLowSurrogate(c) && (length == 0 || !char.IsHighSurrogate(keyboardText[length - 1]));
                        if (fits && !orphan)
                            keyboardText.Append(c);
                        break;
                }
            }
        }

        #endregion

        #region Numbers in the network data

        // Other players' games read these numbers, so every bit counts.

        public static uint FP32ToB(float src)
        {
            return unchecked((uint)BitConverter.SingleToInt32Bits(src));
        }

        public static float BToFP32(uint src)
        {
            return BitConverter.Int32BitsToSingle(unchecked((int)src));
        }

        public static ulong FP64ToB(double src)
        {
            return unchecked((ulong)BitConverter.DoubleToInt64Bits(src));
        }

        public static double BToFP64(ulong src)
        {
            return BitConverter.Int64BitsToDouble(unchecked((long)src));
        }

        /// <summary>The upper 24 bits of a float; the lowest 8 are dropped without rounding.</summary>
        public static uint FP32toFP24(float src)
        {
            return FP32ToB(src) >> 8;
        }

        /// <summary>The float with these upper 24 bits, in the middle of the range that the dropped 8 bits leave open.</summary>
        public static float FP24toFP32(uint src)
        {
            return BToFP32(unchecked(src << 8) | 0x80);
        }

        // The 16-bit format is IEEE half precision, except that the highest exponent holds ordinary numbers too: there is no
        // infinity or NaN, and the largest number is 131008.
        private const uint HalfSign = 0x8000;
        private const uint HalfLargest = 0x7FFF;
        private const uint HalfSmallestNormal = 0x0400;                     // 2^-14; below it the numbers are multiples of 2^-24
        private const uint FloatSmallestNormalHalf = 0x38800000;            // 2^-14 as a float
        private const uint ExponentShift = (127 - 15) << 23;                // between the two exponent biases, in float bits
        private const int FractionShift = 23 - 10;                          // fraction bits that only the float has
        private const float HalfSteps = 1 << 24;

        /// <summary>The exact value of a number in the 16-bit format.</summary>
        public static float FP16toFP32(ushort src)
        {
            uint size = src & HalfLargest;
            uint bits = size < HalfSmallestNormal ? FP32ToB(size / HalfSteps) : (size << FractionShift) + ExponentShift;
            return BToFP32(bits | (src & HalfSign) << 16);
        }

        /// <summary>The nearest number of the 16-bit format; the one farther from zero if two are equally near.</summary>
        public static ushort FP32toFP16(float src)
        {
            uint bits = FP32ToB(src);
            uint sign = bits >> 16 & HalfSign;
            uint size = bits & 0x7FFFFFFF;

            uint half;
            if (size < FloatSmallestNormalHalf)
                half = (uint)Math.Round((double)BToFP32(size) * HalfSteps, MidpointRounding.AwayFromZero);
            else        // adding half a step carries into the exponent where it has to
                half = Math.Min((size - ExponentShift + (1u << (FractionShift - 1))) >> FractionShift, HalfLargest);
            return (ushort)(sign | half);
        }

        #endregion

        #region Signature check

        private const int RsaBytes = 256;               // 2048 bits
        private const int ExponentBytes = 3;

        private const byte DerInteger = 0x02;
        private const byte DerBitString = 0x03;
        private const byte DerSequence = 0x30;

        // The key type "rsaEncryption" with its empty parameters, as in every RSA SubjectPublicKeyInfo.
        private static readonly byte[] RsaKeyType =
        {
            0x06, 0x09, 0x2A, 0x86, 0x48, 0x86, 0xF7, 0x0D, 0x01, 0x01, 0x01, 0x05, 0x00,
        };

        // What PKCS#1 v1.5 puts before a SHA-256 hash (RFC 8017, 9.2).
        private static readonly byte[] Sha256Prefix =
        {
            0x30, 0x31, 0x30, 0x0D, 0x06, 0x09, 0x60, 0x86, 0x48, 0x01, 0x65, 0x03, 0x04, 0x02, 0x01, 0x05, 0x00, 0x04, 0x20,
        };

        /// <summary>
        /// Whether the signature (RSA 2048, PKCS#1 v1.5, SHA-256) belongs to the Pokemon data and the public key, an X.509
        /// SubjectPublicKeyInfo. Done with plain arithmetic, as RSA key import is not there on every platform.
        /// </summary>
        public static bool VerifySignature(byte[] pPublicKey, int publicKeysize, byte[] pPokemonDataList, int pokemonListSize,
            byte[] pSignature)
        {
            if (pSignature.Length < RsaBytes
                || !TryReadRsaKey(pPublicKey.AsSpan(0, publicKeysize), out BigInteger modulus, out BigInteger exponent))
                return false;

            BigInteger signature = ToNumber(pSignature.AsSpan(0, RsaBytes));
            if (signature >= modulus)
                return false;

            using (var sha256 = SHA256.Create())
            {
                byte[] hash = sha256.ComputeHash(pPokemonDataList, 0, pokemonListSize);
                return BigInteger.ModPow(signature, exponent, modulus) == ToNumber(PadHash(hash));
            }
        }

        // 00 01 FF ... FF 00, the prefix and the hash: the block that was signed.
        private static byte[] PadHash(byte[] hash)
        {
            var block = new byte[RsaBytes];
            int hashAt = RsaBytes - hash.Length;
            int prefixAt = hashAt - Sha256Prefix.Length;
            block[1] = 0x01;
            block.AsSpan(2, prefixAt - 3).Fill(0xFF);
            Sha256Prefix.CopyTo(block, prefixAt);
            hash.CopyTo(block, hashAt);
            return block;
        }

        // SEQUENCE { SEQUENCE { key type }, BIT STRING { SEQUENCE { INTEGER modulus, INTEGER exponent } } }
        private static bool TryReadRsaKey(ReadOnlySpan<byte> der, out BigInteger modulus, out BigInteger exponent)
        {
            modulus = exponent = BigInteger.Zero;

            if (!TryReadDer(ref der, DerSequence, out var info) || !der.IsEmpty
                || !TryReadDer(ref info, DerSequence, out var keyType) || !keyType.SequenceEqual(RsaKeyType)
                || !TryReadDer(ref info, DerBitString, out var bits) || !info.IsEmpty
                || bits.IsEmpty || bits[0] != 0)        // the first byte counts unused bits at the end
                return false;

            var rest = bits.Slice(1);
            if (!TryReadDer(ref rest, DerSequence, out var key) || !rest.IsEmpty
                || !TryReadDer(ref key, DerInteger, out var n) || !TryReadDer(ref key, DerInteger, out var e) || !key.IsEmpty)
                return false;

            // Integers are signed: a modulus of full length has a zero byte before its highest bit.
            if (n.Length != RsaBytes + 1 || n[0] != 0 || n[1] < 0x80 || e.Length != ExponentBytes || e[0] == 0 || e[0] >= 0x80)
                return false;

            modulus = ToNumber(n);
            exponent = ToNumber(e);
            return true;
        }

        // Takes one element with the expected tag from the front of the data. Lengths above 65535 do not occur in such a key.
        private static bool TryReadDer(ref ReadOnlySpan<byte> data, byte tag, out ReadOnlySpan<byte> content)
        {
            content = default;
            if (data.Length < 2 || data[0] != tag)
                return false;

            int length = data[1];
            int header = 2;
            if (length >= 0x80)
            {
                int lengthBytes = length - 0x80;
                header += lengthBytes;
                if (lengthBytes < 1 || lengthBytes > 2 || data.Length < header)
                    return false;
                length = lengthBytes == 1 ? data[2] : data[2] << 8 | data[3];
                if (length < (lengthBytes == 1 ? 0x80 : 0x100))
                    return false;       // DER allows only the shortest form
            }
            if (data.Length - header < length)
                return false;

            content = data.Slice(header, length);
            data = data.Slice(header + length);
            return true;
        }

        private static BigInteger ToNumber(ReadOnlySpan<byte> bigEndian)
        {
            return new BigInteger(bigEndian, isUnsigned: true, isBigEndian: true);
        }

        #endregion

        #region Trading by network

        /// <summary>Starts a trade. (PC) It needs a log-in to the game server, so it never starts.</summary>
        public static bool NexTradeObject()
        {
            return false;
        }

        /// <summary>(PC) Nothing to report.</summary>
        public static int NexTradeObjectPolling()
        {
            return 0;
        }

        /// <summary>The sizes and points of a finished trade. (PC) There is none.</summary>
        public static void NexTradeObjectSuccessGet(ref int core_binarysize, ref int signature_binarysize, ref ushort point)
        {
            core_binarysize = 0;
            signature_binarysize = 0;
            point = 0;
        }

        #endregion
    }
}
#endif
