using System;
using System.IO;
using System.Text;
using DuskersAPI;

internal static class WaveTests
{
    private static byte[] Build(ushort channels, ushort bits, params byte[] samples)
    {
        using var stream = new MemoryStream();
        using var writer = new BinaryWriter(stream);
        void Tag(string name) => writer.Write(Encoding.ASCII.GetBytes(name));
        Tag("RIFF");
        writer.Write(0);
        Tag("WAVE");
        Tag("JUNK");
        writer.Write(1);
        writer.Write((ushort)7);
        Tag("fmt ");
        writer.Write(16);
        writer.Write((ushort)1);
        writer.Write(channels);
        writer.Write(22050);
        writer.Write(22050 * channels * bits / 8);
        writer.Write((ushort)(channels * bits / 8));
        writer.Write(bits);
        Tag("data");
        writer.Write(samples.Length);
        writer.Write(samples);
        if ((samples.Length & 1) != 0) writer.Write((byte)0);
        stream.Position = 4;
        writer.Write((int)stream.Length - 8);
        return stream.ToArray();
    }

    private static void Reject(byte[] bytes)
    {
        try { WaveData.Decode(bytes); }
        catch (InvalidDataException) { return; }
        throw new Exception("Accepted invalid WAV data.");
    }

    internal static void Run()
    {
        var stereo = Build(2, 16, 0, 128, 255, 127, 0, 0, 0, 64);
        var result = WaveData.Decode(stereo);
        if (result.Rate != 22050 || result.Channels != 2 || result.Samples.Length != 4 ||
            result.Samples[0] != -1 || result.Samples[1] != 32767f / 32768 || result.Samples[2] != 0 ||
            result.Samples[3] != 0.5f) throw new Exception("Wrong stereo PCM samples.");
        var mono = WaveData.Decode(Build(1, 8, 0, 128, 255));
        if (mono.Channels != 1 || mono.Samples.Length != 3 || mono.Samples[0] != -1 ||
            mono.Samples[1] != 0 || mono.Samples[2] != 127 / 128f) throw new Exception("Wrong mono PCM samples.");
        foreach (int offset in new[] { 0, 4, 8, 19, 22, 26, 30, 32, 37, 38, 42, 44, 46, 50, 53 })
        {
            var bytes = (byte[])stereo.Clone();
            bytes[offset] = 255;
            Reject(bytes);
        }
        for (int length = 0; length < stereo.Length; length++) Reject(stereo[..length]);
        Reject(Build(1, 16));
        Reject(Build(2, 16, 1, 2));
        Reject(Build(3, 8, 0, 0, 0));
        Reject(Build(1, 24, 1, 2, 3));
        Reject(null);
        Console.WriteLine("PCM audio, odd chunks, truncated files and invalid frame checks passed.");
    }
}
