using System.Media;
using System.Text;

namespace Kras;

internal sealed class ClickSound : IDisposable
{
    private readonly MemoryStream tickWave = Wave(0.048, 0.13, 1180, 0.35);
    private readonly MemoryStream knockWave = Wave(0.115, 0.21, 390, 0.57);
    private readonly SoundPlayer tick;
    private readonly SoundPlayer knock;
    private bool audioAvailable = true;

    public ClickSound()
    {
        tick = new SoundPlayer(tickWave);
        knock = new SoundPlayer(knockWave);
    }

    public void Play(bool impact)
    {
        if (!audioAvailable) return;
        try { (impact ? knock : tick).Play(); }
        catch (InvalidOperationException) { audioAvailable = false; }
    }

    public void Stop()
    {
        if (!audioAvailable) return;
        tick.Stop();
        knock.Stop();
    }

    private static MemoryStream Wave(double duration, double volume, double tone, double hiss)
    {
        const int rate = 22050;
        int length = (int)(rate * duration);
        var stream = new MemoryStream(44 + length * 2);
        using var writer = new BinaryWriter(stream, Encoding.ASCII, leaveOpen: true);
        writer.Write("RIFF"u8);
        writer.Write(36 + length * 2);
        writer.Write("WAVEfmt "u8);
        writer.Write(16); // PCM format
        writer.Write((short)1);
        writer.Write((short)1); // mono
        writer.Write(rate);
        writer.Write(rate * 2);
        writer.Write((short)2);
        writer.Write((short)16);
        writer.Write("data"u8);
        writer.Write(length * 2);
        Random noise = new(27);
        for (int i = 0; i < length; i++)
        {
            var time = i / (double)rate;
            var envelope = Math.Min(1, i / 12d) * Math.Exp(-time * 6.5 / duration);
            var fundamental = Math.Sin(Math.Tau * tone * time) + 0.25 * Math.Sin(Math.Tau * tone * 2.8 * time);
            var sample = volume * envelope * (fundamental * (1 - hiss) + (noise.NextDouble() * 2 - 1) * hiss);
            writer.Write((short)(sample * short.MaxValue));
        }
        stream.Position = 0;
        return stream;
    }

    public void Dispose()
    {
        Stop();
        tick.Dispose();
        knock.Dispose();
        tickWave.Dispose();
        knockWave.Dispose();
    }
}