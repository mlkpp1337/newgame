using System.Collections.Generic;
using Net;
using UnityEngine;
using UnityEngine.SceneManagement;
using Random = UnityEngine.Random;

namespace GameAudio
{
    // Footsteps of every player, played by every client from the already synchronised positions (no network traffic).
    // A step is due after ~.7 m on the ground (.45 m crouched, .9 m running); the surface comes from a ray down:
    // on a TerrainCollider the two strongest alphamap layers are mixed, otherwise the material name under the feet is
    // looked up in FootstepSurfaces. Own steps are quieter and not spatial, other players' steps are 3D out to ~25 m.
    public sealed class FootstepRig : MonoBehaviour
    {
        public static FootstepRig Instance {get; private set;}

        const float OwnVolume = .38f, OtherVolume = .85f, MaxDistance = 25, PitchJitter = .06f;
        const float RayUp = .3f, RayDown = .55f, Teleport = 3, MinAirTime = .35f, MixThreshold = .15f;
        // Ray ignores the Ignore Raycast layer and triggers.
        const int GroundMask = ~(1 << 2);

        sealed class Walker
        {
            public PlayerNet Player;
            public AudioSource Source;
            public Vector3 Last;
            public float Distance, Speed, Air;
            public bool Grounded, Started;
            public int LastVariant = -1;
        }

        readonly Dictionary<PlayerNet, Walker> walkers = new();
        readonly List<PlayerNet> gone = new();
        readonly HashSet<string> reported = new();
        static readonly float[] weights = new float[16];
        static readonly string[] layerNames = new string[16];
        AnimationCurve rolloff;
        public int StepsPlayed {get; private set;}

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            SceneManager.sceneLoaded -= OnSceneLoaded;
            SceneManager.sceneLoaded += OnSceneLoaded;
            TryCreate();
        }

        static void OnSceneLoaded(Scene scene, LoadSceneMode mode) => TryCreate();

        // Lives in every scene: wherever there are players, they have feet.
        static void TryCreate()
        {
            if (Instance) return;
            new GameObject("FootstepRig").AddComponent<FootstepRig>();
        }

        void Awake()
        {
            Instance = this;
            // Close to 1/d near the listener, reaching silence at MaxDistance.
            rolloff = new AnimationCurve(new Keyframe(0, 1), new Keyframe(.04f, 1), new Keyframe(.12f, .45f),
                new Keyframe(.3f, .17f), new Keyframe(.6f, .05f), new Keyframe(1, 0));
        }

        void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }

        void Update()
        {
            float dt = Time.deltaTime;
            if (dt <= 0) return;
            foreach (var p in PlayerNet.All)
                if (p && !walkers.ContainsKey(p)) walkers[p] = Add(p);
            gone.Clear();
            foreach (var (p, w) in walkers)
            {
                if (!p || !PlayerNet.All.Contains(p)) {gone.Add(p); continue;}
                Step(w, dt);
            }
            foreach (var p in gone)
            {
                if (walkers.TryGetValue(p, out var w) && w.Source) Destroy(w.Source.gameObject);
                walkers.Remove(p);
            }
        }

        Walker Add(PlayerNet p)
        {
            var go = new GameObject("Steps " + p.name);
            go.transform.SetParent(transform, false);
            var source = go.AddComponent<AudioSource>();
            source.playOnAwake = false;
            source.dopplerLevel = 0;
            source.rolloffMode = AudioRolloffMode.Custom;
            source.maxDistance = MaxDistance;
            source.SetCustomCurve(AudioSourceCurveType.CustomRolloff, rolloff);
            return new Walker {Player = p, Source = source, Last = p.transform.position};
        }

        void Step(Walker w, float dt)
        {
            var p = w.Player;
            Vector3 position = p.transform.position;
            Vector3 delta = position - w.Last;
            w.Last = position;
            float planar = new Vector2(delta.x, delta.z).magnitude;
            if (planar > Teleport) {w.Distance = 0; return;}
            w.Speed = Mathf.Lerp(w.Speed, planar / dt, 1 - Mathf.Exp(-10 * dt));

            bool own = p == PlayerNet.Local;
            w.Source.transform.position = position;
            w.Source.spatialBlend = own ? 0 : 1;

            bool grounded = Physics.Raycast(position + Vector3.up * RayUp, Vector3.down, out var hit, RayUp + RayDown,
                GroundMask, QueryTriggerInteraction.Ignore);
            if (!grounded)
            {
                w.Air += dt;
                w.Grounded = false;
                return;
            }
            bool landed = !w.Grounded && w.Air >= MinAirTime;
            w.Grounded = true;
            w.Air = 0;
            if (landed) {Play(w, hit, 1.2f); w.Distance = 0; return;}

            // Standing still (or the jitter of a remote player's interpolation): no steps, and the next walk starts fresh.
            if (w.Speed < .3f) {w.Started = false; w.Distance = 0; return;}
            w.Distance += planar;
            float stride = FootstepSurfaces.Stride(p.Crouched, w.Speed);
            // First step as soon as the player sets off, then one per stride.
            if (!w.Started && w.Distance > .08f) {w.Started = true; w.Distance = stride;}
            if (w.Distance < stride) return;
            w.Distance -= stride;
            float loudness = p.Crouched ? .55f : w.Speed >= FootstepSurfaces.RunSpeed ? 1.25f : 1;
            Play(w, hit, loudness);
        }

        void Play(Walker w, RaycastHit hit, float loudness)
        {
            bool own = w.Player == PlayerNet.Local;
            Probe(hit, out var first, out var second, out float share);
            AudioListener.volume = AudioSettingsStore.Master;
            w.Source.volume = (own ? OwnVolume : OtherVolume) * AudioSettingsStore.Sfx;
            w.Source.pitch = 1 + Random.Range(-PitchJitter, PitchJitter);
            // A random variant, never the same one twice in a row.
            int variant = w.LastVariant < 0 ? Random.Range(0, Synth.FootstepVariants) : Random.Range(0, Synth.FootstepVariants - 1);
            if (w.LastVariant >= 0 && variant >= w.LastVariant) variant++;
            w.LastVariant = variant;
            w.Source.PlayOneShot(Synth.Footstep(first, w.LastVariant), Mathf.Min(1, loudness * share));
            if (second != first && share < 1 - MixThreshold)
                w.Source.PlayOneShot(Synth.Footstep(second, (w.LastVariant + 1) % Synth.FootstepVariants), Mathf.Min(1, loudness * (1 - share)));
            StepsPlayed++;
            string key = (own ? "own" : "other") + first;
            if (reported.Add(key))
                Debug.Log($"STEPS first {(own ? "own" : "other player's")} step on {first}" +
                          (second != first && share < 1 - MixThreshold ? $" + {second} ({1 - share:0.00})" : "") +
                          $" ({Describe(hit)})");
        }

        // Surface(s) under a ray hit: terrain → two strongest layers, anything else → material name.
        public static void Probe(RaycastHit hit, out Surface first, out Surface second, out float firstShare)
        {
            first = second = FootstepSurfaces.Unknown;
            firstShare = 1;
            if (TerrainAlphamap.IsTerrain(hit.collider))
            {
                int layers = TerrainAlphamap.Sample(hit.collider, hit.point, weights, layerNames);
                if (layers == 0) return;
                FootstepSurfaces.TopTwo(new System.ReadOnlySpan<float>(weights, 0, layers), out int a, out int b, out firstShare);
                first = FootstepSurfaces.FromTerrainLayer(a, layerNames[a]);
                second = b < 0 ? first : FootstepSurfaces.FromTerrainLayer(b, layerNames[b]);
                return;
            }
            first = second = FootstepSurfaces.FromName(MaterialName(hit));
        }

        static string MaterialName(RaycastHit hit)
        {
            var renderer = hit.collider.GetComponent<Renderer>();
            if (!renderer) renderer = hit.collider.GetComponentInParent<Renderer>();
            if (!renderer) return hit.collider.name;
            var materials = renderer.sharedMaterials;
            if (materials.Length == 0) return hit.collider.name;
            int index = 0;
            // Several materials on one mesh: pick the sub-mesh the ray hit.
            if (materials.Length > 1 && hit.collider is MeshCollider mc && mc.sharedMesh && mc.sharedMesh.isReadable && hit.triangleIndex >= 0)
            {
                var mesh = mc.sharedMesh;
                int triangle = hit.triangleIndex * 3;
                for (int s = 0; s < mesh.subMeshCount; s++)
                {
                    var sub = mesh.GetSubMesh(s);
                    if (triangle >= sub.indexStart && triangle < sub.indexStart + sub.indexCount) {index = Mathf.Min(s, materials.Length - 1); break;}
                }
            }
            var m = materials[index];
            return m ? m.name.Replace(" (Instance)", "") : hit.collider.name;
        }

        static string Describe(RaycastHit hit) =>
            TerrainAlphamap.IsTerrain(hit.collider) ? "terrain " + hit.collider.name : $"{MaterialName(hit)} on {hit.collider.name}";
    }
}
