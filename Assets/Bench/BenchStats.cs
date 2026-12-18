using System;
using System.Collections.Generic;

namespace Bench
{
    // Frame-time statistics of a benchmark run (pure code).
    //   average FPS  = frames / total time;
    //   1 % low      = 1000 / mean frame time of the slowest 1 % of frames (at least one frame); 0.1 % low likewise;
    //   max frame    = the single slowest frame.
    public static class BenchStats
    {
        public struct Summary
        {
            public int Frames;
            public double Seconds, AverageFps, Low1Fps, Low01Fps, MaxFrameMs, MeanFrameMs;
        }

        public static Summary Compute(IReadOnlyList<float> frameMs)
        {
            var s = new Summary {Frames = frameMs.Count};
            if (frameMs.Count == 0) return s;
            var sorted = new float[frameMs.Count];
            double total = 0;
            for (int i = 0; i < frameMs.Count; i++)
            {
                sorted[i] = frameMs[i];
                total += frameMs[i];
            }
            Array.Sort(sorted);
            s.Seconds = total / 1000;
            s.MeanFrameMs = total / frameMs.Count;
            s.AverageFps = total > 0 ? frameMs.Count * 1000 / total : 0;
            s.MaxFrameMs = sorted[sorted.Length - 1];
            s.Low1Fps = LowFps(sorted, .01);
            s.Low01Fps = LowFps(sorted, .001);
            return s;
        }

        static double LowFps(float[] ascending, double fraction)
        {
            int n = Math.Max(1, (int)Math.Ceiling(ascending.Length * fraction));
            double sum = 0;
            for (int i = ascending.Length - n; i < ascending.Length; i++) sum += ascending[i];
            double mean = sum / n;
            return mean > 0 ? 1000 / mean : 0;
        }
    }
}
