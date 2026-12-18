using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace TvReplay.EditorChecks
{
    // Batch check of the recording ring and the segment choice (pure code, no scene):
    //   Unity.exe -batchmode -projectPath . -executeMethod TvReplay.EditorChecks.ReplayBufferCheck.Run -logFile Builds/TvCheck.log
    // Logs "REPLAY CHECK PASS" and exits 0, or lists failures and exits 1. Safe to delete once TvReplay is merged.
    public static class ReplayBufferCheck
    {
        static readonly List<string> failures = new();
        static int checks;

        static void Check(bool ok, string what)
        {
            checks++;
            if (!ok) failures.Add(what);
        }

        static void Fill(ReplayBuffer b, float seconds, Func<float, int> inView, float from = 0)
        {
            var one = new Sample[2];
            for (int i = 0; i < seconds * ReplayBuffer.Rate; i++)
            {
                float t = from + i / (float)ReplayBuffer.Rate;
                one[0] = new Sample {Id = 1, Position = new Vector3(t, 0, 0), Yaw = 350 + t, Speed = 1};
                one[1] = new Sample {Id = 2, Position = new Vector3(0, 0, -t), Yaw = 10, Crouched = t > 5};
                b.Write(t, one, inView(t));
            }
        }

        public static void Run()
        {
            failures.Clear();
            checks = 0;

            // Capacity and wrap-around.
            var ring = new ReplayBuffer(600f);
            Check(ring.Capacity == 7200, "10 min at 12 Hz is 7200 frames");
            Fill(ring, 700, _ => 0);
            Check(ring.Count == 7200, "ring stays at capacity");
            Check(Mathf.Abs(ring.Time(0) - (700 - 600)) < .01f, "oldest frame is 10 min old after wrap");
            Check(Mathf.Abs(ring.Time(ring.Count - 1) - (700 - 1 / 12f)) < .01f, "newest frame is the last written");
            Check(ring.Players(5).Length == 2 && ring.Players(5)[1].Id == 2, "players kept per frame after wrap");

            // Too many players are clipped, not overflowing into the next frame.
            var crowd = new ReplayBuffer(4);
            var many = new Sample[ReplayBuffer.MaxPlayers + 3];
            for (int i = 0; i < many.Length; i++) many[i].Id = i;
            crowd.Write(0, many, 3);
            crowd.Write(1, many.AsSpan(0, 1), 0);
            Check(crowd.Players(0).Length == ReplayBuffer.MaxPlayers, "frame clipped to MaxPlayers");
            Check(crowd.Players(1).Length == 1 && crowd.Players(1)[0].Id == 0, "next frame unaffected by clipping");

            // Segment: the busiest stretch inside the last 3 minutes.
            var b = new ReplayBuffer(600f);
            // 0..400 s recorded; players in view during 300..318 s (inside the last 3 min) and 100..140 s (too old).
            Fill(b, 400, t => t >= 300 && t < 318 ? 2 : t >= 100 && t < 140 ? 3 : 0);
            Check(b.PickSegment(180, 15, out int f, out int l, out float mean), "segment found");
            float start = b.Time(f), end = b.Time(l);
            Check(start >= 300 - .01f && end < 318, $"segment inside the busy stretch ({start:0.00}..{end:0.00})");
            Check(Mathf.Abs(end - start - (15 - 1 / 12f)) < .01f, "segment is 15 s long");
            Check(Mathf.Abs(mean - 2) < .01f, "mean players in view is 2");
            Check(start >= b.Time(b.Count - 1) - 180, "segment not older than 3 min");

            // A busier stretch later wins over an earlier one.
            var c = new ReplayBuffer(600f);
            Fill(c, 300, t => t >= 150 && t < 170 ? 1 : t >= 250 && t < 270 ? 2 : 0);
            c.PickSegment(180, 20, out f, out l, out mean);
            Check(Mathf.Abs(c.Time(f) - 250) < .01f, $"busiest stretch chosen (starts at {c.Time(f):0.00})");
            // Equal stretches: the more recent one.
            var d = new ReplayBuffer(600f);
            Fill(d, 300, t => t >= 150 && t < 170 || t >= 250 && t < 270 ? 1 : 0);
            d.PickSegment(180, 20, out f, out l, out mean);
            Check(Mathf.Abs(d.Time(f) - 250) < .01f, $"tie goes to the recent stretch (starts at {d.Time(f):0.00})");
            // Nobody in view at all: the most recent stretch.
            var e = new ReplayBuffer(600f);
            Fill(e, 300, _ => 0);
            e.PickSegment(180, 17, out f, out l, out mean);
            Check(l == e.Count - 1 && mean == 0, "empty view gives the latest stretch");

            // Short history: everything there is.
            var s = new ReplayBuffer(600f);
            Fill(s, 6, _ => 1);
            Check(s.PickSegment(180, 15, out f, out l, out mean) && f == 0 && l == s.Count - 1, "short history replayed whole");
            Check(!new ReplayBuffer(10).PickSegment(180, 15, out _, out _, out _), "empty buffer gives no segment");

            // Interpolated poses.
            int hint = 0;
            Check(b.PoseAt(1, 300 + 1 / 24f, ref hint, out var p) && Mathf.Abs(p.Position.x - (300 + 1 / 24f)) < .01f,
                "position interpolated between frames");
            Check(Mathf.Abs(Mathf.DeltaAngle(p.Yaw, 650 + 1 / 24f)) < .05f, "yaw interpolated across 360");
            Check(b.PoseAt(2, 310, ref hint, out p) && p.Crouched, "crouch carried");
            Check(!b.PoseAt(9, 310, ref hint, out _), "unknown player not posed");
            int back = b.Count - 1;
            Check(b.PoseAt(1, 305, ref back, out p) && Mathf.Abs(p.Position.x - 305) < .01f, "hint searched backwards");

            if (failures.Count == 0) Debug.Log($"REPLAY CHECK PASS ({checks} checks)");
            else foreach (var x in failures) Debug.LogError("REPLAY CHECK FAIL " + x);
            EditorApplication.Exit(failures.Count == 0 ? 0 : 1);
        }
    }
}
