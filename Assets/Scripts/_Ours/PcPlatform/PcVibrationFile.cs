#if !SWITCH
using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using nn.hid;

namespace PcPlatform
{
    /// <summary>
    /// Reads and writes the console's vibration files (.bnvib), for the nn.hid.VibrationFile functions.
    /// All numbers are little-endian:
    /// <code>
    /// u32 metaSize                 bytes of metadata between this field and dataSize
    /// u16 formatId, samplingRate   always 3 and 200
    /// u32 loopStart, loopEnd       only if metaSize >= 12: the file loops
    /// u32 loopInterval             only if metaSize >= 16
    /// ...                          unknown metadata, skipped
    /// u32 dataSize                 then the samples, 4 bytes each:
    ///                              low amplitude, low frequency, high amplitude, high frequency
    /// </code>
    /// </summary>
    public static class PcVibrationFile
    {
        private const ushort FormatId = 3;
        private const ushort SamplingRate = 200;
        private const int BytesPerSample = 4;
        private const uint MaxLoopInterval = 0x7FFFFFFF;

        // Values of metaSize for the three kinds of file.
        private const int PlainMeta = 4;
        private const int LoopMeta = 12;
        private const int LoopIntervalMeta = 16;

        // Failures of Parse.
        private const int ResultModule = 202;
        private const int BadHeader = 141;
        private const int BadFormat = 142;
        private const int BadSamplingRate = 143;
        private const int BadDataSize = 144;
        private const int BadLoop = 145;

        // What a parsed context holds in its storage. File ids start at 1, so an all-zero context is one never parsed.
        private const int FileSlot = 0;
        private const int DataOffsetSlot = 1;
        private const int SampleLengthSlot = 2;

        /// <summary>Checks a file, fills <paramref name="info"/> and makes the context ready for RetrieveValue.</summary>
        public static nn.Result Parse(ref VibrationFileInfo info, ref VibrationFileParserContext ctx, byte[] address, long fileSize)
        {
            if (address == null || fileSize == 0)
                throw new NnAbortException("VibrationFile.Parse: no file");

            ctx._storage[FileSlot] = IntPtr.Zero;       // a failure leaves no usable context, not even an older one

            // Sizes from the file go up to 2^32, so all positions are added up as long.
            long size = Math.Min(fileSize, address.Length);
            if (size < 4)
                return Failure(BadHeader);
            info.metaDataSize = ReadUInt32(address, 0);
            long dataSizeOffset = 4L + info.metaDataSize;
            if (info.metaDataSize < PlainMeta || dataSizeOffset + 4 > size)
                return Failure(BadHeader);

            info.formatId = ReadUInt16(address, 4);
            if (info.formatId != FormatId)
                return Failure(BadFormat);
            info.samplingRate = ReadUInt16(address, 6);
            if (info.samplingRate != SamplingRate)
                return Failure(BadSamplingRate);

            info.dataSize = ReadUInt32(address, (int)dataSizeOffset);
            long dataOffset = dataSizeOffset + 4;
            if (dataOffset + info.dataSize > size)
                return Failure(BadDataSize);
            info.sampleLength = (int)(info.dataSize / BytesPerSample);

            bool loops = info.metaDataSize >= LoopMeta;
            info.isLoop = loops ? 1 : 0;
            info.loopStartPosition = loops ? ReadUInt32(address, 8) : 0;
            info.loopEndPosition = loops ? ReadUInt32(address, 12) : (uint)info.sampleLength;
            info.loopInterval = info.metaDataSize >= LoopIntervalMeta ? ReadUInt32(address, 16) : 0;
            if (!IsValidLoop(info.loopStartPosition, info.loopEndPosition, info.loopInterval, info.sampleLength))
                return Failure(BadLoop);

            ctx._storage[DataOffsetSlot] = (IntPtr)(int)dataOffset;
            ctx._storage[SampleLengthSlot] = (IntPtr)info.sampleLength;
            ctx._storage[FileSlot] = (IntPtr)ParsedFiles.IdOf(address);
            return new nn.Result();
        }

        /// <summary>Gives one sample of the file the context was parsed from.</summary>
        public static void RetrieveValue(ref VibrationValue value, int position, ref VibrationFileParserContext ctx)
        {
            byte[] file = ParsedFiles.Find((int)ctx._storage[FileSlot]);
            if (file == null)
                throw new NnAbortException("VibrationFile.RetrieveValue: the context holds no parsed file");
            if (position < 0 || position >= (int)ctx._storage[SampleLengthSlot])
                throw new NnAbortException($"VibrationFile.RetrieveValue: no sample at position {position}");

            var sample = file.AsSpan((int)ctx._storage[DataOffsetSlot] + position * BytesPerSample, BytesPerSample);
            value.amplitudeLow = DecodeAmplitude(sample[0]);
            value.frequencyLow = DecodeFrequency(sample[1]);
            value.amplitudeHigh = DecodeAmplitude(sample[2]);
            value.frequencyHigh = DecodeFrequency(sample[3]);
        }

        /// <summary>The size of the file that Generate writes; only the low 32 bits count.</summary>
        public static long CalculateSize(VibrationValueArrayInfo info)
        {
            return unchecked((uint)FullSize(info));
        }

        /// <summary>Writes a vibration file to the start of the buffer and gives its size.</summary>
        public static void Generate(ref long pOutSize, byte[] outBuffer, long bufferSize, VibrationValueArrayInfo info,
            VibrationValue[] pValues)
        {
            if (outBuffer == null || pValues == null)
                throw new NnAbortException("VibrationFile.Generate: a buffer is missing");
            if (info.sampleLength <= 0 || info.sampleLength > pValues.Length)
                throw new NnAbortException($"VibrationFile.Generate: invalid sample length {info.sampleLength}");
            if (!IsValidLoop(info.loopStartPosition, info.loopEndPosition, info.loopInterval, info.sampleLength))
                throw new NnAbortException("VibrationFile.Generate: invalid loop");
            long size = FullSize(info);
            if (size > Math.Min(bufferSize, outBuffer.Length))
                throw new NnAbortException($"VibrationFile.Generate: the file needs {size} bytes");

            int metaSize = MetaSize(info);
            WriteUInt32(outBuffer, 0, (uint)metaSize);
            BinaryPrimitives.WriteUInt16LittleEndian(outBuffer.AsSpan(4), FormatId);
            BinaryPrimitives.WriteUInt16LittleEndian(outBuffer.AsSpan(6), SamplingRate);
            if (metaSize >= LoopMeta)
            {
                WriteUInt32(outBuffer, 8, info.loopStartPosition);
                WriteUInt32(outBuffer, 12, info.loopEndPosition);
            }
            if (metaSize >= LoopIntervalMeta)
                WriteUInt32(outBuffer, 16, info.loopInterval);
            WriteUInt32(outBuffer, 4 + metaSize, (uint)info.sampleLength * BytesPerSample);

            int at = 4 + metaSize + 4;
            for (int i = 0; i < info.sampleLength; i++)
            {
                outBuffer[at++] = EncodeAmplitude(pValues[i].amplitudeLow);
                outBuffer[at++] = EncodeFrequency(pValues[i].frequencyLow);
                outBuffer[at++] = EncodeAmplitude(pValues[i].amplitudeHigh);
                outBuffer[at++] = EncodeFrequency(pValues[i].frequencyHigh);
            }
            pOutSize = size;
        }

        private static int MetaSize(VibrationValueArrayInfo info)
        {
            if (!info.isLoop)
                return PlainMeta;
            return info.loopInterval == 0 ? LoopMeta : LoopIntervalMeta;
        }

        private static long FullSize(VibrationValueArrayInfo info)
        {
            return 4L + MetaSize(info) + 4 + (long)info.sampleLength * BytesPerSample;
        }

        private static bool IsValidLoop(uint start, uint end, uint interval, int sampleLength)
        {
            return start <= end && end <= (uint)sampleLength && interval <= MaxLoopInterval;
        }

        private static nn.Result Failure(int description)
        {
            return new nn.Result(ResultModule, description);
        }

        #region Sample coding

        // The steps of one octave, 2^(n/32). Six decimal places are part of the format.
        private static readonly double[] OctaveSteps = MakeOctaveSteps();

        private static double[] MakeOctaveSteps()
        {
            var steps = new double[32];
            for (int n = 0; n < steps.Length; n++)
                steps[n] = Math.Round(Math.Pow(2, n / 32.0), 6);
            return steps;
        }

        private static float DecodeAmplitude(byte code)
        {
            return code / 255f;
        }

        // Codes count 32nds of an octave above 10 Hz. Only the finished product is rounded to a float.
        private static float DecodeFrequency(byte code)
        {
            return (float)(OctaveSteps[code % 32] * 10 * (1 << code / 32));
        }

        private static byte EncodeAmplitude(float amplitude)
        {
            return ToCode(amplitude * 255.0);
        }

        // The logarithm of zero is -infinity and that of a negative number NaN: ToCode makes 0 of both.
        private static byte EncodeFrequency(float frequency)
        {
            return ToCode(32 * Math.Log(frequency / 10.0, 2));
        }

        private static byte ToCode(double value)
        {
            if (!(value > 0))       // also NaN
                return 0;
            return value >= 255 ? (byte)255 : (byte)Math.Round(value, MidpointRounding.AwayFromZero);
        }

        #endregion

        private static ushort ReadUInt16(byte[] file, int offset)
        {
            return BinaryPrimitives.ReadUInt16LittleEndian(file.AsSpan(offset));
        }

        private static uint ReadUInt32(byte[] file, int offset)
        {
            return BinaryPrimitives.ReadUInt32LittleEndian(file.AsSpan(offset));
        }

        private static void WriteUInt32(byte[] file, int offset, uint value)
        {
            BinaryPrimitives.WriteUInt32LittleEndian(file.AsSpan(offset), value);
        }

        /// <summary>
        /// Numbers for the byte arrays that contexts refer to: a context can only hold plain numbers, not a reference.
        /// The arrays are held weakly, so a context that is simply dropped does not keep its file in memory.
        /// </summary>
        private static class ParsedFiles
        {
            private static readonly Dictionary<int, WeakReference<byte[]>> files = new Dictionary<int, WeakReference<byte[]>>();
            private static int lastId;

            public static int IdOf(byte[] file)
            {
                lock (files)
                {
                    int known = 0;
                    var dead = new List<int>();
                    foreach (var entry in files)
                    {
                        if (!entry.Value.TryGetTarget(out byte[] target))
                            dead.Add(entry.Key);
                        else if (target == file)
                            known = entry.Key;
                    }
                    foreach (int id in dead)
                        files.Remove(id);

                    if (known == 0)
                    {
                        known = ++lastId;
                        files.Add(known, new WeakReference<byte[]>(file));
                    }
                    return known;
                }
            }

            /// <summary>The array of an id, or null.</summary>
            public static byte[] Find(int id)
            {
                lock (files)
                    return files.TryGetValue(id, out var entry) && entry.TryGetTarget(out byte[] file) ? file : null;
            }
        }
    }
}
#endif
