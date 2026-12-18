using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Net;
using UnityEngine;

namespace Prologue
{
    // Two-process run of the whole prologue, enabled by -smoketest prologue-host|prologue-client (with -prologue-speed).
    // Host: beat order and reasons, leash, deadlines, scare targeting, rescue, jump. Client: carries the case in,
    // starts the generator, gathers at the front, gets rescued. Prints SMOKE lines and quits with 0 or 1.
    public sealed class PrologueSmokeTest : MonoBehaviour
    {
        static readonly Cue[] Scares = {Cue.TvReplay, Cue.ClockStop, Cue.MusicSlow, Cue.FigureAtWindow};

        NetSession session;
        string role;
        bool finished;
        readonly List<(BeatId from, BeatId to, string reason, float spent)> transitions = new();
        readonly List<CueArgs> emitted = new();
        readonly List<Cue> privateCues = new(), publicCues = new();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            var r = NetSession.Arg("-smoketest");
            if (r != "prologue-host" && r != "prologue-client") return;
            var s = FindAnyObjectByType<NetSession>();
            if (s) s.gameObject.AddComponent<PrologueSmokeTest>().Begin(s, r);
        }

        void Begin(NetSession owner, string testRole)
        {
            session = owner;
            role = testRole;
            PrologueDirector.ServerBeatChanged += OnBeat;
            PrologueDirector.CueEmitted += OnEmit;
            PrologueDirector.ClientCueReceived += OnCue;
            owner.manager.ClientManager.OnClientConnectionState += args =>
            {
                if (args.ConnectionState == FishNet.Transporting.LocalConnectionState.Stopped && !finished)
                    Finish(false, "disconnected before the test finished");
            };
            StartCoroutine(role == "prologue-host" ? Host() : Client());
        }

        void OnDestroy()
        {
            PrologueDirector.ServerBeatChanged -= OnBeat;
            PrologueDirector.CueEmitted -= OnEmit;
            PrologueDirector.ClientCueReceived -= OnCue;
        }

        void OnBeat(BeatId from, BeatId to, string reason, float spent) => transitions.Add((from, to, reason, spent));
        void OnEmit(CueArgs a) => emitted.Add(a);
        void OnCue(CueArgs a, bool isPrivate) => (isPrivate ? privateCues : publicCues).Add(a.Cue);

        static void Log(string line) => Debug.Log("SMOKE " + line);
        static PrologueDirector D => PrologueDirector.Instance;

        void Finish(bool pass, string reason)
        {
            if (finished) return;
            finished = true;
            Log((pass ? "PASS " : "FAIL ") + role + " " + reason);
            StopAllCoroutines();
            session.Leave();
            Application.Quit(pass ? 0 : 1);
        }

        IEnumerator Wait(Func<bool> condition, float seconds, string what)
        {
            float until = Time.realtimeSinceStartup + seconds;
            while (!condition())
            {
                if (Time.realtimeSinceStartup > until) {Finish(false, "timeout: " + what); yield break;}
                yield return null;
            }
        }

        // Yields Finish on failure; callers check `finished` after it.
        bool Check(bool ok, string what)
        {
            if (!ok) Finish(false, what);
            return ok;
        }

        (BeatId from, BeatId to, string reason, float spent) Into(BeatId beat) => transitions.LastOrDefault(t => t.to == beat);

        static float Near(Vector3 a, Vector3 b) => NetSmokeTest.Flat(a - b);

        IEnumerator Host()
        {
            yield return Wait(() => PlayerNet.Local && D, 30, "host player and director");
            var me = PlayerNet.Local;
            yield return Wait(() => PlayerNet.All.Any(p => !p.IsOwner && p.DisplayName == "Client"), 30, "remote player");
            var remote = PlayerNet.All.First(p => !p.IsOwner);
            Log($"director speed ×{D.Speed}, beat {D.Beat}");

            yield return Wait(() => D.Beat == BeatId.Stranger, 40, "arrival ends");
            var arrival = Into(BeatId.Stranger);
            Log($"Arrival -> Stranger ({arrival.reason}) after {arrival.spent:0} story s, idle {D.timings.arrivalIdle}");
            if (!Check(arrival.reason == "goal" && arrival.spent >= D.timings.arrivalMin - 1, "arrival should end on a quiet group after its minimum")) yield break;

            me.Teleport(new Vector3(-18, .05f, 18), 135);
            yield return Wait(() => TestLayout.ReturnAt.Any(p => Near(me.transform.position, p) < 1), 6, "forest returns the host");
            yield return Wait(() => privateCues.Contains(Cue.ForestReturn), 2, "private ForestReturn cue");
            Log($"forest returned the host to {me.transform.position}");

            yield return Wait(() => D.Beat == BeatId.Wrongness, 20, "stranger ends");
            var stranger = Into(BeatId.Wrongness);
            var nudges = new[] {Cue.StrangerKnock, Cue.StrangerHonk, Cue.PhoneRing, Cue.StrangerLeavesCase};
            Log($"Stranger -> Wrongness ({stranger.reason}) after {stranger.spent:0} story s, flags {D.Flags}, suitcase at {(D.Suitcase ? D.Suitcase.transform.position.ToString() : "none")}");
            if (!Check(stranger.reason == "deadline" && D.Suitcase && D.Has(StoryFlag.DealResolved | StoryFlag.SuitcaseAtDoor), "stranger fallback leaves the case")) yield break;
            if (!Check(nudges.All(c => emitted.Any(e => e.Cue == c)), "stranger nudge ladder")) yield break;

            yield return Wait(() => D.Has(StoryFlag.PowerOut), 20, "power out");
            Log($"power out: grid powered={PowerGrid.Powered}, house lights on={PowerGrid.Instance.lights.Count(l => l.enabled)}");
            if (!Check(!PowerGrid.Powered && PowerGrid.Instance.lights.All(l => !l.enabled), "house lights stay on")) yield break;

            yield return Wait(() => D.Beat == BeatId.SecondVisit, 25, "generator restarted by the client");
            var wrong = Into(BeatId.SecondVisit);
            var scares = emitted.Where(e => Scares.Contains(e.Cue)).ToList();
            var toHost = scares.Where(e => e.Target == me).Select(e => e.Cue).ToList();
            var toClient = scares.Where(e => e.Target == remote).Select(e => e.Cue).ToList();
            var hostSaw = privateCues.Where(c => Scares.Contains(c)).ToList();
            Log($"Wrongness -> SecondVisit ({wrong.reason}) after {wrong.spent:0} story s, flags {D.Flags}");
            Log("scares to Host: " + string.Join(",", toHost));
            Log("scares to Client: " + string.Join(",", toClient));
            Log("host saw privately: " + string.Join(",", hostSaw));
            if (!Check(wrong.reason == "goal" && D.Has(StoryFlag.PowerOn | StoryFlag.SuitcaseInside), "generator and suitcase inside")) yield break;
            if (!Check(scares.Count == D.timings.scareCount && scares.All(e => e.Target), "scare count and targets")) yield break;
            if (!Check(hostSaw.SequenceEqual(toHost) && toClient.Count > 0, "host saw a scare meant for someone else")) yield break;

            me.Teleport(new Vector3(12, .05f, 15.5f), 0);
            yield return Wait(() => D.Beat == BeatId.Chase, 15, "doors burst");
            var visit = Into(BeatId.Chase);
            Log($"SecondVisit -> Chase ({visit.reason}) after {visit.spent:0} story s, cues {string.Join(",", emitted.Where(e => e.Beat == BeatId.SecondVisit).Select(e => e.Cue))}");
            if (!Check(visit.reason == "goal" && emitted.Any(e => e.Cue == Cue.CopyingLine), "gathering triggers the line and the burst")) yield break;
            yield return Wait(() => NetDoor.All.All(d => Mathf.Abs(d.Angle) > 95), 3, "every door open");
            yield return Screenshot(me, new Vector3(9, .05f, 17.5f), new Vector3(11.5f, 1.2f, 12));

            me.Teleport(new Vector3(18.5f, .05f, 16.8f), 0);
            yield return Wait(() => D.Beat == BeatId.Road, 40, "chase ends");
            var chase = Into(BeatId.Road);
            var rescued = emitted.Where(e => e.Cue == Cue.StragglerRescued).Select(e => e.Target).ToList();
            Log($"Chase -> Road ({chase.reason}) after {chase.spent:0} story s, rescued {string.Join(",", rescued.Select(p => p ? p.DisplayName : "none"))}");
            if (!Check(chase.reason == "deadline" && rescued.Count == 1 && rescued[0] == remote, "only the straggler is rescued")) yield break;
            yield return Wait(() => Near(remote.transform.position, TestLayout.RescueAt) < 1.5f, 5, "server sees the client at the rescue point");

            yield return Wait(() => D.Has(StoryFlag.RadioPlayed), 20, "radio");
            if (!Check(emitted.Any(e => e.Cue == Cue.GpsFail), "gps fails before the radio")) yield break;
            D.ServerReport(StoryFlag.ValleyReached);
            yield return Wait(() => D.Beat == BeatId.Done, 3, "valley ends the prologue");
            yield return Wait(() => publicCues.Contains(Cue.ValleyTitle) && publicCues.Contains(Cue.CampaignStart), 3, "title cues");
            Log($"Road -> Done ({Into(BeatId.Done).reason}); unhandled cues: {string.Join(",", D.Unhandled)}");
            Log("beats: " + string.Join(" | ", transitions.Select(t => $"{t.to} ({t.reason}, {t.spent:0} s)")));

            var suitcase = D.Suitcase;
            D.ServerJump(BeatId.Wrongness);
            yield return new WaitForSeconds(.5f);
            var locked = NetDoor.All.First(d => d.name == "LockedDoor");
            Log($"jump -> {D.Beat}: flags {D.Flags}, powered {PowerGrid.Powered}, doors open {NetDoor.All.Count(d => d.IsOpen)}, locked door {locked.Locked}, same suitcase {D.Suitcase == suitcase}");
            if (!Check(D.Beat == BeatId.Wrongness && !D.Has(StoryFlag.PowerOut) && !D.Has(StoryFlag.DoorsBurst) && D.Has(StoryFlag.DealResolved)
                && PowerGrid.Powered && NetDoor.All.All(d => !d.IsOpen) && locked.Locked && D.Suitcase, "jump prepares the world")) yield break;

            yield return Wait(() => !PlayerNet.All.Any(p => !p.IsOwner), 20, "client leave");
            Finish(true, "all host checks");
        }

        IEnumerator Client()
        {
            yield return Wait(() => PlayerNet.Local && D, 30, "own player and director");
            var me = PlayerNet.Local;
            var beats = new List<BeatId>();
            PrologueDirector.BeatChanged += b => beats.Add(b);
            var interactor = me.GetComponent<Interactor>();
            var carrier = me.GetComponent<Carrier>();

            yield return Wait(() => D.Beat == BeatId.Wrongness, 60, "wrongness on client");
            yield return Wait(() => Grabbable.All.Any(g => g.name.StartsWith("Suitcase")), 5, "suitcase replicated");
            var suitcase = Grabbable.All.First(g => g.name.StartsWith("Suitcase"));
            var door = NetDoor.All.First(d => d.name == "Door");
            yield return NetSmokeTest.Look(me, new Vector3(10, .05f, 13.4f), door.leaf.bounds.center);
            if (!Check(interactor.Focus == door, "focus on the front door")) yield break;
            interactor.Use();
            yield return Wait(() => Mathf.Abs(door.Angle) > 90, 3, "front door open");
            yield return NetSmokeTest.Approach(me, new Vector3(10, .05f, 14.3f), suitcase);
            if (!Check(interactor.Focus == suitcase, "focus on the suitcase")) yield break;
            interactor.Use();
            yield return Wait(() => carrier.Held == suitcase, 3, "suitcase in hands");
            me.LookAt(new Vector3(10, 1.5f, 5));
            yield return new WaitForSeconds(.6f);
            me.IntentOverride = () => new PlayerIntent {Move = Vector2.up};
            yield return new WaitForSeconds(2.6f);
            me.IntentOverride = () => default;
            Log($"carried the suitcase to {suitcase.transform.position}, player at {me.transform.position}");
            yield return NetSmokeTest.Press(me, new PlayerIntent {Drop = true});
            if (!Check(suitcase.transform.position.z < 11, "suitcase did not make it through the door")) yield break;

            yield return Wait(() => !PowerGrid.Powered, 20, "power out on client");
            Log($"client sees power out, house lights on={PowerGrid.Instance.lights.Count(l => l.enabled)}");
            if (!Check(PowerGrid.Instance.lights.All(l => !l.enabled), "client house lights stay on")) yield break;
            var generator = FindAnyObjectByType<NetGenerator>();
            yield return NetSmokeTest.Look(me, new Vector3(5, .05f, 14.7f), generator.transform.position + Vector3.up * .4f);
            if (!Check(interactor.Focus == generator, "focus on the generator")) yield break;
            Log("generator prompt '" + generator.Prompt + "'");
            interactor.Use();
            yield return Wait(() => PowerGrid.Powered, 3, "generator restores power");

            yield return Wait(() => D.Beat == BeatId.SecondVisit, 15, "second visit on client");
            me.Teleport(new Vector3(13.5f, .05f, 15), 0);
            yield return Wait(() => D.Beat == BeatId.Chase, 15, "chase on client");
            yield return Wait(() => NetDoor.All.All(d => Mathf.Abs(d.Angle) > 95), 3, "doors burst on client");
            Log("client sees every door open");

            yield return Wait(() => D.Beat == BeatId.Road, 40, "road on client");
            yield return Wait(() => privateCues.Contains(Cue.StragglerRescued) && Near(me.transform.position, TestLayout.RescueAt) < 1, 5, "client rescued");
            Log($"rescued to {me.transform.position}");

            yield return Wait(() => D.Beat == BeatId.Done && publicCues.Contains(Cue.ValleyTitle), 30, "valley title on client");
            Log("private scares: " + string.Join(",", privateCues.Where(c => Scares.Contains(c))));
            Log("client beats: " + string.Join(",", beats));
            if (!Check(privateCues.Any(c => Scares.Contains(c)) && !privateCues.Contains(Cue.ForestReturn), "client private cues")) yield break;

            yield return Wait(() => D.Beat == BeatId.Wrongness, 10, "jump seen on client");
            yield return Wait(() => NetDoor.All.All(d => Mathf.Abs(d.Angle) < 1) && PowerGrid.Powered, 4, "jump resets doors and power on client");
            Log("client sees the reset world");
            Finish(true, "all client checks");
        }

        IEnumerator Screenshot(PlayerNet me, Vector3 stand, Vector3 point)
        {
            var shot = Environment.GetCommandLineArgs().SkipWhile(a => a != "-shot").Skip(1).FirstOrDefault();
            if (Application.isBatchMode || string.IsNullOrEmpty(shot)) yield break;
            me.Teleport(stand, 0);
            yield return null;
            me.LookAt(point);
            yield return new WaitForSeconds(.5f);
            me.LookAt(point);
            yield return new WaitForEndOfFrame();
            NetSmokeTest.SaveView(me.View, shot);
            Log("screenshot " + shot + " exists=" + File.Exists(shot));
        }
    }
}
