using System;
using System.Collections.Generic;
using UnityEngine;
using Random = System.Random;

namespace GameAudio
{
    // Every sound of the audio layer is synthesised here into an AudioClip on first use (no audio files).
    // Loops are rendered with wrap-around (notes, impulses, LFOs and filters close on themselves), so they repeat
    // without a seam. Each generator has a fixed seed: every client hears the same sound.
    public static class Synth
    {
        public const int Rate = 32000;
        const float Tau = Mathf.PI * 2;

        static readonly Dictionary<string, AudioClip> cache = new();

        // ---------- ambience loops ----------

        public static AudioClip Wind() => Cached("Wind", () =>
        {
            const float L = 16;
            var r = new Random(11);
            int n = Samples(L);
            var noise = Noise(n, r);
            var b = new float[n];
            float low = 0, body = 0, high = 0;
            for (int pass = 0; pass < 2; pass++)
                for (int i = 0; i < n; i++)
                {
                    float t = (float)i / Rate;
                    // Gusts: slow sines whose periods divide the loop.
                    float g = .5f + .5f * (.55f * Mathf.Sin(Tau * t / L) + .3f * Mathf.Sin(Tau * 3 * t / L + 1.3f) + .15f * Mathf.Sin(Tau * 7 * t / L + .4f));
                    low += Coef(220 + 520 * g) * (noise[i] - low);
                    body += Coef(1100 + 900 * g) * (noise[i] - body);
                    high += Coef(500) * (body - high);
                    // Rumble plus the "pines" band (body minus its own low part) that only opens in strong gusts.
                    if (pass == 1) b[i] = low * (.35f + .65f * g) + (body - high) * .5f * g * g;
                }
            return Loop("Wind", b, .7f);
        });

        public static AudioClip Crickets() => Cached("Crickets", () =>
        {
            const float L = 6;
            int n = Samples(L);
            var b = new float[n];
            var r = new Random(23);
            // Two insects; chirp periods divide the loop, a few chirps are skipped so it does not tick like a clock.
            foreach (var (period, carrier, gain) in new[] {(.5f, 4400f, 1f), (.75f, 4750f, .7f)})
            {
                int chirps = Mathf.RoundToInt(L / period);
                for (int c = 0; c < chirps; c++)
                {
                    if (r.NextDouble() < .18) continue;
                    float start = c * period + (float)r.NextDouble() * .03f;
                    for (int p = 0; p < 3; p++)
                        Tone(b, start + p * .045f, .022f, carrier, gain * (p == 1 ? 1 : .8f), .004f, .008f);
                }
            }
            return Loop("Crickets", b, .5f);
        });

        public static AudioClip Fire() => Cached("Fire", () =>
        {
            const float L = 8;
            var r = new Random(37);
            int n = Samples(L);
            var noise = Noise(n, r);
            var crackle = new float[n];
            // Sparse pops: short decaying bursts, a few of them loud.
            for (float t = 0; t < L; t += (float)(-Math.Log(1 - r.NextDouble()) / 9))
            {
                float amp = (float)(r.NextDouble() < .1 ? .7 + .3 * r.NextDouble() : .1 + .35 * r.NextDouble());
                float decay = .002f + .006f * (float)r.NextDouble();
                int at = (int)(t * Rate), len = (int)(decay * 6 * Rate);
                for (int k = 0; k < len; k++)
                    crackle[(at + k) % n] += Noise(r) * amp * Mathf.Exp(-(float)k / Rate / decay);
            }
            var b = new float[n];
            float rumble = 0, pop = 0, hiss = 0;
            for (int pass = 0; pass < 2; pass++)
                for (int i = 0; i < n; i++)
                {
                    float t = (float)i / Rate;
                    float flicker = .8f + .2f * Mathf.Sin(Tau * 5 * t / L) * Mathf.Sin(Tau * 3 * t / L + .7f);
                    rumble += Coef(170) * (noise[i] - rumble);
                    pop += Coef(1400) * (crackle[i] - pop);
                    hiss += Coef(3000) * (noise[i] - hiss);
                    if (pass == 1) b[i] = rumble * 1.4f * flicker + (crackle[i] - pop) * .9f + (noise[i] - hiss) * .03f;
                }
            return Loop("Fire", b, .75f);
        });

        public static AudioClip Generator() => Cached("Generator", () =>
        {
            // Single-cylinder engine: 25 firings per second, exactly 50 in the loop.
            const float L = 2, F = 25;
            var r = new Random(41);
            int n = Samples(L);
            var b = new float[n];
            var kernel = FiringKernel(r);
            int firings = Mathf.RoundToInt(L * F);
            for (int k = 0; k < firings; k++)
                AddKernel(b, kernel, (int)(k / F * Rate), .85f + .15f * (float)r.NextDouble(), true);
            for (int i = 0; i < n; i++)
            {
                float t = (float)i / Rate;
                b[i] += .08f * Mathf.Sin(Tau * 100 * t) + .04f * Mathf.Sin(Tau * 200 * t + 1) + .02f * Mathf.Sin(Tau * 350 * t);
            }
            LowpassLoop(b, 2800);
            return Loop("Generator", b, .8f);
        });

        public static AudioClip Road() => Cached("Road", () =>
        {
            const float L = 20;
            var r = new Random(53);
            int n = Samples(L);
            var noise = Noise(n, r);
            var b = new float[n];
            float hum = 0, car = 0;
            for (int pass = 0; pass < 2; pass++)
                for (int i = 0; i < n; i++)
                {
                    float t = (float)i / Rate;
                    // Two distant cars pass; distances wrap around the loop so the swells close on themselves.
                    float pass1 = Swell(t, 6, 2.6f, L), pass2 = Swell(t, 15, 2f, L) * .6f;
                    float swell = pass1 + pass2;
                    hum += Coef(420) * (noise[i] - hum);
                    car += Coef(500 + 700 * swell) * (noise[i] - car);
                    if (pass == 1) b[i] = hum * .35f + car * swell * 1.1f;
                }
            return Loop("Road", b, .6f);
        });

        // Warm slow tune for the living-room radio: Cmaj7 → Am7 → Dm7 → G7, electric piano, bass and a small melody.
        public static AudioClip RadioTune() => Cached("RadioTune", () =>
        {
            const float Bar = 6, Beat = .75f;
            int[][] chords = {new[] {48, 52, 55, 59}, new[] {45, 52, 55, 60}, new[] {50, 53, 57, 60}, new[] {43, 50, 53, 59}};
            int[] scale = {72, 74, 76, 79, 81, 84};
            float L = Bar * chords.Length;
            int n = Samples(L);
            var b = new float[n];
            var r = new Random(61);
            for (int c = 0; c < chords.Length; c++)
            {
                float bar = c * Bar;
                var chord = chords[c];
                Piano(b, bar, Bar, Midi(chord[0] - 12), .5f, true);
                for (int k = 1; k < chord.Length; k++) Piano(b, bar + k * .03f, Bar * .9f, Midi(chord[k]), .22f, true);
                // Soft arpeggio on the off-beats.
                for (int beat = 1; beat < 8; beat += 2)
                    Piano(b, bar + beat * Beat, Beat * 1.6f, Midi(chord[1 + (beat / 2) % 3] + 12), .1f, true);
                // Melody: a few pentatonic notes, the first one on the beat of each bar.
                for (int beat = 0; beat < 8; beat++)
                {
                    if (beat > 0 && r.NextDouble() < .55) continue;
                    int note = scale[r.Next(scale.Length)];
                    Piano(b, bar + beat * Beat, Beat * (beat == 6 ? 2.5f : 1.4f), Midi(note), .17f, true);
                }
            }
            // Small speaker: no deep bass, no air, slight saturation and hiss.
            HighpassLoop(b, 160);
            LowpassLoop(b, 4200);
            var hissNoise = Noise(n, new Random(62));
            for (int i = 0; i < n; i++) b[i] = (float)Math.Tanh(b[i] * 1.6f) + hissNoise[i] * .006f;
            return Loop("RadioTune", b, .75f);
        });

        // ---------- one-shots ----------

        public static AudioClip Owl() => Cached("Owl", () =>
        {
            var b = Buffer(2.2f);
            var r = new Random(71);
            foreach (var (start, dur, f) in new[] {(.05f, .38f, 372f), (.85f, .22f, 360f), (1.18f, .46f, 352f)})
            {
                int s = (int)(start * Rate), len = (int)(dur * Rate);
                for (int k = 0; k < len; k++)
                {
                    float t = (float)k / Rate;
                    float env = Mathf.Clamp01(t / .06f) * Mathf.Clamp01((dur - t) / .15f);
                    float freq = f * (1 - .08f * t / dur);
                    b[s + k] += env * (Mathf.Sin(Tau * freq * t) + .15f * Mathf.Sin(Tau * 2 * freq * t) + .04f * Noise(r));
                }
            }
            LowpassOnce(b, 1600);
            return Clip("Owl", b, .7f);
        });

        public static AudioClip NightBird() => Cached("NightBird", () =>
        {
            var b = Buffer(1.1f);
            for (int w = 0; w < 3; w++)
            {
                int s = (int)((.05f + w * .26f) * Rate), len = (int)(.14f * Rate);
                float phase = 0;
                for (int k = 0; k < len; k++)
                {
                    float t = (float)k / Rate;
                    float freq = Mathf.Lerp(2500 - w * 120, 1750 - w * 100, t / .14f);
                    phase += Tau * freq / Rate;
                    b[s + k] += Mathf.Sin(Mathf.PI * t / .14f) * Mathf.Sin(phase);
                }
            }
            return Clip("NightBird", b, .55f);
        });

        public static AudioClip Knock() => Cached("Knock", () =>
        {
            var b = Buffer(1.2f);
            var r = new Random(81);
            foreach (float at in new[] {.02f, .29f, .54f}) Thump(b, at, 1, r);
            return Clip("Knock", b, .9f);
        });

        // Two short honks (the stranger calls from his car) or one long blast.
        public static AudioClip Honk(bool twice) => Cached(twice ? "HonkTwice" : "HonkLong", () =>
        {
            var b = Buffer(twice ? 1.3f : 1.5f);
            var spans = twice ? new[] {(.02f, .32f), (.5f, .7f)} : new[] {(.02f, 1.3f)};
            foreach (var (start, dur) in spans)
            {
                int s = (int)(start * Rate), len = (int)(dur * Rate);
                for (int k = 0; k < len; k++)
                {
                    float t = (float)k / Rate;
                    float env = Mathf.Clamp01(t / .012f) * Mathf.Clamp01((dur - t) / .04f);
                    b[s + k] += env * ((float)Math.Tanh(4 * Mathf.Sin(Tau * 415 * t)) + .8f * (float)Math.Tanh(4 * Mathf.Sin(Tau * 523 * t)));
                }
            }
            LowpassOnce(b, 2600);
            return Clip(twice ? "HonkTwice" : "HonkLong", b, .8f);
        });

        // Old phone with two bells and a hammer: two rings of 1.6 s.
        public static AudioClip PhoneRing() => Cached("PhoneRing", () =>
        {
            var b = Buffer(6.2f);
            float[] partials = {1150, 1240, 2780, 4500};
            float[] gains = {1, .8f, .35f, .12f};
            float envA = 0, envB = 0;
            float decay = Mathf.Exp(-1f / (.22f * Rate));
            for (int i = 0; i < b.Length; i++)
            {
                float t = (float)i / Rate;
                bool ringing = t % 3 < 1.6f && t < 4.6f;
                // The hammer alternates between the two bells 20 times a second.
                int strike = (int)(t * 40);
                bool hit = ringing && strike != (int)((t - 1f / Rate) * 40);
                envA *= decay;
                envB *= decay;
                if (hit && strike % 2 == 0) envA = Mathf.Min(1, envA + .45f);
                if (hit && strike % 2 == 1) envB = Mathf.Min(1, envB + .45f);
                float v = 0;
                for (int p = 0; p < partials.Length; p++) v += gains[p] * Mathf.Sin(Tau * partials[p] * t) * (p % 2 == 0 ? envA : envB);
                b[i] = v;
            }
            return Clip("PhoneRing", b, .7f);
        });

        public static AudioClip RelayClick() => Cached("RelayClick", () =>
        {
            var b = Buffer(.3f);
            var r = new Random(91);
            Click(b, .01f, 1, r);
            Click(b, .085f, .55f, r);
            return Clip("RelayClick", b, .8f);
        });

        public static AudioClip DoorsBurst() => Cached("DoorsBurst", () =>
        {
            var b = Buffer(2.4f);
            var r = new Random(101);
            var times = new List<float>();
            for (int k = 0; k < 7; k++) times.Add((float)r.NextDouble() * 1.2f);
            times.Sort();
            foreach (float at in times) Slam(b, at, .7f + .3f * (float)r.NextDouble(), r);
            return Clip("DoorsBurst", b, .95f);
        });

        public static AudioClip PowerOff() => Cached("PowerOff", () =>
        {
            var b = Buffer(1.6f);
            var r = new Random(111);
            // Breaker clack, then the mains hum winds down into silence.
            Click(b, .01f, 1, r);
            Thump(b, .01f, .6f, r);
            float phase = 0;
            for (int i = 0; i < b.Length; i++)
            {
                float t = (float)i / Rate;
                float env = .25f * Mathf.Clamp01(1 - t / .7f);
                phase += Tau * Mathf.Lerp(100, 55, Mathf.Clamp01(t / .7f)) / Rate;
                b[i] += env * env * 4 * (Mathf.Sin(phase) + .4f * Mathf.Sin(2 * phase));
            }
            return Clip("PowerOff", b, .85f);
        });

        // Pull-start, two coughs, the engine catches and settles (the generator loop continues from here).
        public static AudioClip GeneratorStart() => Cached("GeneratorStart", () =>
        {
            var b = Buffer(4.6f);
            var r = new Random(121);
            var kernel = FiringKernel(r);
            Rope(b, .05f, r);
            foreach (float t in new[] {.45f, .52f, .71f}) AddKernel(b, kernel, (int)(t * Rate), .7f, false);
            Rope(b, 1.35f, r);
            foreach (float t in new[] {1.75f, 1.83f, 1.9f, 2.08f, 2.3f}) AddKernel(b, kernel, (int)(t * Rate), .85f, false);
            // Catches at 2.5 s and runs up to 25 Hz.
            float time = 2.5f;
            while (time < 4.55f)
            {
                float f = Mathf.Lerp(9, 25, Mathf.Clamp01((time - 2.5f) / 1.2f));
                AddKernel(b, kernel, (int)(time * Rate), .9f + .1f * (float)r.NextDouble(), false);
                time += 1 / f;
            }
            for (int i = 0; i < b.Length; i++) b[i] *= Mathf.Clamp01((4.6f - (float)i / Rate) / .3f);
            LowpassOnce(b, 2800);
            return Clip("GeneratorStart", b, .85f);
        });

        public static AudioClip CreatureRoar() => Cached("CreatureRoar", () =>
        {
            const float Dur = 3.6f;
            var dry = Buffer(Dur);
            var r = new Random(131);
            var f1 = new Biquad(); var f2 = new Biquad(); var f3 = new Biquad();
            float phase = 0, jitter = 0;
            for (int i = 0; i < dry.Length; i++)
            {
                float t = (float)i / Rate;
                float env = Mathf.Clamp01(t / .45f) * Mathf.Clamp01((Dur - t) / 1.3f);
                jitter += .002f * (Noise(r) - jitter);
                float f0 = 62 + 48 * Mathf.Sin(Mathf.PI * Mathf.Clamp01(t / 2.6f)) + 300 * jitter;
                phase = (phase + f0 / Rate) % 1;
                float saw = 2 * phase - 1;
                float growl = 1 - .55f * (.5f + .5f * Mathf.Sin(Tau * 27 * t));
                float src = saw * growl + .5f * Noise(r);
                f1.SetBandpass(380 + 120 * env, 2.5f);
                f2.SetBandpass(900, 3);
                f3.SetLowpass(1100, .7f);
                dry[i] = env * f3.Process(f1.Process(src) * 1.4f + f2.Process(src) * .6f);
            }
            // Distance and forest: echoes off the tree line.
            var b = Buffer(Dur + 1);
            foreach (var (delay, gain) in new[] {(0f, 1f), (.19f, .35f), (.43f, .22f), (.77f, .12f)})
            {
                int d = (int)(delay * Rate);
                for (int i = 0; i < dry.Length; i++) b[i + d] += dry[i] * gain;
            }
            LowpassOnce(b, 1400);
            return Clip("CreatureRoar", b, .95f);
        });

        public static AudioClip GpsFail() => Cached("GpsFail", () =>
        {
            var b = Buffer(1);
            foreach (var (start, f) in new[] {(.02f, 1320f), (.32f, 990f), (.62f, 660f)})
                Tone(b, start, .18f, f, 1, .005f, .02f, square: true);
            LowpassOnce(b, 5000);
            return Clip("GpsFail", b, .6f);
        });

        // Static, then a voice too muffled to make out (placeholder until recorded lines exist), then the squelch.
        public static AudioClip RadioMessage() => Cached("RadioMessage", () =>
        {
            const float Dur = 5;
            var b = Buffer(Dur);
            var r = new Random(141);
            float[][] vowels = {new[] {730f, 1090}, new[] {530f, 1840}, new[] {270f, 2290}, new[] {570f, 840}, new[] {300f, 870}};
            var f1 = new Biquad(); var f2 = new Biquad();
            float t0 = .6f, phase = 0;
            var syllables = new List<(float start, float end, float[] formants)>();
            while (t0 < 4.1f)
            {
                float len = .14f + .14f * (float)r.NextDouble();
                syllables.Add((t0, t0 + len, vowels[r.Next(vowels.Length)]));
                t0 += len + (r.NextDouble() < .25 ? .25f : .03f);
            }
            int current = 0;
            for (int i = 0; i < b.Length; i++)
            {
                float t = (float)i / Rate;
                while (current < syllables.Count - 1 && t > syllables[current].end) current++;
                var (start, end, formants) = syllables[current];
                float env = t >= start && t <= end ? Mathf.Sin(Mathf.PI * (t - start) / (end - start)) : 0;
                float f0 = 112 + 14 * Mathf.Sin(Tau * .7f * t) + 8 * Mathf.Sin(Tau * 3.1f * t);
                phase = (phase + f0 / Rate) % 1;
                float pulse = phase < .12f ? 1 : -.12f;
                f1.SetBandpass(formants[0], 4);
                f2.SetBandpass(formants[1], 5);
                float voice = (f1.Process(pulse) + .5f * f2.Process(pulse)) * env;
                float noise = Noise(r) * (t < .5f || t > 4.3f ? .5f : .18f) * Mathf.Clamp01((Dur - t) / .2f);
                if (t > 4.3f && t < 4.45f) noise *= 2.2f;
                b[i] = voice * 2.5f + noise;
            }
            // Narrow speaker band, crushed and muffled so no word is intelligible.
            var hp = new Biquad(); hp.SetHighpass(380, .7f);
            var lp = new Biquad(); lp.SetLowpass(1800, .7f);
            for (int i = 0; i < b.Length; i++) b[i] = (float)Math.Tanh(3 * lp.Process(hp.Process(b[i])));
            return Clip("RadioMessage", b, .7f);
        });

        // A car rolls up over gravel, idles, and the engine is switched off.
        public static AudioClip CarArrive() => Cached("CarArrive", () =>
        {
            const float Dur = 7.6f, Stop = 5, Off = 6.5f;
            var b = Buffer(Dur);
            var r = new Random(151);
            var kernel = FiringKernel(r);
            float time = 0;
            while (time < Off)
            {
                float f = time < Stop ? Mathf.Lerp(46, 22, time / Stop) : 22;
                float near = Mathf.Lerp(.2f, 1, Mathf.Clamp01(time / 4.5f));
                AddKernel(b, kernel, (int)(time * Rate), .55f * near, false);
                time += 1 / f;
            }
            // Last strokes as it dies.
            foreach (float t in new[] {Off + .07f, Off + .19f, Off + .36f}) AddKernel(b, kernel, (int)(t * Rate), .3f, false);
            float tyre = 0;
            for (int i = 0; i < b.Length; i++)
            {
                float t = (float)i / Rate;
                float speed = Mathf.Clamp01(1 - t / Stop);
                float near = Mathf.Lerp(.2f, 1, Mathf.Clamp01(t / 4.5f));
                tyre += Coef(600) * (Noise(r) - tyre);
                float gravel = r.NextDouble() < speed * .004 ? Noise(r) * 2 : 0;
                b[i] += (tyre * .9f + gravel) * speed * near;
            }
            Thump(b, Off + .55f, .25f, r);
            LowpassOnce(b, 3200);
            return Clip("CarArrive", b, .85f);
        });

        // ---------- footsteps ----------

        public const int FootstepVariants = 4;

        // One footfall (heel then toe) on `surface`; variants differ in seed and a little in timing and tone.
        public static AudioClip Footstep(Surface surface, int variant) => Cached($"Step{surface}{variant}", () =>
        {
            var r = new Random(1000 + (int)surface * 37 + variant * 7);
            var b = Buffer(.42f);
            float roll = .035f + .03f * (float)r.NextDouble();
            float tone = .92f + .16f * (float)r.NextDouble();
            float peak = .8f;
            switch (surface)
            {
                case Surface.Wood:
                    // Hollow board: low knock, a ringing board mode and a little creak now and then.
                    StepThud(b, 0, .9f, 105 * tone, .045f, r);
                    Resonance(b, 0, .5f, 240 * tone, .05f);
                    Resonance(b, 0, .25f, 520 * tone, .03f);
                    StepThud(b, roll, .5f, 140 * tone, .03f, r);
                    Scuff(b, roll, .2f, 2200, .03f, r);
                    if (variant % 2 == 1) Creak(b, .05f, .18f, 430 * tone, r);
                    peak = .8f;
                    break;
                case Surface.Stone:
                    // Hard heel click, short and bright, then a gritty scuff.
                    Grains(b, 0, .004f, 1, 3500 * tone, 2.5f, 1, r);
                    StepThud(b, 0, .35f, 160 * tone, .018f, r);
                    Grains(b, roll, .004f, 1, 3000 * tone, 2.5f, .6f, r);
                    Scuff(b, roll, .35f, 4200, .06f, r);
                    peak = .7f;
                    break;
                case Surface.Gravel:
                    // Many small stones crunching under the sole.
                    StepThud(b, 0, .4f, 90 * tone, .03f, r);
                    Grains(b, 0, .11f, 55, 2800 * tone, 1.6f, .9f, r);
                    Grains(b, roll, .13f, 45, 3600 * tone, 1.6f, .7f, r);
                    peak = .75f;
                    break;
                case Surface.Metal:
                    // Van floor or sheet: dull clang with inharmonic partials.
                    StepThud(b, 0, .6f, 120 * tone, .03f, r);
                    foreach (var (f, g, d) in new[] {(410f, .5f, .16f), (1090f, .35f, .1f), (2310f, .2f, .07f), (3770f, .1f, .04f)})
                        Resonance(b, 0, g, f * tone, d);
                    Resonance(b, roll, .3f, 1090 * tone, .06f);
                    peak = .7f;
                    break;
                case Surface.Grass:
                    // Soft thud and a swish of blades.
                    StepThud(b, 0, .45f, 80 * tone, .03f, r);
                    Swish(b, 0, .16f, 2600 * tone, 1.2f, .9f, r);
                    Grains(b, .02f, .12f, 14, 4200, 2, .25f, r);
                    peak = .5f;
                    break;
                case Surface.Litter:
                    // Pine needles and dry leaves: crackle over a soft thud.
                    StepThud(b, 0, .4f, 85 * tone, .03f, r);
                    Grains(b, 0, .16f, 34, 3200 * tone, 1.3f, .85f, r);
                    Swish(b, roll, .12f, 1900 * tone, 1.5f, .35f, r);
                    peak = .55f;
                    break;
                case Surface.Dirt:
                    // Packed earth: dull, muffled, a little grit.
                    StepThud(b, 0, .9f, 75 * tone, .04f, r);
                    Swish(b, 0, .08f, 700 * tone, 1, .5f, r);
                    StepThud(b, roll, .45f, 95 * tone, .03f, r);
                    Grains(b, roll, .06f, 8, 2400, 2, .2f, r);
                    peak = .6f;
                    break;
            }
            var hp = new Biquad(); hp.SetHighpass(45, .7f);
            for (int i = 0; i < b.Length; i++) b[i] = hp.Process(b[i]) * Mathf.Clamp01((b.Length - i) / (.03f * Rate));
            return Clip($"Step{surface}{variant}", b, peak);
        });

        // Low body of a footfall: pitch drops as the sole settles, plus a short click of contact.
        static void StepThud(float[] b, float at, float gain, float freq, float decay, Random r)
        {
            int s = (int)(at * Rate), len = (int)(decay * 7 * Rate);
            float phase = 0, click = 0;
            for (int k = 0; k < len; k++)
            {
                float t = (float)k / Rate;
                phase += Tau * freq * Mathf.Lerp(1.4f, 1, Mathf.Clamp01(t / .02f)) / Rate;
                click += Coef(1800) * (Noise(r) - click);
                float v = Mathf.Sin(phase) * Mathf.Exp(-t / decay) + click * .6f * Mathf.Exp(-t / .003f);
                Put(b, s + k, v * gain * Mathf.Clamp01(t / .0015f), false);
            }
        }

        static void Resonance(float[] b, float at, float gain, float freq, float decay)
        {
            int s = (int)(at * Rate), len = (int)(decay * 6 * Rate);
            for (int k = 0; k < len; k++)
            {
                float t = (float)k / Rate;
                Put(b, s + k, gain * Mathf.Sin(Tau * freq * t) * Mathf.Exp(-t / decay) * Mathf.Clamp01(t / .001f), false);
            }
        }

        // `count` tiny impacts spread over `span` seconds (stones, needles), each a band-passed noise flick.
        static void Grains(float[] b, float at, float span, int count, float freq, float q, float gain, Random r)
        {
            var f = new Biquad();
            f.SetBandpass(freq, q);
            var burst = new float[b.Length];
            for (int c = 0; c < count; c++)
            {
                // Denser at the start of the contact.
                float u = (float)r.NextDouble();
                int s = (int)((at + span * u * u) * Rate), len = (int)(.004f * Rate);
                float amp = gain * (.3f + .7f * (float)r.NextDouble());
                for (int k = 0; k < len; k++)
                    if (s + k < burst.Length) burst[s + k] += Noise(r) * amp * Mathf.Exp(-(float)k / Rate / .0012f);
            }
            for (int i = 0; i < b.Length; i++) b[i] += f.Process(burst[i]) * 3;
        }

        // Band-passed noise with a rounded envelope: a sole brushing grass or soil.
        static void Swish(float[] b, float at, float dur, float freq, float q, float gain, Random r)
        {
            var f = new Biquad();
            f.SetBandpass(freq, q);
            int s = (int)(at * Rate), len = (int)(dur * Rate);
            for (int k = 0; k < len; k++)
            {
                float t = (float)k / Rate;
                float env = Mathf.Sin(Mathf.PI * Mathf.Pow(t / dur, .6f));
                Put(b, s + k, f.Process(Noise(r)) * env * gain * 2, false);
            }
        }

        static void Scuff(float[] b, float at, float gain, float freq, float dur, Random r) => Swish(b, at, dur, freq, 2, gain, r);

        // A board flexing: a few fast stick-slip ticks around a pitch.
        static void Creak(float[] b, float at, float gain, float freq, Random r)
        {
            float t = at;
            for (int k = 0; k < 9; k++)
            {
                Resonance(b, t, gain * (1 - k / 10f), freq * (1 + .05f * Noise(r)), .006f);
                t += .012f + .006f * (float)r.NextDouble();
            }
        }

        // ---------- building blocks ----------

        // ---------- anomaly and time of day ----------

        // Low drone that beats: pairs of close sines (55/57 Hz, 2 Hz beat; 82.5/83.25 Hz, .75 Hz beat) over a sub and a
        // dark rumble, softly saturated so small speakers still hear its harmonics. Every frequency fits the 4 s loop.
        public static AudioClip AnomalyDrone() => Cached("AnomalyDrone", () =>
        {
            const float L = 4;
            var r = new Random(301);
            int n = Samples(L);
            var rumble = Noise(n, r);
            LowpassLoop(rumble, 90);
            LowpassLoop(rumble, 90);
            float rumbleGain = 1 / Mathf.Max(1e-4f, Peak(rumble));
            var b = new float[n];
            for (int i = 0; i < n; i++)
            {
                float t = (float)i / Rate;
                float v = .55f * (Mathf.Sin(Tau * 55 * t) + Mathf.Sin(Tau * 57 * t))
                          + .3f * (Mathf.Sin(Tau * 82.5f * t + 1) + Mathf.Sin(Tau * 83.25f * t + 2))
                          + .35f * Mathf.Sin(Tau * 27.5f * t)
                          + .25f * rumble[i] * rumbleGain;
                b[i] = (float)Math.Tanh(1.6f * v);
            }
            return Loop("AnomalyDrone", b, .8f);
        });

        // Daytime songbirds: rising chirps, a two-note whistle and a trill, scattered over a 12 s loop.
        public static AudioClip Birds() => Cached("Birds", () =>
        {
            const float L = 12;
            var r = new Random(313);
            var b = Buffer(L);
            for (int k = 0; k < 9; k++)
            {
                float at = (float)r.NextDouble() * L;
                switch (k % 3)
                {
                    case 0:
                        int chirps = 3 + r.Next(4);
                        for (int c = 0; c < chirps; c++) Sweep(b, at + c * .11f, .06f, 3200 + 300 * c, 4600 + 200 * c, .7f, true);
                        break;
                    case 1:
                        Sweep(b, at, .22f, 2900, 2850, .6f, true);
                        Sweep(b, at + .3f, .3f, 2250, 2200, .6f, true);
                        break;
                    default:
                        for (int c = 0; c < 14; c++) Sweep(b, at + c * .04f, .03f, 4300, 3900, .45f, true);
                        break;
                }
            }
            return Loop("Birds", b, .6f);
        });

        // Radio interference: hiss swelling and fading with crackles and pops (3 s loop).
        public static AudioClip RadioStatic() => Cached("RadioStatic", () =>
        {
            const float L = 3;
            var r = new Random(331);
            int n = Samples(L);
            var b = Noise(n, r);
            HighpassLoop(b, 900);
            LowpassLoop(b, 5000);
            for (int i = 0; i < n; i++)
            {
                float t = (float)i / Rate;
                b[i] *= .35f + .3f * Mathf.Sin(Tau * 2 * t / L) * Mathf.Sin(Tau * 5 * t / L + 1);
            }
            for (int c = 0; c < 70; c++)
            {
                int at = r.Next(n);
                float gain = (float)(.4 + r.NextDouble() * 1.4) * (r.Next(2) == 0 ? 1 : -1);
                int len = 20 + r.Next(160);
                for (int k = 0; k < len; k++) Put(b, at + k, gain * Mathf.Exp(-k / (len * .25f)) * Noise(r), true);
            }
            return Loop("RadioStatic", b, .75f);
        });

        // Idle television: soft hiss with mains hum underneath (2 s loop, 50 Hz fits it).
        public static AudioClip TvHiss() => Cached("TvHiss", () =>
        {
            const float L = 2;
            var r = new Random(337);
            int n = Samples(L);
            var b = Noise(n, r);
            HighpassLoop(b, 1500);
            LowpassLoop(b, 7000);
            for (int i = 0; i < n; i++)
            {
                float t = (float)i / Rate;
                b[i] = .6f * b[i] + .12f * Mathf.Sin(Tau * 50 * t) + .05f * Mathf.Sin(Tau * 100 * t);
            }
            return Loop("TvHiss", b, .5f);
        });

        // An unintelligible whisper: breath noise through two moving formants, syllable by syllable, with sibilants.
        public static AudioClip Whisper(int variant) => Cached("Whisper" + variant, () =>
        {
            var r = new Random(347 + variant * 13);
            var vowels = new[] {(800f, 1200f), (500f, 1900f), (300f, 2300f), (500f, 900f), (350f, 800f)};
            int syllables = 5 + r.Next(4);
            var plan = new List<(float start, float dur, float f1, float f2, bool hiss)>();
            float at = .05f;
            for (int s = 0; s < syllables; s++)
            {
                bool hiss = r.NextDouble() < .35;
                float dur = hiss ? .08f + (float)r.NextDouble() * .07f : .12f + (float)r.NextDouble() * .14f;
                var (f1, f2) = vowels[r.Next(vowels.Length)];
                plan.Add((at, dur, f1, f2, hiss));
                at += dur + (float)r.NextDouble() * .05f;
            }
            var b = Buffer(at + .3f);
            float lowA = 0, bandA = 0, lowB = 0, bandB = 0, hp = 0;
            float f1Now = plan[0].f1, f2Now = plan[0].f2;
            int p = 0;
            for (int i = 0; i < b.Length; i++)
            {
                float t = (float)i / Rate;
                while (p < plan.Count - 1 && t > plan[p].start + plan[p].dur) p++;
                var (start, dur, f1, f2, hiss) = plan[p];
                float local = (t - start) / dur;
                float env = local < 0 || local > 1 ? 0 : Mathf.Sin(Mathf.PI * Mathf.Clamp01(local));
                f1Now += (f1 - f1Now) * .002f;
                f2Now += (f2 - f2Now) * .002f;
                float x = Noise(r);
                // Two state-variable band-passes (Q ~ 8) make the vowel; a high-pass of the same breath makes "s"/"sh".
                float ka = 2 * Mathf.Sin(Mathf.PI * f1Now / Rate), kb = 2 * Mathf.Sin(Mathf.PI * f2Now / Rate);
                float highA = x - lowA - .125f * bandA; bandA += ka * highA; lowA += ka * bandA;
                float highB = x - lowB - .125f * bandB; bandB += kb * highB; lowB += kb * bandB;
                hp += Coef(3500) * (x - hp);
                float voice = hiss ? (x - hp) * .9f : bandA * .12f + bandB * .08f;
                b[i] = voice * env;
            }
            return Clip("Whisper" + variant, b, .7f);
        });

        static void Sweep(float[] b, float start, float dur, float from, float to, float gain, bool wrap)
        {
            int s = (int)(start * Rate), len = (int)(dur * Rate);
            float phase = 0;
            for (int k = 0; k < len; k++)
            {
                float u = (float)k / len;
                phase += Tau * Mathf.Lerp(from, to, u) / Rate;
                Put(b, s + k, Mathf.Sin(Mathf.PI * u) * Mathf.Sin(phase) * gain, wrap);
            }
        }

        static float Peak(float[] b)
        {
            float max = 0;
            foreach (float v in b) max = Mathf.Max(max, Mathf.Abs(v));
            return max;
        }

        static AudioClip Cached(string name, Func<AudioClip> make)
        {
            if (cache.TryGetValue(name, out var clip) && clip) return clip;
            return cache[name] = make();
        }

        static int Samples(float seconds) => Mathf.CeilToInt(seconds * Rate);
        static float[] Buffer(float seconds) => new float[Samples(seconds)];
        static float Midi(int note) => 440 * Mathf.Pow(2, (note - 69) / 12f);
        static float Coef(float cutoff) => 1 - Mathf.Exp(-Tau * cutoff / Rate);
        static float Noise(Random r) => (float)(r.NextDouble() * 2 - 1);

        static float[] Noise(int n, Random r)
        {
            var b = new float[n];
            for (int i = 0; i < n; i++) b[i] = Noise(r);
            return b;
        }

        // Distance-like bell over a looping timeline.
        static float Swell(float t, float centre, float width, float loop)
        {
            float d = Mathf.Abs(t - centre);
            d = Mathf.Min(d, loop - d);
            return Mathf.Exp(-d * d / (2 * width * width));
        }

        static AudioClip Loop(string name, float[] b, float peak) => Clip(name, b, peak);

        static AudioClip Clip(string name, float[] b, float peak)
        {
            float max = 1e-6f;
            foreach (float v in b) max = Mathf.Max(max, Mathf.Abs(v));
            float gain = peak / max;
            for (int i = 0; i < b.Length; i++) b[i] *= gain;
            var clip = AudioClip.Create("Synth " + name, b.Length, 1, Rate, false);
            clip.SetData(b, 0);
            return clip;
        }

        // One-pole filters over a loop: the first pass settles the state at the seam, the second writes.
        static void LowpassLoop(float[] b, float cutoff)
        {
            float a = Coef(cutoff), y = 0;
            for (int i = 0; i < b.Length; i++) y += a * (b[i] - y);
            for (int i = 0; i < b.Length; i++) b[i] = y += a * (b[i] - y);
        }

        static void HighpassLoop(float[] b, float cutoff)
        {
            float a = Coef(cutoff), y = 0;
            for (int i = 0; i < b.Length; i++) y += a * (b[i] - y);
            for (int i = 0; i < b.Length; i++)
            {
                y += a * (b[i] - y);
                b[i] -= y;
            }
        }

        static void LowpassOnce(float[] b, float cutoff)
        {
            float a = Coef(cutoff), y = 0;
            for (int i = 0; i < b.Length; i++) b[i] = y += a * (b[i] - y);
        }

        // Writes past the end wrap to the start when wrap is set (loops) and are dropped otherwise.
        static void Put(float[] b, int i, float v, bool wrap)
        {
            if (wrap) b[((i % b.Length) + b.Length) % b.Length] += v;
            else if (i >= 0 && i < b.Length) b[i] += v;
        }

        static void Tone(float[] b, float start, float dur, float freq, float gain, float attack, float release, bool square = false, bool wrap = true)
        {
            int s = (int)(start * Rate), len = (int)(dur * Rate);
            for (int k = 0; k < len; k++)
            {
                float t = (float)k / Rate;
                float env = Mathf.Clamp01(t / attack) * Mathf.Clamp01((dur - t) / release);
                float v = Mathf.Sin(Tau * freq * t);
                if (square) v = (float)Math.Tanh(5 * v);
                Put(b, s + k, v * env * gain, wrap);
            }
        }

        // Electric-piano-like note: a few harmonics, the upper ones dying faster.
        static void Piano(float[] b, float start, float dur, float freq, float gain, bool wrap)
        {
            int s = (int)(start * Rate), len = (int)((dur + .4f) * Rate);
            for (int k = 0; k < len; k++)
            {
                float t = (float)k / Rate;
                float env = Mathf.Clamp01(t / .006f) * (t > dur ? Mathf.Clamp01(1 - (t - dur) / .4f) : 1);
                float v = Mathf.Sin(Tau * freq * t) * Mathf.Exp(-t * .9f)
                          + .35f * Mathf.Sin(Tau * 2 * freq * t) * Mathf.Exp(-t * 2.4f)
                          + .12f * Mathf.Sin(Tau * 3 * freq * t) * Mathf.Exp(-t * 4)
                          + .05f * Mathf.Sin(Tau * 7 * freq * t) * Mathf.Exp(-t * 18);
                Put(b, s + k, v * env * gain, wrap);
            }
        }

        // One combustion stroke: a damped low boom with a puff of exhaust noise.
        static float[] FiringKernel(Random r)
        {
            var k = new float[(int)(.05f * Rate)];
            float puff = 0;
            for (int i = 0; i < k.Length; i++)
            {
                float t = (float)i / Rate;
                puff += Coef(900) * (Noise(r) - puff);
                k[i] = Mathf.Exp(-t / .011f) * (Mathf.Sin(Tau * 82 * t) + .5f * Mathf.Sin(Tau * 163 * t)) + puff * 1.5f * Mathf.Exp(-t / .006f);
            }
            return k;
        }

        static void AddKernel(float[] b, float[] kernel, int at, float gain, bool wrap)
        {
            for (int i = 0; i < kernel.Length; i++) Put(b, at + i, kernel[i] * gain, wrap);
        }

        // Knuckles on wood: pitch-dropping thump, a woody ring and a click.
        static void Thump(float[] b, float at, float gain, Random r)
        {
            int s = (int)(at * Rate), len = (int)(.18f * Rate);
            float phase = 0, click = 0;
            for (int k = 0; k < len; k++)
            {
                float t = (float)k / Rate;
                phase += Tau * Mathf.Lerp(170, 90, Mathf.Clamp01(t / .05f)) / Rate;
                click += Coef(3000) * (Noise(r) - click);
                float v = Mathf.Sin(phase) * Mathf.Exp(-t / .035f) + .4f * Mathf.Sin(Tau * 430 * t) * Mathf.Exp(-t / .02f) + click * .8f * Mathf.Exp(-t / .004f);
                Put(b, s + k, v * gain, false);
            }
        }

        static void Click(float[] b, float at, float gain, Random r)
        {
            int s = (int)(at * Rate), len = (int)(.03f * Rate);
            for (int k = 0; k < len; k++)
            {
                float t = (float)k / Rate;
                Put(b, s + k, gain * (Noise(r) * Mathf.Exp(-t / .0015f) + .6f * Mathf.Sin(Tau * 2600 * t) * Mathf.Exp(-t / .004f)), false);
            }
        }

        // A door thrown open against its stop: heavy boom, wood crack, rattle.
        static void Slam(float[] b, float at, float gain, Random r)
        {
            int s = (int)(at * Rate), len = (int)(.6f * Rate);
            float phase = 0, crack = 0, rattle = 0;
            for (int k = 0; k < len; k++)
            {
                float t = (float)k / Rate;
                phase += Tau * Mathf.Lerp(75, 45, Mathf.Clamp01(t / .15f)) / Rate;
                float n = Noise(r);
                crack += Coef(2500) * (n - crack);
                rattle += Coef(700) * (n - rattle);
                float v = Mathf.Sin(phase) * Mathf.Exp(-t / .08f) + crack * 1.2f * Mathf.Exp(-t / .02f) + rattle * .5f * Mathf.Exp(-t / .2f);
                Put(b, s + k, v * gain, false);
            }
        }

        // Starter rope pulled out: a rising zip.
        static void Rope(float[] b, float at, Random r)
        {
            int s = (int)(at * Rate), len = (int)(.35f * Rate);
            var f = new Biquad();
            for (int k = 0; k < len; k++)
            {
                float t = (float)k / Rate;
                f.SetBandpass(Mathf.Lerp(600, 2200, t / .35f), 3);
                Put(b, s + k, f.Process(Noise(r)) * Mathf.Sin(Mathf.PI * t / .35f) * 1.6f, false);
            }
        }

        // RBJ biquad, coefficients updated per sample where needed.
        sealed class Biquad
        {
            float b0, b1, b2, a1, a2, x1, x2, y1, y2;

            public void SetBandpass(float freq, float q)
            {
                float w = Tau * freq / Rate, alpha = Mathf.Sin(w) / (2 * q), a0 = 1 + alpha;
                b0 = alpha / a0; b1 = 0; b2 = -alpha / a0;
                a1 = -2 * Mathf.Cos(w) / a0; a2 = (1 - alpha) / a0;
            }

            public void SetLowpass(float freq, float q)
            {
                float w = Tau * freq / Rate, alpha = Mathf.Sin(w) / (2 * q), c = Mathf.Cos(w), a0 = 1 + alpha;
                b0 = (1 - c) / 2 / a0; b1 = (1 - c) / a0; b2 = b0;
                a1 = -2 * c / a0; a2 = (1 - alpha) / a0;
            }

            public void SetHighpass(float freq, float q)
            {
                float w = Tau * freq / Rate, alpha = Mathf.Sin(w) / (2 * q), c = Mathf.Cos(w), a0 = 1 + alpha;
                b0 = (1 + c) / 2 / a0; b1 = -(1 + c) / a0; b2 = b0;
                a1 = -2 * c / a0; a2 = (1 - alpha) / a0;
            }

            public float Process(float x)
            {
                float y = b0 * x + b1 * x1 + b2 * x2 - a1 * y1 - a2 * y2;
                x2 = x1; x1 = x; y2 = y1; y1 = y;
                return y;
            }
        }
    }
}
