using System;
using System.IO;
using System.Media;

namespace ClipLine
{
    /// <summary>A tiny synthesised clink for when something lands on the line.</summary>
    public static class Chime
    {
        static SoundPlayer player;

        public static void Play()
        {
            if (!Settings.SoundOn) return;
            try
            {
                if (player == null) player = new SoundPlayer(BuildWav());
                player.Play();
            }
            catch { }
        }

        static Stream BuildWav()
        {
            const int rate = 22050;
            const double seconds = 0.20;
            int count = (int)(rate * seconds);
            var samples = new short[count];

            // two soft partials, struck and damped — a clothes-peg clicking onto a wire
            double[] freqs = { 1860.0, 2790.0, 930.0 };
            double[] gains = { 0.55, 0.25, 0.20 };
            for (int i = 0; i < count; i++)
            {
                double t = (double)i / rate;
                double env = Math.Exp(-t * 34.0);
                double v = 0;
                for (int k = 0; k < freqs.Length; k++)
                    v += gains[k] * Math.Sin(2 * Math.PI * freqs[k] * t);
                v *= env * 0.30;
                samples[i] = (short)(Math.Max(-1, Math.Min(1, v)) * 32000);
            }

            var ms = new MemoryStream();
            var w = new BinaryWriter(ms);
            w.Write(new[] { 'R', 'I', 'F', 'F' });
            w.Write(36 + samples.Length * 2);
            w.Write(new[] { 'W', 'A', 'V', 'E' });
            w.Write(new[] { 'f', 'm', 't', ' ' });
            w.Write(16);
            w.Write((short)1);
            w.Write((short)1);
            w.Write(rate);
            w.Write(rate * 2);
            w.Write((short)2);
            w.Write((short)16);
            w.Write(new[] { 'd', 'a', 't', 'a' });
            w.Write(samples.Length * 2);
            foreach (var s in samples) w.Write(s);
            w.Flush();
            ms.Position = 0;
            return ms;
        }
    }
}
