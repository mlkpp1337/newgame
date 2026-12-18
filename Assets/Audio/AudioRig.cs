using System;
using System.Collections;
using System.Collections.Generic;
using Net;
using Prologue;
using UnityEngine;
using UnityEngine.SceneManagement;
using Random = UnityEngine.Random;

namespace GameAudio
{
    // Client-side sound layer of the prologue and the evening location. Created at runtime in NetTest, Homestead
    // or any scene with an "Anchors" root; local only (no NetworkObject), so every client hears its own copy.
    // - beds: wind and crickets (forest), fireplace, generator (follows PowerGrid), distant road, living-room radio;
    //   outdoor beds are quieter and duller while the listener has a roof above it;
    // - cues: one-shots at CueArgs.At (or a sensible anchor), MusicSlow bends the radio for its target only.
    public sealed class AudioRig : MonoBehaviour
    {
        public static AudioRig Instance {get; private set;}

        const float WindVolume = .28f, CricketVolume = .32f, FireVolume = .6f, GeneratorVolume = .75f, RoadVolume = .35f, RadioVolume = .55f;
        const float IndoorDuck = .3f, IndoorCutoff = 1400, OpenCutoff = 22000;
        const float SlowPitch = .7f, SlowRamp = 3, SlowHold = 20;

        sealed class Bed
        {
            public AudioSource Source;
            public AudioLowPassFilter Filter;
            public float Volume;
            public bool Outdoor, Music;
        }

        readonly List<Bed> beds = new();
        readonly List<(Cue cue, Action<CueArgs> handler)> handlers = new();
        readonly RaycastHit[] roofHits = new RaycastHit[8];
        Bed generator, radio;
        List<Vector3> forests = new();
        bool bedsUp, radioKilled;
        float indoor, nextRoofCheck, roofTarget, nextCall;
        float generatorLevel, generatorHoldUntil;
        float radioLevel = 1, radioSlow = 1;
        Coroutine slowRoutine;

        // ---------- bootstrap ----------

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
            if (scene != "NetTest" && scene != "Homestead" && !GameObject.Find(AudioAnchors.Root)) return;
            new GameObject("AudioRig").AddComponent<AudioRig>();
        }

        void Awake() => Instance = this;

        void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }

        void OnEnable()
        {
            Handle(Cue.StrangerKnock, a => Play(a, Synth.Knock(), AudioAnchors.Porch, 2, 30, 1));
            Handle(Cue.StrangerHonk, a => Play(a, Synth.Honk(true), AudioAnchors.Road, 6, 120, .9f));
            Handle(Cue.CarHorn, a => Play(a, Synth.Honk(false), AudioAnchors.Road, 6, 120, .9f));
            Handle(Cue.PhoneRing, a => Play(a, Synth.PhoneRing(), AudioAnchors.Music, 1.5f, 30, .8f));
            Handle(Cue.HeadlightsFlash, a => Play(a, Synth.RelayClick(), AudioAnchors.Road, 1, 25, .7f));
            Handle(Cue.DoorsBurst, a => Play(a, Synth.DoorsBurst(), AudioAnchors.Porch, 4, 60, 1));
            Handle(Cue.PowerOut, OnPowerOutCue);
            Handle(Cue.PowerReturnsAlone, OnPowerReturnsAlone);
            Handle(Cue.CreatureRoar, a => Play(a, Synth.CreatureRoar(), AudioAnchors.Forest(1), 25, 400, 1));
            Handle(Cue.GpsFail, a => Play2D(a.Cue, Synth.GpsFail(), .6f));
            Handle(Cue.RadioMessage, a => Play2D(a.Cue, Synth.RadioMessage(), .8f));
            Handle(Cue.StrangerArrive, OnCarArrives);
            Handle(Cue.SecondVisitArrive, OnCarArrives);
            Handle(Cue.MusicSlow, OnMusicSlow);
            PowerGrid.Changed += OnPowerChanged;
            PlayerNet.LocalChanged += OnLocalChanged;
            if (PlayerNet.Local) OnLocalChanged(PlayerNet.Local);
        }

        void OnDisable()
        {
            foreach (var (cue, handler) in handlers) PrologueDirector.Unhandle(cue, handler);
            handlers.Clear();
            PowerGrid.Changed -= OnPowerChanged;
            PlayerNet.LocalChanged -= OnLocalChanged;
        }

        void Handle(Cue cue, Action<CueArgs> handler)
        {
            PrologueDirector.HandleOnClient(cue, handler);
            handlers.Add((cue, handler));
        }

        // Beds play only while this client has a listener (its own player); a dedicated server stays silent.
        void OnLocalChanged(PlayerNet local)
        {
            if (local && !bedsUp) BuildBeds();
            foreach (var bed in beds)
            {
                if (!bed.Source) continue;
                if (local) Resume(bed);
                else bed.Source.Pause();
            }
        }

        // ---------- beds ----------

        void BuildBeds()
        {
            bedsUp = true;
            forests = AudioAnchors.Forests();
            AddBed("Wind", Synth.Wind(), null, 0, 0, WindVolume, outdoor: true);
            foreach (var p in forests)
            {
                var bed = AddBed("Crickets", Synth.Crickets(), p, 4, 40, CricketVolume, outdoor: true);
                bed.Source.pitch = Random.Range(.92f, 1.08f);
            }
            if (AudioAnchors.TryGet(AudioAnchors.Fireplace, out var fire)) AddBed("Fireplace", Synth.Fire(), fire, 1, 12, FireVolume);
            if (AudioAnchors.TryGet(AudioAnchors.Road, out var road)) AddBed("Road", Synth.Road(), road, 6, 70, RoadVolume, outdoor: true);

            Vector3? gen = AudioAnchors.TryGet(AudioAnchors.Generator, out var g) ? g : null;
            if (!gen.HasValue)
            {
                var machine = FindAnyObjectByType<NetGenerator>();
                if (machine) gen = machine.transform.position + Vector3.up * .5f;
            }
            if (gen.HasValue)
            {
                generator = AddBed("Generator", Synth.Generator(), gen.Value, 2, 40, GeneratorVolume, outdoor: true);
                generatorLevel = PowerGrid.Powered ? 1 : 0;
            }
            if (AudioAnchors.TryGet(AudioAnchors.Music, out var music))
            {
                radio = AddBed("Radio", Synth.RadioTune(), music, 1, 15, RadioVolume, music: true);
                radioLevel = PowerGrid.Powered ? 1 : 0;
            }
            nextCall = Time.time + Random.Range(8f, 20f);
            Debug.Log($"AUDIO beds up in {SceneManager.GetActiveScene().name}: {beds.Count} loops, {forests.Count} forest points, "
                      + $"generator {(generator != null ? "yes" : "no")}, radio {(radio != null ? "yes" : "no")}");
        }

        Bed AddBed(string label, AudioClip clip, Vector3? at, float min, float max, float volume, bool outdoor = false, bool music = false)
        {
            var go = new GameObject("Bed " + label);
            go.transform.SetParent(transform, false);
            if (at.HasValue) go.transform.position = at.Value;
            var source = go.AddComponent<AudioSource>();
            Configure(source, clip, at.HasValue, min, max, true);
            var bed = new Bed {Source = source, Volume = volume, Outdoor = outdoor, Music = music};
            if (outdoor) bed.Filter = go.AddComponent<AudioLowPassFilter>();
            beds.Add(bed);
            ApplyVolume(bed, 1);
            source.Play();
            // Start each loop somewhere else so copies of one clip do not play in unison.
            source.timeSamples = Random.Range(0, clip.samples);
            return bed;
        }

        void Resume(Bed bed)
        {
            if (bed == generator && generatorLevel <= 0) return;
            if (bed == radio && radioLevel <= 0) return;
            if (!bed.Source.isPlaying) bed.Source.Play();
        }

        static void Configure(AudioSource source, AudioClip clip, bool spatial, float min, float max, bool loop)
        {
            source.clip = clip;
            source.loop = loop;
            source.playOnAwake = false;
            source.spatialBlend = spatial ? 1 : 0;
            source.rolloffMode = AudioRolloffMode.Logarithmic;
            source.minDistance = Mathf.Max(.1f, min);
            source.maxDistance = Mathf.Max(source.minDistance + 1, max);
            source.dopplerLevel = 0;
            source.spread = spatial ? 30 : 0;
        }

        void Update()
        {
            AudioListener.volume = AudioSettingsStore.Master;
            if (!bedsUp || !PlayerNet.Local) return;
            float dt = Time.deltaTime;

            if (Time.time >= nextRoofCheck)
            {
                nextRoofCheck = Time.time + .25f;
                roofTarget = RoofAbove(ListenerPosition()) ? 1 : 0;
            }
            indoor = Mathf.MoveTowards(indoor, roofTarget, dt / .6f);

            UpdateGenerator(dt);
            UpdateRadio(dt);
            foreach (var bed in beds)
            {
                if (bed == generator || bed == radio || !bed.Source) continue;
                ApplyVolume(bed, 1);
            }

            if (forests.Count > 0 && Time.time >= nextCall)
            {
                nextCall = Time.time + Random.Range(18f, 50f);
                var clip = Random.value < .65f ? Synth.Owl() : Synth.NightBird();
                OneShot(clip, forests[Random.Range(0, forests.Count)] + Vector3.up * 4, 6, 90, .6f, "forest call");
            }
        }

        void ApplyVolume(Bed bed, float level)
        {
            float category = bed.Music ? AudioSettingsStore.Music : AudioSettingsStore.Sfx;
            float duck = bed.Outdoor ? Mathf.Lerp(1, IndoorDuck, indoor) : 1;
            bed.Source.volume = bed.Volume * category * duck * level;
            if (bed.Filter) bed.Filter.cutoffFrequency = Mathf.Lerp(OpenCutoff, IndoorCutoff, indoor * indoor);
        }

        // Runs while the house has power: spins up over 2.5 s, winds down over 1.8 s.
        void UpdateGenerator(float dt)
        {
            if (generator == null || !generator.Source) return;
            float target = PowerGrid.Powered && Time.time >= generatorHoldUntil ? 1 : 0;
            generatorLevel = Mathf.MoveTowards(generatorLevel, target, dt / (target > generatorLevel ? 2.5f : 1.8f));
            var s = generator.Source;
            if (generatorLevel <= 0)
            {
                if (s.isPlaying) s.Pause();
                return;
            }
            if (!s.isPlaying) s.Play();
            s.pitch = Mathf.Lerp(.35f, 1, generatorLevel);
            ApplyVolume(generator, Mathf.SmoothStep(0, 1, generatorLevel));
        }

        // Plays while powered; dies with a quick pitch drop and comes back with a fade. MusicSlow bends it on top.
        void UpdateRadio(float dt)
        {
            if (radio == null || !radio.Source) return;
            bool on = PowerGrid.Powered && !radioKilled;
            float before = radioLevel;
            radioLevel = Mathf.MoveTowards(radioLevel, on ? 1 : 0, dt / (on ? 1.5f : .4f));
            var s = radio.Source;
            if (radioLevel <= 0)
            {
                if (s.isPlaying) s.Pause();
                return;
            }
            if (!s.isPlaying) s.Play();
            float dying = !on || radioLevel < before ? Mathf.Lerp(.25f, 1, radioLevel) : 1;
            s.pitch = radioSlow * dying;
            ApplyVolume(radio, radioLevel);
        }

        void OnPowerChanged()
        {
            if (PowerGrid.Powered) radioKilled = false;
        }

        // ---------- cues ----------

        void OnPowerOutCue(CueArgs args)
        {
            radioKilled = true;
            Play(args, Synth.PowerOff(), AudioAnchors.Porch, 2, 35, .9f);
        }

        void OnPowerReturnsAlone(CueArgs args)
        {
            // The start-up clip covers the first seconds; the running loop takes over once it has caught.
            generatorHoldUntil = Time.time + 2.6f;
            Play(args, Synth.GeneratorStart(), AudioAnchors.Generator, 2, 60, 1);
        }

        void OnMusicSlow(CueArgs args)
        {
            Log(args.Cue, null, args.Target ? "for " + args.Target.DisplayName : "");
            if (slowRoutine != null) StopCoroutine(slowRoutine);
            slowRoutine = StartCoroutine(SlowMusic());
        }

        IEnumerator SlowMusic()
        {
            for (float t = 0; t < SlowRamp; t += Time.deltaTime)
            {
                radioSlow = Mathf.Lerp(1, SlowPitch, Mathf.SmoothStep(0, 1, t / SlowRamp));
                yield return null;
            }
            radioSlow = SlowPitch;
            yield return new WaitForSeconds(SlowHold);
            for (float t = 0; t < SlowRamp; t += Time.deltaTime)
            {
                radioSlow = Mathf.Lerp(SlowPitch, 1, Mathf.SmoothStep(0, 1, t / SlowRamp));
                yield return null;
            }
            radioSlow = 1;
            slowRoutine = null;
        }

        // The car is heard driving up along the road and stopping at the cue point.
        void OnCarArrives(CueArgs args)
        {
            var at = Where(args, AudioAnchors.Road);
            if (!at.HasValue) {Play2D(args.Cue, Synth.CarArrive(), .8f); return;}
            Vector3 toListener = ListenerPosition() - at.Value;
            toListener.y = 0;
            Vector3 along = toListener.sqrMagnitude > .01f ? Vector3.Cross(Vector3.up, toListener.normalized) : Vector3.right;
            var source = OneShot(Synth.CarArrive(), at.Value + along * 30, 5, 120, 1, args.Cue.ToString());
            StartCoroutine(Drive(source.transform, at.Value + along * 30, at.Value, 5));
            Log(args.Cue, at, "");
        }

        static IEnumerator Drive(Transform car, Vector3 from, Vector3 to, float seconds)
        {
            for (float t = 0; t < seconds && car; t += Time.deltaTime)
            {
                car.position = Vector3.Lerp(from, to, 1 - (1 - t / seconds) * (1 - t / seconds));
                yield return null;
            }
            if (car) car.position = to;
        }

        void Play(CueArgs args, AudioClip clip, string fallbackAnchor, float min, float max, float volume)
        {
            var at = Where(args, fallbackAnchor);
            if (at.HasValue) OneShot(clip, at.Value, min, max, volume, args.Cue.ToString());
            else Play2D(args.Cue, clip, volume, log: false);
            Log(args.Cue, at, "");
        }

        void Play2D(Cue cue, AudioClip clip, float volume, bool log = true)
        {
            var go = new GameObject("Sfx " + cue);
            go.transform.SetParent(transform, false);
            var source = go.AddComponent<AudioSource>();
            Configure(source, clip, false, 1, 2, false);
            source.volume = volume * AudioSettingsStore.Sfx;
            source.Play();
            Destroy(go, clip.length + .2f);
            if (log) Log(cue, null, "2D");
        }

        // Cue position, else the cue's own anchor, else the anchor nearest to the listener; null means "play 2D".
        Vector3? Where(CueArgs args, string fallbackAnchor)
        {
            if (args.At.HasValue) return args.At.Value + Vector3.up * .8f;
            if (AudioAnchors.TryGet(fallbackAnchor, out var p)) return p;
            if (AudioAnchors.Nearest(ListenerPosition(), out p)) return p;
            return null;
        }

        AudioSource OneShot(AudioClip clip, Vector3 at, float min, float max, float volume, string label)
        {
            var go = new GameObject("Sfx " + label);
            go.transform.SetParent(transform, false);
            go.transform.position = at;
            var source = go.AddComponent<AudioSource>();
            Configure(source, clip, true, min, max, false);
            source.volume = volume * AudioSettingsStore.Sfx;
            source.Play();
            Destroy(go, clip.length + .2f);
            return source;
        }

        static void Log(Cue cue, Vector3? at, string note) =>
            Debug.Log($"AUDIO cue {cue}" + (at.HasValue ? $" at ({at.Value.x:0.0}, {at.Value.y:0.0}, {at.Value.z:0.0})" : "") + (note.Length > 0 ? " " + note : ""));

        // ---------- listener ----------

        static Vector3 ListenerPosition()
        {
            var local = PlayerNet.Local;
            if (local && local.View) return local.View.transform.position;
            var cam = Camera.main;
            return cam ? cam.transform.position : Vector3.zero;
        }

        // Indoors = something solid overhead (a roof), ignoring players and loose props.
        bool RoofAbove(Vector3 from)
        {
            int count = Physics.RaycastNonAlloc(from + Vector3.up * .05f, Vector3.up, roofHits, 30, ~0, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++)
            {
                var c = roofHits[i].collider;
                if (!c) continue;
                if (c.attachedRigidbody && !c.attachedRigidbody.isKinematic) continue;
                if (c.GetComponentInParent<PlayerNet>() || c.GetComponentInParent<Grabbable>()) continue;
                return true;
            }
            return false;
        }
    }
}
