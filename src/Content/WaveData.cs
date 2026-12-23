using System;
using System.IO;

namespace DuskersAPI
{
    // Decode entirely in memory so the input and all chunk lengths are bounded by the same buffer.
    internal sealed class WaveData
    {
        internal int Channels, Rate;
        internal float[] Samples;

        private static int Word(byte[] data, int i) => data[i] | (data[i + 1] << 8);
        private static int Dword(byte[] data, int i) => Word(data, i) | (Word(data, i + 2) << 16);
        private static bool Tag(byte[] data, int i, string text) => data[i] == text[0] && data[i + 1] == text[1] &&
            data[i + 2] == text[2] && data[i + 3] == text[3];

        internal static WaveData Decode(byte[] data)
        {
            if (data == null || data.Length < 12 || !Tag(data, 0, "RIFF") || !Tag(data, 8, "WAVE") ||
                Dword(data, 4) != data.Length - 8) throw new InvalidDataException("Expected a complete RIFF/WAVE file.");
            int format = 0, start = 0, length = 0;
            for (int offset = 12; offset < data.Length;)
            {
                if (data.Length - offset < 8) throw new InvalidDataException("Truncated WAV chunk.");
                int size = Dword(data, offset + 4);
                int body = offset + 8;
                if (size < 0 || size > data.Length - body) throw new InvalidDataException("Invalid WAV chunk length.");
                if (Tag(data, offset, "fmt "))
                {
                    if (format != 0 || size < 16) throw new InvalidDataException("Invalid WAV format chunk.");
                    format = body;
                }
                else if (Tag(data, offset, "data"))
                {
                    if (start != 0 || size == 0) throw new InvalidDataException("Expected one non-empty WAV data chunk.");
                    start = body;
                    length = size;
                }
                offset = body + size;
                if ((size & 1) != 0 && offset < data.Length) offset++;
            }
            if (format == 0 || start == 0 || Word(data, format) != 1)
                throw new InvalidDataException("Expected PCM audio with format and data chunks.");
            int channels = Word(data, format + 2);
            int rate = Dword(data, format + 4);
            int bits = Word(data, format + 14);
            int frame = channels * (bits / 8);
            if (channels < 1 || channels > 2 || rate < 8000 || rate > 192000 || bits != 8 && bits != 16 ||
                Word(data, format + 12) != frame || Dword(data, format + 8) != rate * frame || length % frame != 0)
                throw new InvalidDataException("Use complete 8 or 16-bit mono or stereo frames at 8 to 192 kHz.");
            var samples = new float[length / (bits / 8)];
            for (int i = 0; i < samples.Length; i++)
                samples[i] = bits == 8 ? (data[start + i] - 128) / 128f :
                    unchecked((short)Word(data, start + i * 2)) / 32768f;
            return new WaveData { Channels = channels, Rate = rate, Samples = samples };
        }
    }
}
