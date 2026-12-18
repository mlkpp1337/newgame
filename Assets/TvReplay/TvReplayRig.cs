using System;
using System.Collections.Generic;
using System.Diagnostics;
using Net;
using Prologue;
using Route;
using Unity.Profiling;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;
using Debug = UnityEngine.Debug;
using Random = UnityEngine.Random;

namespace TvReplay
{
    // Cue.TvReplay (private): the living-room TV plays back a recent stretch of the players, filmed by the "security
    // camera" at Anchor_LivingCam. Every client records every player locally at 12 Hz into a ten-minute ring (no network
    // traffic). On the cue it picks the 15–20 s of the last three minutes with the most players in that camera's view and
    // plays it back with Route.Traveller "ghosts" that only the TV camera sees; the live players are hidden from it.
    // The TV camera renders 256x192 at about 11 fps, and only while the screen is in the local player's sight.
    // Everyone else's TV stays switched off.
    public sealed class TvReplayRig : MonoBehaviour
    {
        public static TvReplayRig Instance {get; private set;}

        // An unnamed layer nobody else uses (ProjectSettings/TagManager.asset leaves 6–31 empty). Only the TV camera
        // renders it; the ghosts are also force-hidden from every other camera.
        public const int GhostLayer = 29;
        const float BufferSeconds = 600, Lookback = 180, MinLength = 15, MaxLength = 20;
        const float RenderFps = 11, SnowBefore = .8f, SnowAfter = 1.5f;
        const float CamFov = 60, CamAspect = 4f / 3, CamNear = .05f, CamFar = 30;
        const int Width = 256, Height = 192;
        const int SightMask = ~(1 << 2 | 1 << GhostLayer);

        enum Mode {Off, Snow, Replay}

        static readonly ProfilerMarker RecordMarker = new("TvReplay.Record");
        static readonly Plane[] planes = new Plane[6];
        static readonly float[] SightHeights = {1.45f, .9f};
        static readonly int ModeId = Shader.PropertyToID("_Mode"), ReplayTexId = Shader.PropertyToID("_ReplayTex");

        readonly ReplayBuffer buffer = new(BufferSeconds);
        readonly Sample[] scratch = new Sample[ReplayBuffer.MaxPlayers];
        readonly Dictionary<int, (Vector3 position, float time)> previous = new();
        readonly Dictionary<int, Ghost> ghosts = new();
        readonly List<Renderer> hidden = new(), found = new();
        readonly Stopwatch watch = new();
        Action<CueArgs> handler;

        Material screenMaterial;
        Renderer screen;
        Pose screenPose, cameraPose;
        Camera tvCamera;
        RenderTexture target;

        float nextSample, nextRender;
        ReplayBuffer clip;
        float playStart, playEnd, offAt;
        string audience;
        Mode state;

        // Costs, measured with Stopwatch (CPU, this process).
        double recordTotal, recordMax, renderTotal, renderMax;
        int recordTicks, renderFrames, replayRenders;
        long renderStartTicks;

        sealed class Ghost
        {
            public Traveller Body;
            public SkinnedMeshRenderer Skin;
            public int Hint;
        }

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
            if (scene != "NetTest" && scene != "Homestead" && !GameObject.Find(TvAnchors.Root)) return;
            new GameObject("TvReplayRig").AddComponent<TvReplayRig>();
        }

        void Awake()
        {
            Instance = this;
            var shared = Resources.Load<Material>("TvScreen");
            if (!shared) Debug.LogWarning("TV material TvScreen missing from Resources");
            screenMaterial = shared ? new Material(shared) : new Material(Shader.Find("TvReplay/Screen"));
        }

        void OnEnable()
        {
            handler = OnTvReplay;
            PrologueDirector.HandleOnClient(Cue.TvReplay, handler);
            RenderPipelineManager.beginCameraRendering += BeginCamera;
            RenderPipelineManager.endCameraRendering += EndCamera;
        }

        void OnDisable()
        {
            PrologueDirector.Unhandle(Cue.TvReplay, handler);
            RenderPipelineManager.beginCameraRendering -= BeginCamera;
            RenderPipelineManager.endCameraRendering -= EndCamera;
            RestoreHidden();
        }

        void OnDestroy()
        {
            if (Instance == this) Instance = null;
            ClearGhosts();
            if (target) target.Release();
            Destroy(target);
            Destroy(screenMaterial);
        }

        void Start() => EnsureScreen();

        bool EnsureScreen()
        {
            if (screen) return true;
            if (!TvAnchors.TryGet(TvAnchors.Screen, out screenPose)) return false;
            Vector3 forward = screenPose.rotation * Vector3.forward;
            if (!TvAnchors.TryGet(TvAnchors.Camera, out cameraPose))
            {
                // No security camera anchor: film the room from above the TV.
                Vector3 at = screenPose.position + forward * .3f + Vector3.up * 1.4f;
                cameraPose = new Pose(at, Quaternion.LookRotation(forward * 4 - Vector3.up * 1.6f));
                Debug.LogWarning("TV no Anchor_LivingCam; the TV camera sits above the screen");
            }
            // A Quad faces its -Z: turn it round so the picture looks out of the screen into the room.
            var quad = GameObject.CreatePrimitive(PrimitiveType.Quad);
            Destroy(quad.GetComponent<Collider>());
            quad.name = "TvScreen";
            quad.transform.SetParent(transform, false);
            quad.transform.SetPositionAndRotation(screenPose.position + forward * .003f, screenPose.rotation * Quaternion.Euler(0, 180, 0));
            quad.transform.localScale = new Vector3(TvAnchors.ScreenWidth, TvAnchors.ScreenHeight, 1);
            screen = quad.GetComponent<Renderer>();
            screen.sharedMaterial = screenMaterial;
            screen.shadowCastingMode = ShadowCastingMode.Off;
            if (TvAnchors.IsStandIn)
            {
                // NetTest has no TV: a dark box behind the screen, without a collider.
                var box = GameObject.CreatePrimitive(PrimitiveType.Cube);
                Destroy(box.GetComponent<Collider>());
                box.name = "TvBody (NetTest stand-in)";
                box.transform.SetParent(transform, false);
                box.transform.SetPositionAndRotation(screenPose.position - forward * .07f, screenPose.rotation);
                box.transform.localScale = new Vector3(TvAnchors.ScreenWidth + .1f, TvAnchors.ScreenHeight + .1f, .13f);
                box.GetComponent<Renderer>().sharedMaterial = screenMaterial;
            }
            SetScreen(Mode.Off);
            Debug.Log($"TV screen at {Fmt(screenPose.position)}, camera at {Fmt(cameraPose.position)}");
            return true;
        }

        void SetScreen(Mode s)
        {
            state = s;
            screenMaterial.SetFloat(ModeId, (int)s);
        }

        // ---------- recording ----------

        void Update()
        {
            float now = Time.unscaledTime;
            if (now >= nextSample)
            {
                nextSample = now - nextSample > 1 ? now + 1f / ReplayBuffer.Rate : nextSample + 1f / ReplayBuffer.Rate;
                Record(now);
            }
            Play(now);
            UpdateCamera(now);
        }

        void Record(float now)
        {
            if (PlayerNet.All.Count == 0) return;
            // Without a screen there is no camera pose to count against yet; frames are still recorded.
            bool counting = EnsureScreen();
            watch.Restart();
            using (RecordMarker.Auto())
            {
                if (counting) GeometryUtility.CalculateFrustumPlanes(CameraMatrix(cameraPose), planes);
                int n = 0, inView = 0;
                foreach (var p in PlayerNet.All)
                {
                    if (!p || n == scratch.Length) continue;
                    int id = p.GetInstanceID();
                    Vector3 position = p.transform.position;
                    float speed = 0;
                    if (previous.TryGetValue(id, out var last) && now > last.time)
                        speed = new Vector2(position.x - last.position.x, position.z - last.position.z).magnitude / (now - last.time);
                    previous[id] = (position, now);
                    scratch[n++] = new Sample
                    {
                        Id = id, Position = position, Yaw = p.transform.eulerAngles.y, Pitch = p.Pitch,
                        Speed = Mathf.Min(speed, 12), Crouched = p.Crouched,
                    };
                    if (counting && InSecurityView(p)) inView++;
                }
                buffer.Write(now, new ReadOnlySpan<Sample>(scratch, 0, n), inView);
            }
            watch.Stop();
            double ms = watch.Elapsed.TotalMilliseconds;
            recordTotal += ms;
            recordMax = Math.Max(recordMax, ms);
            recordTicks++;
        }

        static Matrix4x4 CameraMatrix(Pose pose) =>
            Matrix4x4.Perspective(CamFov, CamAspect, CamNear, CamFar) *
            Matrix4x4.Scale(new Vector3(1, 1, -1)) * Matrix4x4.TRS(pose.position, pose.rotation, Vector3.one).inverse;

        // In the security camera's frustum and not hidden behind geometry (head or chest visible).
        bool InSecurityView(PlayerNet p)
        {
            Vector3 feet = p.transform.position;
            if (!GeometryUtility.TestPlanesAABB(planes, new Bounds(feet + Vector3.up * .9f, new Vector3(.7f, 1.8f, .7f)))) return false;
            foreach (float h in SightHeights)
            {
                if (!Physics.Linecast(cameraPose.position, feet + Vector3.up * h, out var hit, SightMask, QueryTriggerInteraction.Ignore))
                    return true;
                if (hit.collider.GetComponentInParent<PlayerNet>() == p) return true;
            }
            return false;
        }

        // ---------- the cue ----------

        void OnTvReplay(CueArgs args)
        {
            string who = args.Target ? args.Target.DisplayName : "?";
            if (!EnsureScreen())
            {
                Debug.Log("TV TvReplay: no Anchor_TvScreen in this scene");
                return;
            }
            float length = Random.Range(MinLength, MaxLength);
            if (!buffer.PickSegment(Lookback, length, out int first, out int last, out float mean))
            {
                Debug.Log("TV TvReplay: nothing recorded yet");
                return;
            }
            ClearGhosts();
            clip = new ReplayBuffer(last - first + 2);
            for (int i = first; i <= last; i++) clip.Write(buffer.Time(i), buffer.Players(i), buffer.InView(i));
            for (int i = 0; i < clip.Count; i++)
                foreach (var s in clip.Players(i))
                    if (!ghosts.ContainsKey(s.Id)) ghosts[s.Id] = MakeGhost();
            float now = Time.unscaledTime;
            float duration = clip.Time(clip.Count - 1) - clip.Time(0);
            playStart = now + SnowBefore;
            playEnd = playStart + duration;
            offAt = playEnd + SnowAfter;
            audience = who;
            replayRenders = 0;
            SetScreen(Mode.Snow);
            EnsureCamera();
            float ago = buffer.Time(buffer.Count - 1) - clip.Time(0);
            Debug.Log(Inv($"TV replay for {who}: {duration:0.0} s from {ago:0.0} s ago, {ghosts.Count} ghost(s), ") +
                      Inv($"{mean:0.00} player(s) in the camera's view on average"));
        }

        Ghost MakeGhost()
        {
            var body = new GameObject("TvGhost").AddComponent<Traveller>();
            body.transform.SetParent(transform, false);
            body.gameObject.layer = GhostLayer;
            var skin = body.GetComponent<SkinnedMeshRenderer>();
            skin.forceRenderingOff = true;
            skin.shadowCastingMode = ShadowCastingMode.Off;
            body.gameObject.SetActive(false);
            return new Ghost {Body = body, Skin = skin};
        }

        void ClearGhosts()
        {
            foreach (var g in ghosts.Values)
                if (g.Body) Destroy(g.Body.gameObject);
            ghosts.Clear();
        }

        void Play(float now)
        {
            if (state == Mode.Off) return;
            if (now >= offAt)
            {
                SetScreen(Mode.Off);
                ClearGhosts();
                clip = null;
                LogStats();
                return;
            }
            if (now >= playEnd) {if (state != Mode.Snow) SetScreen(Mode.Snow); return;}
            if (now < playStart || clip == null) return;
            if (state != Mode.Replay) SetScreen(Mode.Replay);
            float tape = clip.Time(0) + (now - playStart);
            foreach (var (id, g) in ghosts)
            {
                bool present = clip.PoseAt(id, tape, ref g.Hint, out var s);
                if (g.Body.gameObject.activeSelf != present) g.Body.gameObject.SetActive(present);
                if (!present) continue;
                g.Body.transform.SetPositionAndRotation(s.Position, Quaternion.Euler(0, s.Yaw, 0));
                g.Body.Pose(false, true, s.Speed, s.Crouched, s.Pitch, 0);
                // Pose() turns shadows back on for "visible" bodies; ghosts cast none.
                g.Skin.shadowCastingMode = ShadowCastingMode.Off;
            }
        }

        // ---------- TV camera ----------

        void EnsureCamera()
        {
            if (tvCamera || SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null) return;
            target = new RenderTexture(Width, Height, 16, RenderTextureFormat.ARGB32) {name = "TvReplay", filterMode = FilterMode.Bilinear};
            target.Create();
            var go = new GameObject("TvReplayCamera");
            go.transform.SetParent(transform, false);
            go.transform.SetPositionAndRotation(cameraPose.position, cameraPose.rotation);
            tvCamera = go.AddComponent<Camera>();
            tvCamera.fieldOfView = CamFov;
            tvCamera.nearClipPlane = CamNear;
            tvCamera.farClipPlane = CamFar;
            tvCamera.targetTexture = target;
            tvCamera.allowHDR = false;
            tvCamera.allowMSAA = false;
            tvCamera.depth = -10;
            tvCamera.cullingMask = ~0;
            var data = tvCamera.GetUniversalAdditionalCameraData();
            data.renderPostProcessing = false;
            data.renderShadows = true;
            tvCamera.enabled = false;
            screenMaterial.SetTexture(ReplayTexId, target);
        }

        // One render per tick at RenderFps, only while the tape is playing and the screen is in the local player's sight.
        void UpdateCamera(float now)
        {
            if (!tvCamera) return;
            var local = PlayerNet.Local;
            if (local && local.View) local.View.cullingMask &= ~(1 << GhostLayer);
            bool due = state == Mode.Replay && now >= nextRender && ScreenVisible();
            if (due) nextRender = Mathf.Max(nextRender + 1 / RenderFps, now);
            tvCamera.enabled = due;
        }

        bool ScreenVisible()
        {
            var local = PlayerNet.Local;
            if (!local || !local.View) return false;
            var view = local.View;
            Vector3 forward = screenPose.rotation * Vector3.forward;
            Vector3 eye = view.transform.position;
            if (Vector3.Dot(eye - screenPose.position, forward) <= 0) return false;
            GeometryUtility.CalculateFrustumPlanes(view, planes);
            var size = screenPose.rotation * new Vector3(TvAnchors.ScreenWidth, TvAnchors.ScreenHeight, .02f);
            var bounds = new Bounds(screenPose.position, new Vector3(Mathf.Abs(size.x), Mathf.Abs(size.y), Mathf.Abs(size.z)) + Vector3.one * .02f);
            if (!GeometryUtility.TestPlanesAABB(planes, bounds)) return false;
            return !Physics.Linecast(eye, screenPose.position + forward * .03f, SightMask, QueryTriggerInteraction.Ignore);
        }

        // The TV camera sees the ghosts and not the live players; every other camera sees no ghosts.
        void BeginCamera(ScriptableRenderContext context, Camera cam)
        {
            if (cam != tvCamera || !tvCamera) return;
            renderStartTicks = Stopwatch.GetTimestamp();
            foreach (var g in ghosts.Values) if (g.Skin) g.Skin.forceRenderingOff = false;
            foreach (var p in PlayerNet.All)
            {
                if (!p) continue;
                p.GetComponentsInChildren(false, found);
                foreach (var r in found)
                    if (!r.forceRenderingOff) {r.forceRenderingOff = true; hidden.Add(r);}
            }
        }

        void EndCamera(ScriptableRenderContext context, Camera cam)
        {
            if (cam != tvCamera || !tvCamera) return;
            foreach (var g in ghosts.Values) if (g.Skin) g.Skin.forceRenderingOff = true;
            RestoreHidden();
            double ms = (Stopwatch.GetTimestamp() - renderStartTicks) * 1000.0 / Stopwatch.Frequency;
            renderTotal += ms;
            renderMax = Math.Max(renderMax, ms);
            renderFrames++;
            replayRenders++;
        }

        void RestoreHidden()
        {
            foreach (var r in hidden) if (r) r.forceRenderingOff = false;
            hidden.Clear();
        }

        void LogStats()
        {
            double record = recordTicks > 0 ? recordTotal / recordTicks : 0;
            double render = renderFrames > 0 ? renderTotal / renderFrames : 0;
            Debug.Log(Inv($"TV replay for {audience} ended: {replayRenders} TV frame(s) rendered. Costs so far (CPU, Stopwatch): ") +
                      Inv($"record {record:0.000} ms avg / {recordMax:0.000} ms max per tick over {recordTicks} ticks ") +
                      Inv($"({record * ReplayBuffer.Rate:0.000} ms per second of play); ") +
                      Inv($"TV camera {render:0.000} ms avg / {renderMax:0.000} ms max per TV frame over {renderFrames} frames ") +
                      Inv($"({render * RenderFps:0.000} ms per second while rendering)"));
        }

        static string Inv(FormattableString s) => FormattableString.Invariant(s);
        static string Fmt(Vector3 v) => Inv($"({v.x:0.0}, {v.y:0.0}, {v.z:0.0})");
    }
}
