using System;
using UnityEngine;

namespace TvReplay
{
    // One player at one moment of the recording.
    public struct Sample
    {
        public int Id;
        public Vector3 Position;
        public float Yaw, Pitch, Speed;
        public bool Crouched;
    }

    // Fixed-size ring of recorded frames: no allocation after construction, oldest frames are overwritten.
    // Frame index 0 is the oldest frame still held, Count - 1 the newest.
    public sealed class ReplayBuffer
    {
        public const int Rate = 12, MaxPlayers = 8;

        readonly float[] times;
        readonly byte[] counts, inView;
        readonly Sample[] samples;
        int head, count;

        public ReplayBuffer(float seconds) : this(Mathf.CeilToInt(seconds * Rate)) {}

        public ReplayBuffer(int capacity)
        {
            if (capacity < 2) throw new ArgumentOutOfRangeException(nameof(capacity));
            times = new float[capacity];
            counts = new byte[capacity];
            inView = new byte[capacity];
            samples = new Sample[capacity * MaxPlayers];
        }

        public int Capacity => times.Length;
        public int Count => count;

        int Slot(int frame) => (head - count + frame + Capacity) % Capacity;

        public float Time(int frame) => times[Slot(frame)];
        public int InView(int frame) => inView[Slot(frame)];
        public ReadOnlySpan<Sample> Players(int frame) => new(samples, Slot(frame) * MaxPlayers, counts[Slot(frame)]);

        // Players beyond MaxPlayers are dropped from the frame.
        public void Write(float time, ReadOnlySpan<Sample> players, int playersInView)
        {
            int n = Mathf.Min(players.Length, MaxPlayers);
            players.Slice(0, n).CopyTo(new Span<Sample>(samples, head * MaxPlayers, MaxPlayers));
            times[head] = time;
            counts[head] = (byte)n;
            inView[head] = (byte)Mathf.Clamp(playersInView, 0, 255);
            head = (head + 1) % Capacity;
            if (count < Capacity) count++;
        }

        public void Clear() => head = count = 0;

        // The stretch of `length` seconds inside the last `lookback` seconds (counted back from the newest frame) with the
        // most players in the security camera's view, summed over its frames. Ties go to the more recent stretch.
        // With less history than `length`, the whole recent history is returned. False only when nothing is recorded.
        public bool PickSegment(float lookback, float length, out int first, out int last, out float meanInView)
        {
            first = last = 0;
            meanInView = 0;
            if (count == 0) return false;
            int newest = count - 1;
            float since = Time(newest) - lookback;
            int oldest = newest;
            while (oldest > 0 && Time(oldest - 1) >= since) oldest--;
            int window = Mathf.Max(1, Mathf.RoundToInt(length * Rate));
            int available = newest - oldest + 1;
            if (available <= window)
            {
                first = oldest;
                last = newest;
                meanInView = Sum(first, last) / (float)available;
                return true;
            }
            int sum = Sum(oldest, oldest + window - 1), best = sum, bestFirst = oldest;
            for (int start = oldest + 1; start + window - 1 <= newest; start++)
            {
                sum += InView(start + window - 1) - InView(start - 1);
                if (sum >= best) {best = sum; bestFirst = start;}
            }
            first = bestFirst;
            last = bestFirst + window - 1;
            meanInView = best / (float)window;
            return true;
        }

        int Sum(int from, int to)
        {
            int s = 0;
            for (int i = from; i <= to; i++) s += InView(i);
            return s;
        }

        // The pose of player `id` at `time`, interpolated between the two frames around it (searched from `hint` on).
        // False if the player is missing from either frame. `hint` is advanced for sequential playback.
        public bool PoseAt(int id, float time, ref int hint, out Sample result)
        {
            result = default;
            if (count == 0) return false;
            hint = Mathf.Clamp(hint, 0, count - 1);
            while (hint > 0 && Time(hint) > time) hint--;
            while (hint < count - 1 && Time(hint + 1) <= time) hint++;
            if (!Find(hint, id, out var a)) return false;
            if (hint == count - 1 || !Find(hint + 1, id, out var b)) {result = a; return true;}
            float t0 = Time(hint), t1 = Time(hint + 1);
            float k = t1 > t0 ? Mathf.Clamp01((time - t0) / (t1 - t0)) : 0;
            result = new Sample
            {
                Id = id,
                Position = Vector3.Lerp(a.Position, b.Position, k),
                Yaw = Mathf.LerpAngle(a.Yaw, b.Yaw, k),
                Pitch = Mathf.Lerp(a.Pitch, b.Pitch, k),
                Speed = Mathf.Lerp(a.Speed, b.Speed, k),
                Crouched = k < .5f ? a.Crouched : b.Crouched,
            };
            return true;
        }

        bool Find(int frame, int id, out Sample sample)
        {
            foreach (var s in Players(frame))
                if (s.Id == id) {sample = s; return true;}
            sample = default;
            return false;
        }
    }
}
