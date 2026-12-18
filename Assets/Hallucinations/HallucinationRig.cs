using System;
using System.Collections;
using System.Collections.Generic;
using Net;
using Prologue;
using UnityEngine;
using UnityEngine.SceneManagement;
using Random = UnityEngine.Random;

namespace Hallucinations
{
    // Client-side hallucinations of "00:08 Something is wrong". Created at runtime in NetTest, Homestead or any scene
    // with an "Anchors" root; everything it makes is local to this client (no NetworkObject).
    // - FigureAtWindow (private): a silhouette at a window anchor this player cannot see right now;
    // - ClockStop (private): the wall clock, present for everybody, freezes its second hand for this player only.
    public sealed class HallucinationRig : MonoBehaviour
    {
        public static HallucinationRig Instance {get; private set;}

        // Sight lines ignore triggers and the Ignore Raycast layer (the figure itself).
        const int SightMask = ~(1 << 2);
        // If every window is in sight, wait this long for the player to turn away before giving up.
        const float PreferWithin = 30, RetryFor = 15;

        static readonly Plane[] planes = new Plane[6];
        static readonly float[] SightSamples = {.92f, .62f, .25f};
        readonly List<(Cue cue, Action<CueArgs> handler)> handlers = new();
        Material dark, lit;
        WallClock clock;
        WindowFigure figure;
        Coroutine pendingFigure;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            SceneManager.sceneLoaded -= OnSceneLoaded;
            SceneManager.sceneLoaded += OnSceneLoaded;
            TryCreate();
        }

        static void OnSceneLoaded(Scene scene, LoadSceneMode mode) => TryCreate();

        static void TryCreate()
        {
            if (Instance) return;
            string scene = SceneManager.GetActiveScene().name;
            if (scene != "NetTest" && scene != "Homestead" && !GameObject.Find(HallucinationAnchors.Root)) return;
            new GameObject("HallucinationRig").AddComponent<HallucinationRig>();
        }

        void Awake()
        {
            Instance = this;
            dark = Resources.Load<Material>("HallucinationUnlit");
            lit = Resources.Load<Material>("HallucinationLit");
            if (!dark || !lit) Debug.LogWarning("HALLU materials missing from Resources; hallucinations use a fallback shader");
            if (!dark) dark = new Material(Shader.Find("Universal Render Pipeline/Unlit")) {color = new Color(.012f, .012f, .016f)};
            if (!lit) lit = new Material(Shader.Find("Universal Render Pipeline/Lit"));
        }

        void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }

        void OnEnable()
        {
            Handle(Cue.FigureAtWindow, OnFigureAtWindow);
            Handle(Cue.ClockStop, OnClockStop);
        }

        void OnDisable()
        {
            foreach (var (cue, handler) in handlers) PrologueDirector.Unhandle(cue, handler);
            handlers.Clear();
        }

        void Start() => EnsureClock();

        void Handle(Cue cue, Action<CueArgs> handler)
        {
            PrologueDirector.HandleOnClient(cue, handler);
            handlers.Add((cue, handler));
        }

        void EnsureClock()
        {
            if (clock || !HallucinationAnchors.TryGet(HallucinationAnchors.WallClock, out var pose)) return;
            clock = WallClock.Build(pose, lit);
            clock.transform.SetParent(transform, true);
            Debug.Log($"HALLU wall clock at {Fmt(pose.position)}");
        }

        // ---------- ClockStop ----------

        void OnClockStop(CueArgs args)
        {
            EnsureClock();
            if (!clock)
            {
                Debug.Log("HALLU ClockStop: no Anchor_WallClock in this scene");
                return;
            }
            float seconds = Random.Range(20f, 30f);
            clock.Freeze(seconds);
            Debug.Log($"HALLU clock second hand stopped for {seconds:0.0} s" + (args.Target ? " for " + args.Target.DisplayName : ""));
        }

        // ---------- FigureAtWindow ----------

        void OnFigureAtWindow(CueArgs args)
        {
            if (pendingFigure != null) StopCoroutine(pendingFigure);
            pendingFigure = StartCoroutine(PlaceFigure(args.Target ? args.Target.DisplayName : "?"));
        }

        // A window nobody can see from here; if every window is in sight, keep trying for a few seconds.
        IEnumerator PlaceFigure(string target)
        {
            for (float waited = 0; waited <= RetryFor; waited += .25f)
            {
                var local = PlayerNet.Local;
                if (local && local.View && TryPickWindow(local, out var name, out var pose, out string why))
                {
                    if (figure) Destroy(figure.gameObject);
                    figure = WindowFigure.Spawn(pose, name, dark);
                    figure.transform.SetParent(transform, true);
                    Debug.Log($"HALLU figure at {name} {Fmt(pose.position)} for {target} ({why})");
                    pendingFigure = null;
                    yield break;
                }
                yield return new WaitForSeconds(.25f);
            }
            Debug.Log("HALLU FigureAtWindow: every window was in sight, skipped");
            pendingFigure = null;
        }

        bool TryPickWindow(PlayerNet local, out string name, out Pose pose, out string why)
        {
            name = null;
            pose = default;
            why = null;
            var windows = HallucinationAnchors.Windows();
            if (windows.Count == 0) {why = "no window anchors"; return false;}
            GeometryUtility.CalculateFrustumPlanes(local.View, planes);
            var near = new List<(string, Pose, string)>();
            var far = new List<(string, Pose, string)>();
            foreach (var (n, p) in windows)
            {
                bool inView = Visibility.InFrustum(planes, Visibility.FigureBounds(p.position, WindowFigure.Height, WindowFigure.Radius));
                bool occluded = inView && Occluded(local.View.transform.position, p.position, WindowFigure.Height);
                if (Visibility.Seen(inView, occluded)) continue;
                var entry = (n, p, inView ? "behind geometry" : "outside the view");
                float distance = Vector3.Distance(local.transform.position, p.position);
                (distance <= PreferWithin ? near : far).Add(entry);
            }
            var pool = near.Count > 0 ? near : far;
            if (pool.Count == 0) return false;
            (name, pose, why) = pool[Random.Range(0, pool.Count)];
            return true;
        }

        // ---------- sight ----------

        // Used by the figure every frame: in the local camera's view and not hidden behind geometry.
        public static bool Sees(Camera view, Vector3 feet, float height, float radius)
        {
            GeometryUtility.CalculateFrustumPlanes(view, planes);
            bool inView = Visibility.InFrustum(planes, Visibility.FigureBounds(feet, height, radius));
            return Visibility.Seen(inView, inView && Occluded(view.transform.position, feet, height));
        }

        // Hidden only if every sample point (head, chest, knees) is blocked from the eye.
        static bool Occluded(Vector3 eye, Vector3 feet, float height)
        {
            foreach (float f in SightSamples)
                if (!Physics.Linecast(eye, feet + Vector3.up * height * f, SightMask, QueryTriggerInteraction.Ignore))
                    return false;
            return true;
        }

        static string Fmt(Vector3 v) => $"({v.x:0.0}, {v.y:0.0}, {v.z:0.0})";
    }
}
