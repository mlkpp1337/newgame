using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace GameAudio.EditorChecks
{
    // Batch check of the anomaly layer (no scene needed):
    //   Unity.exe -batchmode -projectPath . -executeMethod GameAudio.EditorChecks.AnomalyCheck.Run -logFile Builds/AnomalyCheck.log
    // Checks the mix at anomaly 0 / .3 / .8 and per time of day, the "behind the camera" placement, reading a director
    // shaped like Game.Atmosphere.AtmosphereDirector, and every new synthesised clip; writes the clips as WAV files to
    // Builds/AnomalyAudio for listening. Logs "ANOMALY CHECK PASS" and exits 0, or exits 1.
    public static class AnomalyCheck
    {
        static readonly List<string> failures = new();
        static int checks;

        static void Check(bool ok, string what)
        {
            checks++;
            if (!ok) failures.Add(what);
        }

        public static void Run()
        {
            failures.Clear();
            checks = 0;
            try
            {
                Mixes();
                TimeOfDay();
                Behind();
                Link();
                Clips();
            }
            catch (Exception e)
            {
                failures.Add("exception " + e);
            }
            AtmosphereLink.Reset();
            if (failures.Count == 0) Debug.Log($"ANOMALY CHECK PASS ({checks} checks)");
            else foreach (var f in failures) Debug.LogError("ANOMALY CHECK FAIL " + f);
            EditorApplication.Exit(failures.Count == 0 ? 0 : 1);
        }

        static void Mixes()
        {
            var none = AnomalyMix.For(0, AtmosState.Dusk);
            var low = AnomalyMix.For(.3f, AtmosState.Dusk);
            var high = AnomalyMix.For(.8f, AtmosState.Dusk);
            var full = AnomalyMix.For(1, AtmosState.Dusk);
            Check(none.Drone == 0 && none.Forest == 1 && none.Interference == 0 && float.IsPositiveInfinity(none.WrongEvery), "anomaly 0 is the plain mix");
            Check(low.Drone > .02f && low.Drone < high.Drone, $"drone grows: .3 → {low.Drone:0.000}, .8 → {high.Drone:0.000}");
            Check(low.Forest < 1 && low.Forest > high.Forest, $"forest quietens: .3 → {low.Forest:0.00}, .8 → {high.Forest:0.00}");
            Check(Mathf.Abs(full.Forest - .3f) < .001f, $"forest bottoms out at 30 % ({full.Forest:0.000})");
            Check(high.Forest < .45f, "forest at .8 is below 45 %");
            Check(low.Interference > 0 && high.Interference > .85f, $"interference: .3 → {low.Interference:0.00}, .8 → {high.Interference:0.00}");
            Check(!float.IsPositiveInfinity(low.WrongEvery) && low.WrongEvery > high.WrongEvery && high.WrongEvery < 25,
                $"wrong sounds: .3 every ~{low.WrongEvery:0} s, .8 every ~{high.WrongEvery:0} s");
            Check(float.IsPositiveInfinity(AnomalyMix.For(.15f, AtmosState.Dusk).WrongEvery), "no wrong sounds under .2");
            var prev = none;
            for (int i = 1; i <= 20; i++)
            {
                var m = AnomalyMix.For(i / 20f, AtmosState.Dusk);
                Check(m.Drone >= prev.Drone && m.Forest <= prev.Forest && m.Interference >= prev.Interference, $"monotonic at {i / 20f:0.00}");
                prev = m;
            }
            Check(AnomalyMix.For(-1, AtmosState.Dusk).Drone == 0 && AnomalyMix.For(3, AtmosState.Dusk).Forest == full.Forest, "input clamped");
            Debug.Log(FormattableString.Invariant($"ANOMALY mix 0: drone {none.Drone:0.00} forest {none.Forest:0.00}; .3: drone {low.Drone:0.00} forest {low.Forest:0.00} ")
                      + FormattableString.Invariant($"interference {low.Interference:0.00} wrong ~{low.WrongEvery:0} s; .8: drone {high.Drone:0.00} forest {high.Forest:0.00} ")
                      + FormattableString.Invariant($"interference {high.Interference:0.00} wrong ~{high.WrongEvery:0} s"));
        }

        static void TimeOfDay()
        {
            var day = AnomalyMix.For(0, AtmosState.Day);
            var dusk = AnomalyMix.For(0, AtmosState.Dusk);
            var night = AnomalyMix.For(0, AtmosState.Night);
            Check(night.Wind < dusk.Wind && night.Crickets > dusk.Crickets, "night: less wind, more crickets");
            Check(day.Birds > dusk.Birds && night.Birds == 0, "day: birds; night: none");
            Check(day.Crickets < dusk.Crickets && day.Calls == 0, "day: few crickets, no owls");
            Check(AnomalyMix.For(.8f, AtmosState.Night).Forest == AnomalyMix.For(.8f, AtmosState.Day).Forest, "anomaly damping independent of time of day");
        }

        static void Behind()
        {
            var listener = new Vector3(3, 1.7f, -4);
            foreach (var forward in new[] {Vector3.forward, new Vector3(1, -.4f, 1), new Vector3(-.3f, .9f, -1)})
            for (float angle = -35; angle <= 35; angle += 17.5f)
            {
                var p = AnomalyMix.Behind(listener, forward, angle, 15);
                var to = p - listener;
                var flat = new Vector3(forward.x, 0, forward.z);
                Check(Mathf.Abs(to.magnitude - 15) < .01f && Mathf.Abs(to.y) < .001f, "behind: 15 m on the level");
                Check(Vector3.Angle(flat, to) >= 144.9f, $"behind: {Vector3.Angle(flat, to):0} deg from where the camera looks");
            }
            var up = AnomalyMix.Behind(listener, Vector3.up, 0, 10);
            Check(Mathf.Abs((up - listener).magnitude - 10) < .01f, "behind: camera looking straight up still gets a point");
        }

        // A stand-in with the shape the brief gives for Game.Atmosphere.AtmosphereDirector.
        public sealed class FakeDirector
        {
            public enum Phase {Day, Dusk, Night}
            public static FakeDirector Instance {get; set;}
            public float Anomaly {get; set;}
            public Phase State {get; set;}
        }

        static void Link()
        {
            AtmosphereLink.Reset();
            bool real = AtmosphereLink.DirectorTypeFound;
            Debug.Log($"ANOMALY {AtmosphereLink.DirectorType} in this project: {(real ? "found" : "not found (local test source in use)")}");

            AtmosphereLink.Reset();
            AtmosphereLink.Bind(typeof(FakeDirector));
            AtmosphereLink.SetLocal(.3f, AtmosState.Day);
            FakeDirector.Instance = null;
            AtmosphereLink.Poll();
            Check(!AtmosphereLink.FromDirector && Mathf.Approximately(AtmosphereLink.Anomaly, .3f) && AtmosphereLink.State == AtmosState.Day,
                "no director instance: local test source");
            FakeDirector.Instance = new FakeDirector {Anomaly = .6f, State = FakeDirector.Phase.Night};
            AtmosphereLink.Poll();
            Check(AtmosphereLink.FromDirector && Mathf.Approximately(AtmosphereLink.Anomaly, .6f) && AtmosphereLink.State == AtmosState.Night,
                "director read: " + AtmosphereLink.Describe());
            FakeDirector.Instance.Anomaly = 1.7f;
            AtmosphereLink.Poll();
            Check(AtmosphereLink.Anomaly == 1, "director value clamped");
            FakeDirector.Instance = null;
            AtmosphereLink.Bind(typeof(string));
            AtmosphereLink.Poll();
            Check(!AtmosphereLink.FromDirector, "type without Instance/Anomaly is ignored");
            AtmosphereLink.Reset();
        }

        static void Clips()
        {
            string folder = Path.Combine("Builds", "AnomalyAudio");
            Directory.CreateDirectory(folder);

            var drone = Samples(Synth.AnomalyDrone());
            Check(Math.Abs(drone.Length - 4 * Synth.Rate) <= 1, "drone loop is 4 s");
            Check(Mathf.Abs(drone[0] - drone[^1]) < .05f, $"drone loop seam ({Mathf.Abs(drone[0] - drone[^1]):0.000})");
            // The beat: RMS in 20 ms windows rises and falls twice a second.
            int win = Synth.Rate / 50;
            var env = new List<float>();
            for (int s = 0; s + win <= drone.Length; s += win)
            {
                double sum = 0;
                for (int i = s; i < s + win; i++) sum += drone[i] * drone[i];
                env.Add((float)Math.Sqrt(sum / win));
            }
            float max = 0, min = float.MaxValue;
            foreach (float e in env) {max = Mathf.Max(max, e); min = Mathf.Min(min, e);}
            Check(max > 1.8f * min, $"drone beats (RMS {min:0.000}..{max:0.000})");
            Check(Correlation(env, 2, 50) > 2 * Correlation(env, 3.25f, 50), "drone beat is ~2 Hz");

            foreach (var (name, clip, seconds) in new[]
                     {("birds", Synth.Birds(), 12f), ("radio-static", Synth.RadioStatic(), 3f), ("tv-hiss", Synth.TvHiss(), 2f)})
            {
                var b = Samples(clip);
                Check(Math.Abs(b.Length - seconds * Synth.Rate) <= 1, $"{name} loop is {seconds} s");
                Check(Rms(b) > .02f && !HasNaN(b), $"{name} is audible ({Rms(b):0.000})");
                WriteWav(Path.Combine(folder, name + ".wav"), b);
            }
            WriteWav(Path.Combine(folder, "drone.wav"), drone);

            var whispers = new List<float>();
            for (int v = 0; v < 3; v++)
            {
                var b = Samples(Synth.Whisper(v));
                Check(b.Length > Synth.Rate / 2 && b.Length < 3 * Synth.Rate, $"whisper {v} length {b.Length / (float)Synth.Rate:0.00} s");
                Check(Rms(b) > .03f && !HasNaN(b), $"whisper {v} audible ({Rms(b):0.000})");
                whispers.AddRange(b);
                whispers.AddRange(new float[Synth.Rate / 2]);
            }
            WriteWav(Path.Combine(folder, "whispers.wav"), whispers.ToArray());
            Debug.Log("ANOMALY wav files in " + Path.GetFullPath(folder));
        }

        static float Correlation(List<float> env, float hz, float rate)
        {
            double mean = 0;
            foreach (float e in env) mean += e;
            mean /= env.Count;
            double re = 0, im = 0;
            for (int i = 0; i < env.Count; i++)
            {
                double ph = 2 * Math.PI * hz * i / rate;
                re += (env[i] - mean) * Math.Cos(ph);
                im += (env[i] - mean) * Math.Sin(ph);
            }
            return (float)Math.Sqrt(re * re + im * im);
        }

        static float[] Samples(AudioClip clip)
        {
            var b = new float[clip.samples * clip.channels];
            clip.GetData(b, 0);
            return b;
        }

        static float Rms(float[] b)
        {
            double sum = 0;
            foreach (float v in b) sum += v * v;
            return (float)Math.Sqrt(sum / Math.Max(1, b.Length));
        }

        static bool HasNaN(float[] b)
        {
            foreach (float v in b) if (float.IsNaN(v) || float.IsInfinity(v)) return true;
            return false;
        }

        static void WriteWav(string path, float[] samples)
        {
            int bytes = samples.Length * 2;
            using var w = new BinaryWriter(File.Create(path));
            w.Write("RIFF".ToCharArray()); w.Write(36 + bytes); w.Write("WAVE".ToCharArray());
            w.Write("fmt ".ToCharArray()); w.Write(16); w.Write((short)1); w.Write((short)1);
            w.Write(Synth.Rate); w.Write(Synth.Rate * 2); w.Write((short)2); w.Write((short)16);
            w.Write("data".ToCharArray()); w.Write(bytes);
            foreach (float v in samples) w.Write((short)Mathf.RoundToInt(Mathf.Clamp(v, -1, 1) * 32767));
        }
    }
}
