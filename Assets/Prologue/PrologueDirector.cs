using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using FishNet.Connection;
using FishNet.Object;
using FishNet.Object.Synchronizing;
using Net;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Prologue
{
    // Server-only story driver for 00:00 → 00:20. Each beat has a goal, diegetic nudges and a hard deadline whose
    // fallback is a world event that makes the goal true, so the story never waits on one particular player.
    // Clocks are story seconds (-prologue-speed N runs them N times faster). Clients receive the synced beat and
    // flags, broadcast cues, and private cues meant only for them (asymmetric perception).
    public sealed class PrologueDirector : NetworkBehaviour
    {
        public static PrologueDirector Instance {get; private set;}

        // Server: (from, to, reason, story seconds spent in the old beat).
        public static event Action<BeatId, BeatId, string, float> ServerBeatChanged;
        // Server: every cue as emitted.
        public static event Action<CueArgs> CueEmitted;
        // Client: every cue this client received (private ones only reach their target).
        public static event Action<CueArgs, bool> ClientCueReceived;
        // Client: synced beat changes.
        public static event Action<BeatId> BeatChanged;

        const float LeashDelay = 1.5f, LeashCooldown = 3;

        public PrologueTimings timings = new();
        [Header("Places")]
        public Transform houseCenter;
        public Transform strangerStop, frontDoor, suitcaseDrop, creatureSpawn, rescuePoint;
        public Transform[] returnPoints = Array.Empty<Transform>();
        public PrologueZone house, front, escape;
        [Tooltip("Before the chase, a player this far from houseCenter is walked back by the forest. 0 disables.")]
        public float leashRadius = 60;
        [Tooltip("Escaped also counts beyond this distance from houseCenter. 0 uses only the escape zone.")]
        public float escapeRadius;
        [Header("World")]
        public NetworkObject suitcasePrefab;
        public NetGenerator generator;
        public bool autoStart = true;

        readonly SyncVar<BeatId> beat = new();
        readonly SyncVar<uint> flags = new();
        readonly SyncVar<float> clock = new();

        public BeatId Beat => beat.Value;
        public StoryFlag Flags => (StoryFlag)flags.Value;
        public float Clock => clock.Value;
        public float Speed {get; private set;} = 1;
        public PartyTracker Party {get;} = new();
        public float BeatElapsed => (Time.time - beatStart) * Speed;
        public float IdleStory => Party.IdleFor(Time.time) * Speed;
        public float Hard => current?.Hard ?? float.PositiveInfinity;
        public Grabbable Suitcase {get; private set;}
        public IReadOnlyCollection<Cue> Unhandled => unhandled;
        public bool ShowDebug {get; set;}

        static readonly Dictionary<Cue, List<Action<CueArgs>>> serverHandlers = new(), clientHandlers = new();
        readonly HashSet<Cue> unhandled = new();
        readonly List<string> seen = new();
        readonly Dictionary<PlayerNet, float> outsideSince = new(), leashUntil = new();
        StoryBeat current;
        float beatStart, lastScare = float.NegativeInfinity, nextClock;
        bool running;

        // Systems that perform cues register here: server handlers change the world (NPC, generator, creature),
        // client handlers present them (hallucinations, audio, UI). Either may be missing while a system is unbuilt.
        public static void HandleOnServer(Cue cue, Action<CueArgs> handler) => Add(serverHandlers, cue, handler);
        public static void HandleOnClient(Cue cue, Action<CueArgs> handler) => Add(clientHandlers, cue, handler);

        public static void Unhandle(Cue cue, Action<CueArgs> handler)
        {
            if (serverHandlers.TryGetValue(cue, out var a)) a.Remove(handler);
            if (clientHandlers.TryGetValue(cue, out var b)) b.Remove(handler);
        }

        static void Add(Dictionary<Cue, List<Action<CueArgs>>> map, Cue cue, Action<CueArgs> handler)
        {
            if (!map.TryGetValue(cue, out var list)) map[cue] = list = new List<Action<CueArgs>>();
            list.Add(handler);
        }

        static bool Run(Dictionary<Cue, List<Action<CueArgs>>> map, CueArgs args)
        {
            if (!map.TryGetValue(args.Cue, out var list) || list.Count == 0) return false;
            foreach (var h in list.ToList()) h(args);
            return true;
        }

        void Awake()
        {
            Instance = this;
            ShowDebug = NetSession.Arg("-prologue-debug") != null;
            beat.OnChange += (_, next, asServer) => {if (!asServer) BeatChanged?.Invoke(next);};
        }

        void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }

        public override void OnStartServer()
        {
            base.OnStartServer();
            if (NetSession.Arg("-prologue") == "off") autoStart = false;
            if (float.TryParse(NetSession.Arg("-prologue-speed"), NumberStyles.Float, CultureInfo.InvariantCulture, out var s) && s > 0)
                Speed = Mathf.Min(s, 200);
            Interactable.ServerResolved += OnInteraction;
            PowerGrid.ServerChanged += OnPower;
            if (generator) HandleOnServer(Cue.GeneratorHint, HintGenerator);
            Debug.Log($"DIRECTOR ready autoStart={autoStart} speed={Speed}");
        }

        public override void OnStopServer()
        {
            base.OnStopServer();
            Interactable.ServerResolved -= OnInteraction;
            PowerGrid.ServerChanged -= OnPower;
            Unhandle(Cue.GeneratorHint, HintGenerator);
            running = false;
        }

        void HintGenerator(CueArgs args) => generator.ServerHint(6);

        void OnInteraction(Interactable target, PlayerNet player, bool accepted)
        {
            if (accepted) Party.MarkActive(Time.time);
        }

        void OnPower(bool on)
        {
            if (on && running && Has(StoryFlag.PowerOut)) ServerReport(StoryFlag.PowerOn);
        }

        void Update()
        {
            if (IsServerInitialized) ServerUpdate();
            if (IsClientInitialized) DebugKeys();
        }

        void ServerUpdate()
        {
            var players = Party.Players;
            if (!running)
            {
                string jump = NetSession.Arg("-prologue-jump");
                if (autoStart && beat.Value == BeatId.NotStarted && players.Count > 0)
                {
                    if (!string.IsNullOrEmpty(jump) && Enum.TryParse(jump, true, out BeatId target)) ServerJump(target);
                    else ServerRestart();
                }
                return;
            }
            // Nobody connected: the story clock waits.
            if (players.Count == 0) {beatStart += Time.deltaTime; return;}

            Party.Sample(Time.time);
            if (Suitcase && house && house.Contains(Suitcase.transform.position) && !Has(StoryFlag.SuitcaseInside))
                ServerReport(StoryFlag.SuitcaseInside);
            if (current.Id < BeatId.Chase) Leash(players);

            float t = BeatElapsed;
            current.Tick(t);
            current.RunNudges(t);
            if (Time.time >= nextClock) {nextClock = Time.time + .25f; clock.Value = Mathf.Floor(t);}
            if (current.Id == BeatId.Done) return;
            if (current.Complete) {Advance("goal"); return;}
            if (t < current.Hard) return;
            current.Fallback();
            if (!current.Complete) Debug.LogError($"DIRECTOR {current.Id} fallback did not reach its goal; advancing anyway");
            Advance("deadline");
        }

        // ---------- server API ----------

        public bool Has(StoryFlag flag) => (Flags & flag) == flag;

        public void ServerReport(StoryFlag flag)
        {
            if (!IsServerInitialized || Has(flag)) return;
            flags.Value |= (uint)flag;
            Debug.Log($"DIRECTOR flag {flag}");
        }

        void Clear(StoryFlag flag) => flags.Value &= ~(uint)flag;

        public void ServerRestart()
        {
            if (!IsServerInitialized) return;
            flags.Value = 0;
            DespawnSuitcase();
            NetDoor.ServerResetAll();
            if (PowerGrid.Instance) PowerGrid.Instance.ServerSet(true);
            running = true;
            Begin(BeatId.Arrival, "start");
        }

        // Debug and tests: enter any beat with the world prepared as if the earlier beats had happened.
        public void ServerJump(BeatId target)
        {
            if (!IsServerInitialized || target == BeatId.NotStarted) return;
            Prepare(target);
            running = true;
            Begin(target, "jump");
        }

        // Debug: finish the current beat through its deadline fallback.
        public void ServerSkip()
        {
            if (!IsServerInitialized || !running || current.Id == BeatId.Done) return;
            current.Fallback();
            Advance("skip");
        }

        public void Emit(Cue cue, PlayerNet target = null, Vector3? at = null)
        {
            var args = new CueArgs(cue, current?.Id ?? beat.Value, target, at);
            Debug.Log($"DIRECTOR cue {cue}" + (target ? " → " + target.DisplayName : "") + (at.HasValue ? " at " + Fmt(at.Value) : ""));
            CueEmitted?.Invoke(args);
            bool handled = Run(serverHandlers, args);
            handled |= clientHandlers.TryGetValue(cue, out var c) && c.Count > 0;
            if (!handled && unhandled.Add(cue)) Debug.Log($"DIRECTOR cue {cue} has no handler yet");
            if (target)
            {
                if (target.Owner.IsValid) PrivateCue(target.Owner, cue, args.Beat, at ?? default, at.HasValue);
            }
            else PublicCue(cue, args.Beat, at ?? default, at.HasValue);
        }

        [ObserversRpc]
        void PublicCue(Cue cue, BeatId inBeat, Vector3 at, bool hasAt) => Receive(cue, inBeat, at, hasAt, false);

        [TargetRpc]
        void PrivateCue(NetworkConnection connection, Cue cue, BeatId inBeat, Vector3 at, bool hasAt) => Receive(cue, inBeat, at, hasAt, true);

        void Receive(Cue cue, BeatId inBeat, Vector3 at, bool hasAt, bool isPrivate)
        {
            var args = new CueArgs(cue, inBeat, isPrivate ? PlayerNet.Local : null, hasAt ? at : null);
            Debug.Log($"DIRECTOR client got {cue}" + (isPrivate ? " (private)" : ""));
            seen.Add($"{cue}" + (isPrivate ? " (только мне)" : ""));
            if (seen.Count > 6) seen.RemoveAt(0);
            ClientCueReceived?.Invoke(args, isPrivate);
            Run(clientHandlers, args);
        }

        // Asymmetric scare for one client, within the tension budget. False means "not now, try later".
        public bool EmitScare(Cue cue)
        {
            if ((Time.time - lastScare) * Speed < timings.scareBudget) return false;
            var target = Party.PickScareTarget(Time.time, timings.scareBudget * 2 / Speed);
            if (!target) return false;
            lastScare = Time.time;
            Emit(cue, target, target.transform.position);
            return true;
        }

        public bool Escaped(PlayerNet player)
        {
            Vector3 at = player.transform.position;
            if (escape && escape.Contains(at)) return true;
            return escapeRadius > 0 && houseCenter && FlatDistance(at, houseCenter.position) > escapeRadius;
        }

        public void SetPower(bool on)
        {
            if (!on) ServerReport(StoryFlag.PowerOut);
            if (PowerGrid.Instance) PowerGrid.Instance.ServerSet(on);
            else if (on) OnPower(true);
        }

        public void BurstDoors()
        {
            if (Has(StoryFlag.DoorsBurst)) return;
            NetDoor.ServerBurstOpenAll();
            ServerReport(StoryFlag.DoorsBurst);
            Emit(Cue.DoorsBurst, at: houseCenter ? houseCenter.position : (Vector3?)null);
        }

        public void ServerSpawnSuitcase(Vector3 at, Quaternion rotation)
        {
            if (!IsServerInitialized || Suitcase || !suitcasePrefab) return;
            var instance = Instantiate(suitcasePrefab.gameObject, at, rotation);
            ServerManager.Spawn(instance);
            Suitcase = instance.GetComponent<Grabbable>();
            Debug.Log($"DIRECTOR suitcase spawned at {Fmt(at)}");
        }

        void DespawnSuitcase()
        {
            if (Suitcase && Suitcase.IsSpawned) ServerManager.Despawn(Suitcase.gameObject);
            Suitcase = null;
        }

        // Refusal outcome from the brief: he leaves the case at the door ("you will take it anyway").
        public void LeaveSuitcaseAtDoor()
        {
            var drop = suitcaseDrop ? suitcaseDrop : frontDoor;
            if (drop) ServerSpawnSuitcase(drop.position, drop.rotation);
            ServerReport(StoryFlag.DealResolved);
            if (Suitcase && !Has(StoryFlag.SuitcaseInside)) ServerReport(StoryFlag.SuitcaseAtDoor);
        }

        // A straggler (or someone the creature caught) wakes up where the group is: nobody dies in the prologue.
        public void Rescue(PlayerNet player)
        {
            if (!player || !rescuePoint) return;
            Debug.Log($"DIRECTOR rescue {player.DisplayName} from {Fmt(player.transform.position)}");
            player.ServerTeleport(rescuePoint.position, rescuePoint.eulerAngles.y);
            Emit(Cue.StragglerRescued, player, rescuePoint.position);
        }

        void Leash(IReadOnlyList<PlayerNet> players)
        {
            if (leashRadius <= 0 || !houseCenter) return;
            foreach (var p in players)
            {
                bool outside = FlatDistance(p.transform.position, houseCenter.position) > leashRadius;
                if (!outside || (leashUntil.TryGetValue(p, out var until) && Time.time < until)) {outsideSince.Remove(p); continue;}
                if (!outsideSince.TryGetValue(p, out var since)) {outsideSince[p] = Time.time; continue;}
                if (Time.time - since < LeashDelay) continue;
                outsideSince.Remove(p);
                leashUntil[p] = Time.time + LeashCooldown;
                ReturnToYard(p);
            }
        }

        void ReturnToYard(PlayerNet player)
        {
            var point = returnPoints.Where(r => r).OrderBy(r => FlatDistance(r.position, player.transform.position)).FirstOrDefault();
            if (!point) return;
            Vector3 toHouse = houseCenter.position - point.position;
            float yaw = Mathf.Atan2(toHouse.x, toHouse.z) * Mathf.Rad2Deg;
            Debug.Log($"DIRECTOR forest returns {player.DisplayName} from {Fmt(player.transform.position)} to {point.name}");
            player.ServerTeleport(point.position, yaw);
            Emit(Cue.ForestReturn, player, point.position);
        }

        static float FlatDistance(Vector3 a, Vector3 b) => new Vector2(a.x - b.x, a.z - b.z).magnitude;
        static string Fmt(Vector3 v) => $"({v.x:0.0}, {v.y:0.0}, {v.z:0.0})";

        // ---------- beats ----------

        void Advance(string reason) => Begin(current.Id == BeatId.Road ? BeatId.Done : current.Id + 1, reason);

        void Begin(BeatId id, string reason)
        {
            var from = current?.Id ?? BeatId.NotStarted;
            float spent = current != null ? BeatElapsed : 0;
            current?.Exit();
            Debug.Log($"DIRECTOR {from} -> {id} after {spent:0.0} story s ({reason})");
            current = StoryBeat.Create(id, this);
            beatStart = Time.time;
            lastScare = float.NegativeInfinity;
            Party.Reset(Time.time);
            beat.Value = id;
            clock.Value = 0;
            ServerBeatChanged?.Invoke(from, id, reason, spent);
            current.Enter();
        }

        // Flags each beat is responsible for; a jump clears them for the target beat and everything after it.
        static StoryFlag SetBy(BeatId id) => id switch
        {
            BeatId.Stranger => StoryFlag.StrangerArrived | StoryFlag.DealResolved | StoryFlag.DealAccepted
                | StoryFlag.DoorShutOnStranger | StoryFlag.SuitcaseAtDoor | StoryFlag.SuitcaseInside,
            BeatId.Wrongness => StoryFlag.PowerOut | StoryFlag.PowerOn,
            BeatId.SecondVisit => StoryFlag.DoorsBurst,
            BeatId.Chase => StoryFlag.CreatureReleased | StoryFlag.VanKeysFound | StoryFlag.GateOpen | StoryFlag.PartyEscaped,
            BeatId.Road => StoryFlag.LoopEntered | StoryFlag.RadioPlayed | StoryFlag.ValleyReached,
            _ => StoryFlag.None,
        };

        public static StoryFlag FlagsOwnedFrom(BeatId first)
        {
            var mask = StoryFlag.None;
            for (var id = first; id <= BeatId.Road; id++) mask |= SetBy(id);
            return mask;
        }

        void Prepare(BeatId target)
        {
            Clear(FlagsOwnedFrom(target));
            if (PowerGrid.Instance) PowerGrid.Instance.ServerSet(true);
            if (target <= BeatId.SecondVisit) NetDoor.ServerResetAll();
            if (target <= BeatId.Stranger) DespawnSuitcase();
            else
            {
                ServerReport(StoryFlag.StrangerArrived);
                LeaveSuitcaseAtDoor();
            }
            if (target > BeatId.Wrongness) ServerReport(StoryFlag.PowerOut | StoryFlag.PowerOn);
            if (target > BeatId.SecondVisit) BurstDoors();
            if (target > BeatId.Chase) ServerReport(StoryFlag.CreatureReleased | StoryFlag.PartyEscaped);
            if (target > BeatId.Road) ServerReport(StoryFlag.LoopEntered | StoryFlag.ValleyReached);
        }

        // ---------- debug screen ----------

        public static string Title(BeatId id) => id switch
        {
            BeatId.NotStarted => "не начат",
            BeatId.Arrival => "00:00 Дом за городом",
            BeatId.Stranger => "00:05 Неожиданный гость",
            BeatId.Wrongness => "00:08 Что-то не так",
            BeatId.SecondVisit => "00:12 Второй визит",
            BeatId.Chase => "00:15 Погоня",
            BeatId.Road => "00:20 Дорога, которой не существует",
            _ => "Кампания",
        };

        void DebugKeys()
        {
            var k = Keyboard.current;
            if (k == null) return;
            if (k.f1Key.wasPressedThisFrame) ShowDebug = !ShowDebug;
            if (!IsServerInitialized || !ShowDebug) return;
            if (k.f5Key.wasPressedThisFrame) ServerSkip();
            if (k.f6Key.wasPressedThisFrame) ServerRestart();
            if (k.f7Key.wasPressedThisFrame && Beat > BeatId.Arrival) ServerJump(Beat - 1);
            if (k.f8Key.wasPressedThisFrame && Beat < BeatId.Done) ServerJump(Beat + 1);
        }

        static string Minutes(float seconds) => float.IsInfinity(seconds) ? "—" : $"{(int)seconds / 60}:{(int)seconds % 60:00}";

        void OnGUI()
        {
            if (!ShowDebug || !IsClientInitialized) return;
            var lines = new List<string>
            {
                $"ПРОЛОГ  {Title(Beat)}  {Minutes(Clock)}" + (IsServerInitialized ? $" / срок {Minutes(Hard)}  ×{Speed:0.#}" : ""),
                "Флаги: " + (Flags == StoryFlag.None ? "—" : Flags.ToString()),
            };
            if (IsServerInitialized)
            {
                var players = Party.Players;
                lines.Add($"Игроков {players.Count}, в доме {Party.CountIn(house)}, у входа {Party.CountIn(front)}, ушли {players.Count(Escaped)}, бездействие {IdleStory:0} с");
                lines.Add("Без обработчика: " + (unhandled.Count == 0 ? "—" : string.Join(", ", unhandled)));
                lines.Add("F5 пропустить бит · F6 заново · F7/F8 бит назад/вперёд · F1 скрыть");
            }
            lines.Add("Получено: " + (seen.Count == 0 ? "—" : string.Join(" · ", seen)));
            GUI.Box(new Rect(10, 10, 780, 22 * lines.Count + 12), GUIContent.none);
            for (int i = 0; i < lines.Count; i++) GUI.Label(new Rect(20, 16 + 22 * i, 760, 22), lines[i]);
        }
    }
}
