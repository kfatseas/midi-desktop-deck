using System;

namespace AkaiControl
{
    internal static class Lighting
    {
        // APC mini mk2 Communications Protocol v1.0, p. 3. Channel 0 is
        // 10% and channels 1..6 are the selectable peak levels below.
        public static readonly int[] Peaks = { 25, 50, 65, 75, 90, 100 };

        static int Percent(int channel)
        {
            return channel == 0 ? 10 : Peaks[channel - 1];
        }

        internal static int SolidChannel(double percent)
        {
            int channel = 0;
            while (channel < Peaks.Length && percent * 2 >= Percent(channel) + Peaks[channel])
                ++channel;
            return channel;
        }

        // Use elapsed time rather than frame counts. The APC's own animated
        // channels require MIDI clock, which a desktop mixer needn't supply.
        public static int Level(int peakPercent, string effect, int periodMs, bool dim, long timeMs)
        {
            if (peakPercent <= 0) return 0;
            int level = Percent(SolidChannel(peakPercent));
            if (periodMs > 0 && (effect == "blink" || effect == "pulse"))
            {
                long tick = timeMs % periodMs;
                if (tick < 0) tick += periodMs;
                if (effect == "blink")
                {
                    if (tick * 2 >= periodMs) return 0;
                }
                else
                {
                    // Breathe from the selected peak down to the lowest
                    // nonzero step and back, including at a 25% peak.
                    double wave = (1 + Math.Cos(2 * Math.PI * tick / periodMs)) / 2;
                    level = Percent(SolidChannel(10 + (level - 10) * wave));
                }
            }
            // A background app is always darker than the front app. At the
            // 10% pulse trough the only darker hardware state is off.
            if (dim) return level >= 75 ? 25 : level > 10 ? 10 : 0;
            return level;
        }
    }
}
