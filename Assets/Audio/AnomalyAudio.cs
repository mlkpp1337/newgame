using System;
using System.Collections;
using Net;
using UnityEngine;
using UnityEngine.SceneManagement;
using Random = UnityEngine.Random;

namespace GameAudio
{
    // Sound of the anomaly on top of the atmosphere system (read through AtmosphereLink, nothing in Assets/Game changes).
    // Local to each client, like AudioRig. As the anomaly grows:
    // - a low beating drone (two close sines) rises with its weight;
    // - the forest goes quiet (AudioRig's forest beds and calls down to ~30 %), radio and TV pick up interference
    //   (both through AnomalyMix.Levels, which AudioRig reads);
    // - now and then a "wrong" sound 10–20 m behind the camera: footsteps, a knock, a whisper.
    // Time of day without anomaly: night has less wind and more crickets, day has birds.
    public sealed class AnomalyAudio : MonoBehaviour
    {
        public static AnomalyAudio Instance {get; private set;}

        const float Smoothing = 1.5f, MinBehind = 10, MaxBehind = 20, MaxAngle = 35;
        const int GroundMask = ~(1 << 2);

        enum Wrong {Steps, Knock, Whisper}

        AudioSource drone;
        AnomalyMix.Mix shown;
        float nextWrong = float.PositiveInfinity, scheduledMean = float.PositiveInfinity;
        bool first = true;
        public int WrongPlayed {get; private set;}

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            SceneManager.sceneLoaded -= OnSceneLoaded;
            SceneManager.sceneLoaded += OnSceneLoaded;
            TryCreate();
        }

        static void OnSceneLoaded(Scene scene, LoadSceneMode mode) => TryCreate();

        // Same scenes as AudioRig: the prologue test ground and the game location.
        static void TryCreate()
        {
            if (Instance) return;
            string scene = SceneManager.GetActiveScene().name;
            if (scene != "NetTest" && scene != "Homestead" && !GameObject.Find(AudioAnchors.Root)) return;
            new GameObject("AnomalyAudio").AddComponent<AnomalyAudio>();
        }

        void Awake()
        {
            Instance = this;
            var go = new GameObject("Drone");
            go.transform.SetParent(transform, false);
            drone = go.AddComponent<AudioSource>();
            drone.clip = Synth.AnomalyDrone();
            drone.loop = true;
            drone.playOnAwake = false;
            drone.spatialBlend = 0;
            drone.volume = 0;
            shown = AnomalyMix.For(0, AtmosState.Dusk);
            AtmosphereLink.Changed += OnAtmosphereChanged;
        }

        void OnDestroy()
        {
            AtmosphereLink.Changed -= OnAtmosphereChanged;
            if (Instance == this) Instance = null;
            AnomalyMix.Publish(AnomalyMix.For(0, AtmosState.Dusk));
        }

        static void OnAtmosphereChanged(string what) => Debug.Log("ANOMALY " + what);

        void Update()
        {
            AtmosphereLink.Poll();
            var target = AnomalyMix.For(AtmosphereLink.Anomaly, AtmosphereLink.State);
            float k = first ? 1 : 1 - Mathf.Exp(-Time.deltaTime * 3 / Smoothing);
            first = false;
            shown.Drone = Mathf.Lerp(shown.Drone, target.Drone, k);
            shown.Forest = Mathf.Lerp(shown.Forest, target.Forest, k);
            shown.Wind = Mathf.Lerp(shown.Wind, target.Wind, k);
            shown.Crickets = Mathf.Lerp(shown.Crickets, target.Crickets, k);
            shown.Birds = Mathf.Lerp(shown.Birds, target.Birds, k);
            shown.Calls = Mathf.Lerp(shown.Calls, target.Calls, k);
            shown.Interference = Mathf.Lerp(shown.Interference, target.Interference, k);
            shown.WrongEvery = target.WrongEvery;
            AnomalyMix.Publish(shown);

            // Only a client with its own player has a listener to play to (a lobby or a dedicated server stays silent).
            bool listening = PlayerNet.Local;
            UpdateDrone(listening);
            if (listening) UpdateWrong();
        }

        void UpdateDrone(bool listening)
        {
            float w = AnomalyMix.Weight(AtmosphereLink.Anomaly);
            drone.volume = shown.Drone * AudioSettingsStore.Sfx;
            // Stronger anomaly: slightly higher, so the beat quickens from ~1.8 to ~2.2 Hz.
            drone.pitch = Mathf.Lerp(.9f, 1.1f, w);
            bool want = listening && shown.Drone > .002f;
            if (want && !drone.isPlaying) drone.Play();
            else if (!want && drone.isPlaying) drone.Pause();
        }

        void UpdateWrong()
        {
            float mean = shown.WrongEvery;
            if (float.IsPositiveInfinity(mean))
            {
                nextWrong = scheduledMean = float.PositiveInfinity;
                return;
            }
            // (Re)schedule when the anomaly starts or speeds up, so a stronger anomaly is heard sooner.
            if (float.IsPositiveInfinity(nextWrong) || mean < scheduledMean * .8f)
            {
                nextWrong = Time.time + Random.Range(.3f, 1f) * mean;
                scheduledMean = mean;
            }
            if (Time.time < nextWrong) return;
            nextWrong = Time.time + Random.Range(.6f, 1.4f) * mean;
            scheduledMean = mean;
            PlayWrong();
        }

        void PlayWrong()
        {
            var view = Listener();
            if (!view) return;
            float angle = Random.Range(-MaxAngle, MaxAngle), distance = Random.Range(MinBehind, MaxBehind);
            var spot = AnomalyMix.Behind(view.position, view.forward, angle, distance);
            float ground = GroundAt(spot, view.position.y);
            float roll = Random.value;
            var kind = roll < .4f ? Wrong.Steps : roll < .65f ? Wrong.Knock : Wrong.Whisper;
            switch (kind)
            {
                case Wrong.Steps:
                    StartCoroutine(Steps(new Vector3(spot.x, ground + .1f, spot.z), view.position));
                    break;
                case Wrong.Knock:
                    Play(Synth.Knock(), new Vector3(spot.x, ground + 1.2f, spot.z), .8f, Random.Range(.72f, .82f), "knock");
                    break;
                default:
                    Play(Synth.Whisper(Random.Range(0, 3)), new Vector3(spot.x, ground + 1.6f, spot.z), .55f, Random.Range(.92f, 1.04f), "whisper");
                    break;
            }
            WrongPlayed++;
            Debug.Log(FormattableString.Invariant(
                $"ANOMALY wrong {kind} {distance:0.0} m behind ({angle:+0;-0} deg), anomaly {AtmosphereLink.Anomaly:0.00}"));
        }

        // A few slow steps that come a little closer, on whatever is underfoot there.
        IEnumerator Steps(Vector3 from, Vector3 toward)
        {
            // Outdoors (the ground mesh, a terrain, nothing found) it is grass; on floors and decks it is wood.
            var surface = Physics.Raycast(from + Vector3.up * .5f, Vector3.down, out var hit, 1.5f, GroundMask, QueryTriggerInteraction.Ignore)
                          && hit.collider.GetType().Name != "TerrainCollider" && !hit.collider.name.Contains("Ground") ? Surface.Wood : Surface.Grass;
            var dir = toward - from;
            dir.y = 0;
            dir = dir.sqrMagnitude > .01f ? dir.normalized : Vector3.forward;
            int count = Random.Range(4, 7);
            for (int i = 0; i < count; i++)
            {
                Play(Synth.Footstep(surface, Random.Range(0, 4)), from + dir * (.65f * i), .9f, Random.Range(.94f, 1.02f), null);
                yield return new WaitForSeconds(Random.Range(.5f, .62f));
            }
        }

        void Play(AudioClip clip, Vector3 at, float volume, float pitch, string label)
        {
            var go = new GameObject("Wrong " + (label ?? clip.name));
            go.transform.SetParent(transform, false);
            go.transform.position = at;
            var s = go.AddComponent<AudioSource>();
            s.clip = clip;
            s.spatialBlend = 1;
            s.rolloffMode = AudioRolloffMode.Logarithmic;
            s.minDistance = 2.5f;
            s.maxDistance = 45;
            s.dopplerLevel = 0;
            s.pitch = pitch;
            s.volume = volume * AudioSettingsStore.Sfx;
            s.Play();
            Destroy(go, clip.length / Mathf.Max(.1f, pitch) + .2f);
        }

        static Transform Listener()
        {
            var local = PlayerNet.Local;
            if (local && local.View) return local.View.transform;
            var cam = Camera.main;
            return cam ? cam.transform : null;
        }

        // The floor or ground near the listener's own level there (so not a roof or a treetop), else from high above.
        static float GroundAt(Vector3 p, float listenerY)
        {
            if (Physics.Raycast(new Vector3(p.x, listenerY + .3f, p.z), Vector3.down, out var hit, 8, GroundMask, QueryTriggerInteraction.Ignore))
                return hit.point.y;
            if (Physics.Raycast(new Vector3(p.x, listenerY + 60, p.z), Vector3.down, out hit, 120, GroundMask, QueryTriggerInteraction.Ignore))
                return hit.point.y;
            return listenerY - 1.6f;
        }
    }
}
