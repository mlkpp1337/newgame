using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using Game.UI;
using Net;
using UnityEngine;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;

namespace Bench
{
    // BadDecisions.exe -benchmark [-preset low|medium|high|ultra]
    // In Homestead: applies the preset, uncaps the frame rate, hides the lobby menu and flies its own camera (above the
    // lobby camera) along a fixed 60 s route — forest edge, yard, porch, living room, trail to the lookout tower, road —
    // recording every frame time. Writes bench-<preset>.csv next to the executable and quits. No network is started.
    [DefaultExecutionOrder(10000)]
    public sealed class BenchmarkRun : MonoBehaviour
    {
        // Warm-up: the whole route once at 6x speed, not recorded, so shaders and meshes first seen on the way are compiled
        // and uploaded before the measured pass (the first pass otherwise shows a 0.3–0.7 s hitch and many slow frames).
        public const float Warmup = 10, Duration = 60;

        // Route: time (s), position, look-at point. `ground` = height above the ground under the point (Physics.Raycast);
        // otherwise y is absolute (inside the house the floor is at 0.6 m, eye height 1.6 m above it).
        struct Key
        {
            public float Time, Y;
            public Vector3 At, Look;
            public bool Ground;

            public Key(float time, float x, float y, float z, bool ground, Vector3 look)
            {
                Time = time;
                At = new Vector3(x, 0, z);
                Y = y;
                Ground = ground;
                Look = look;
            }
        }

        static readonly Key[] Route =
        {
            new(0, 32, 3, -30, true, new Vector3(10, 2, -10)),        // forest edge across the road
            new(6, 10.75f, 2.2f, -18, true, new Vector3(4, 2, -4)),   // in the gate
            new(12, 3, 1.8f, -6, true, new Vector3(-3, 2.2f, 2)),     // yard
            new(17, -3, 2.3f, -.6f, false, new Vector3(-3, 2.2f, 5)), // porch, facing the front door
            new(21, -3, 2.2f, 3.6f, false, new Vector3(-9, 1.8f, 6)), // through the door
            new(27, -7, 2.2f, 6, false, new Vector3(-11.6f, 1.3f, 6.8f)), // living room, fireplace
            new(32, -4.5f, 2.2f, 4, false, new Vector3(-3, 2.2f, -2)),
            new(35, -3, 2.3f, -.8f, false, new Vector3(-16, 2, -8)),  // back out on the porch
            new(38, -18, 3, -4, true, new Vector3(-20, 3, 25)),       // round the west end of the house
            new(41, -20, 5, 24, true, new Vector3(-78, 30, 112)),     // north-west corner of the lot
            // No trail through the forest yet (pines every ~5 m), so the way to the lookout tower is over the crowns.
            new(46, -46, 26, 62, true, new Vector3(-78, 35, 112)),
            new(50, -66, 32, 98, true, new Vector3(-78, 42, 112)),   // at the tower on the hill, above the crowns
            new(54, -40, 30, 40, true, new Vector3(0, 0, -22)),       // back over the forest
            new(60, 0, 3, -22, true, new Vector3(30, 1, -22)),        // down onto the road
        };

        // The house footprint (with eaves): no ground clamp in here, the ray would land on the roof.
        static readonly Rect House = new(-12.6f, 1.4f, 19.2f, 13.2f);
        const float MinClearance = 1.2f;

        Camera view;
        Camera lobby;
        Vector3[] points, looks;
        readonly List<float> frames = new(8000);
        GraphicsPreset preset;
        float started;
        string applied;
        bool done;
        float warmupMax;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            if (NetSession.Arg("-benchmark") == null) return;
            SceneManager.sceneLoaded -= OnSceneLoaded;
            SceneManager.sceneLoaded += OnSceneLoaded;
            TryStart();
        }

        static void OnSceneLoaded(Scene scene, LoadSceneMode mode) => TryStart();

        static void TryStart()
        {
            if (FindAnyObjectByType<BenchmarkRun>() || SceneManager.GetActiveScene().name != "Homestead") return;
            new GameObject("Benchmark").AddComponent<BenchmarkRun>();
        }

        void Start()
        {
            string arg = NetSession.Arg("-preset");
            preset = GraphicsSettingsStore.Preset;
            if (!string.IsNullOrEmpty(arg) && !GraphicsSettingsStore.TryParse(arg, out preset))
            {
                Debug.LogError($"BENCH unknown preset '{arg}', use low, medium, high or ultra");
                preset = GraphicsSettingsStore.Preset;
            }
            applied = GraphicsSettingsStore.Apply(preset);
            QualitySettings.vSyncCount = 0;
            Application.targetFrameRate = -1;
            Debug.Log("BENCH " + applied);

            var menu = FindAnyObjectByType<GameMenu>();
            if (menu) menu.gameObject.SetActive(false);
            var session = FindAnyObjectByType<NetSession>();
            lobby = session ? session.lobbyCamera : null;
            if (!lobby) {var go = GameObject.Find("LobbyCamera"); if (go) lobby = go.GetComponent<Camera>();}

            view = new GameObject("BenchmarkCamera").AddComponent<Camera>();
            view.transform.SetParent(transform, false);
            view.fieldOfView = 60;
            view.nearClipPlane = .1f;
            view.farClipPlane = 600;
            view.depth = (lobby ? lobby.depth : 0) + 1;
            var data = view.GetUniversalAdditionalCameraData();
            data.renderPostProcessing = true;
            data.antialiasing = AntialiasingMode.SubpixelMorphologicalAntiAliasing;

            points = new Vector3[Route.Length];
            looks = new Vector3[Route.Length];
            for (int i = 0; i < Route.Length; i++)
            {
                var k = Route[i];
                float y = k.Ground ? GroundAt(k.At) + k.Y : k.Y;
                points[i] = new Vector3(k.At.x, y, k.At.z);
                looks[i] = k.Look;
            }
            Place(0, true);
            started = Time.unscaledTime;
            Debug.Log(FormattableString.Invariant($"BENCH {preset} on {SystemInfo.graphicsDeviceName}, {Screen.width}x{Screen.height}, warm-up pass {Warmup} s then {Duration} s"));
        }

        void LateUpdate()
        {
            // NetSession re-enables the lobby camera every LateUpdate; this runs after it, so the lobby view is not
            // rendered underneath (it would double the cost being measured).
            if (lobby) lobby.enabled = false;
            if (done || points == null) return;
            float t = Time.unscaledTime - started - Warmup;
            if (t < 0)
            {
                if (Time.unscaledTime - started > .5f) warmupMax = Mathf.Max(warmupMax, Time.unscaledDeltaTime * 1000);
                Place(Mathf.Clamp(t + Warmup, 0, Warmup) / Warmup * Duration, false);
                return;
            }
            frames.Add(Time.unscaledDeltaTime * 1000);
            if (t >= Duration) {Finish(); return;}
            // The measured pass starts with a cut back to the start of the route.
            Place(t, frames.Count == 1);
        }

        void Place(float t, bool snap)
        {
            int i = 0;
            while (i < Route.Length - 2 && t > Route[i + 1].Time) i++;
            float u = Mathf.Clamp01((t - Route[i].Time) / (Route[i + 1].Time - Route[i].Time));
            Vector3 p = CatmullRom(points, i, u), look = CatmullRom(looks, i, u);
            if (!House.Contains(new Vector2(p.x, p.z))) p.y = Mathf.Max(p.y, GroundAt(p) + MinClearance);
            var rotation = Quaternion.LookRotation(look - p);
            view.transform.SetPositionAndRotation(p, snap ? rotation : Quaternion.Slerp(view.transform.rotation, rotation, 1 - Mathf.Exp(-4 * Time.unscaledDeltaTime)));
        }

        static Vector3 CatmullRom(Vector3[] p, int i, float u)
        {
            Vector3 p0 = p[Mathf.Max(i - 1, 0)], p1 = p[i], p2 = p[i + 1], p3 = p[Mathf.Min(i + 2, p.Length - 1)];
            float u2 = u * u, u3 = u2 * u;
            return .5f * (2 * p1 + (p2 - p0) * u + (2 * p0 - 5 * p1 + 4 * p2 - p3) * u2 + (3 * p1 - p0 - 3 * p2 + p3) * u3);
        }

        static float GroundAt(Vector3 p)
        {
            var hits = Physics.RaycastAll(new Vector3(p.x, 400, p.z), Vector3.down, 800, ~0, QueryTriggerInteraction.Ignore);
            float lowest = float.MaxValue;
            // The lowest hit is the ground (a ray from above may first meet a tree trunk or the fence).
            foreach (var h in hits) lowest = Mathf.Min(lowest, h.point.y);
            return lowest == float.MaxValue ? 0 : lowest;
        }

        void Finish()
        {
            done = true;
            var s = BenchStats.Compute(frames);
            string folder = Path.GetDirectoryName(Application.dataPath);
            string path = Path.Combine(folder, $"bench-{preset.ToString().ToLowerInvariant()}.csv");
            var inv = CultureInfo.InvariantCulture;
            var csv = new StringBuilder();
            csv.AppendLine("frame,ms");
            for (int i = 0; i < frames.Count; i++) csv.Append(i + 1).Append(',').AppendLine(frames[i].ToString("0.###", inv));
            csv.AppendLine();
            csv.AppendLine("summary,value");
            csv.AppendLine("preset," + preset);
            csv.AppendLine("gpu," + Quote(SystemInfo.graphicsDeviceName));
            csv.AppendLine("cpu," + Quote(SystemInfo.processorType));
            csv.AppendLine($"resolution,{Screen.width}x{Screen.height}");
            csv.AppendLine("frames," + s.Frames);
            csv.AppendLine("seconds," + s.Seconds.ToString("0.00", inv));
            csv.AppendLine("avg_fps," + s.AverageFps.ToString("0.0", inv));
            csv.AppendLine("low_1pct_fps," + s.Low1Fps.ToString("0.0", inv));
            csv.AppendLine("low_0.1pct_fps," + s.Low01Fps.ToString("0.0", inv));
            csv.AppendLine("max_frame_ms," + s.MaxFrameMs.ToString("0.00", inv));
            csv.AppendLine("warmup_max_frame_ms," + warmupMax.ToString("0.00", inv));
            csv.AppendLine("settings," + Quote(applied));
            File.WriteAllText(path, csv.ToString());
            Debug.Log(FormattableString.Invariant(
                $"BENCH DONE {preset}: avg {s.AverageFps:0.0} fps, 1% low {s.Low1Fps:0.0}, 0.1% low {s.Low01Fps:0.0}, max frame {s.MaxFrameMs:0.00} ms, {s.Frames} frames in {s.Seconds:0.0} s, {SystemInfo.graphicsDeviceName}, {Screen.width}x{Screen.height} → {path}"));
            Application.Quit(0);
        }

        static string Quote(string s) => "\"" + (s ?? "").Replace("\"", "'") + "\"";
    }
}
