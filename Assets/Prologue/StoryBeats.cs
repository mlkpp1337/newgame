using System;
using System.Collections.Generic;
using System.Linq;
using Net;
using UnityEngine;

namespace Prologue
{
    // One story beat. Times are story seconds since Enter. Goal: Complete. Deadline: Hard, then Fallback,
    // which must leave the world in a state where Complete is true.
    public abstract class StoryBeat
    {
        protected readonly PrologueDirector D;
        protected PrologueTimings T => D.timings;
        public abstract BeatId Id {get;}
        public virtual float Hard => float.PositiveInfinity;
        public virtual bool Complete => false;

        readonly List<(float at, Func<bool> needed, Action act, bool done)> nudges = new();

        protected StoryBeat(PrologueDirector director) => D = director;

        public virtual void Enter() {}
        public virtual void Tick(float t) {}
        public virtual void Exit() {}
        public virtual void Fallback() {}

        // A diegetic push at story second `at`, skipped if `needed` says the players already did it.
        protected void Nudge(float at, Action act, Func<bool> needed = null) => nudges.Add((at, needed, act, false));

        public void RunNudges(float t)
        {
            for (int i = 0; i < nudges.Count; i++)
            {
                var n = nudges[i];
                if (n.done || t < n.at) continue;
                nudges[i] = (n.at, n.needed, n.act, true);
                if (n.needed == null || n.needed()) n.act();
            }
        }

        protected Vector3? At(Transform t) => t ? t.position : null;

        public static StoryBeat Create(BeatId id, PrologueDirector d) => id switch
        {
            BeatId.Arrival => new Arrival(d),
            BeatId.Stranger => new Stranger(d),
            BeatId.Wrongness => new Wrongness(d),
            BeatId.SecondVisit => new SecondVisit(d),
            BeatId.Chase => new Chase(d),
            BeatId.Road => new Road(d),
            _ => new Done(d),
        };
    }

    // 00:00 Free play. Leaves after Min once the group goes quiet, at Target at the latest.
    sealed class Arrival : StoryBeat
    {
        float t;
        public Arrival(PrologueDirector d) : base(d) {}
        public override BeatId Id => BeatId.Arrival;
        public override float Hard => T.arrivalTarget;
        public override bool Complete => t >= T.arrivalMin && D.IdleStory >= T.arrivalIdle;
        public override void Tick(float time) => t = time;
    }

    // 00:05 The stranger and the case. The NPC system reports the deal flags; without it, the refusal outcome happens.
    sealed class Stranger : StoryBeat
    {
        public Stranger(PrologueDirector d) : base(d)
        {
            Func<bool> open = () => !D.Has(StoryFlag.DealResolved);
            Nudge(T.strangerKnock, () => D.Emit(Cue.StrangerKnock, at: At(D.frontDoor)), open);
            Nudge(T.strangerHonk, () => D.Emit(Cue.StrangerHonk, at: At(D.strangerStop)), open);
            Nudge(T.strangerPhone, () => D.Emit(Cue.PhoneRing, at: At(D.houseCenter)), open);
        }

        public override BeatId Id => BeatId.Stranger;
        public override float Hard => T.strangerHard;
        public override bool Complete => D.Has(StoryFlag.DealResolved) && D.Suitcase;

        public override void Enter()
        {
            D.ServerReport(StoryFlag.StrangerArrived);
            D.Emit(Cue.StrangerArrive, at: At(D.strangerStop));
        }

        public override void Fallback()
        {
            D.Emit(Cue.StrangerLeavesCase, at: At(D.suitcaseDrop ? D.suitcaseDrop : D.frontDoor));
            D.LeaveSuitcaseAtDoor();
        }
    }

    // 00:08 Small private scares for the most isolated player, then the power dies and the generator must be started.
    sealed class Wrongness : StoryBeat
    {
        static readonly Cue[] Scares = {Cue.TvReplay, Cue.ClockStop, Cue.MusicSlow, Cue.FigureAtWindow};
        int scared;

        public Wrongness(PrologueDirector d) : base(d)
        {
            Func<bool> dark = () => !D.Has(StoryFlag.PowerOn);
            Nudge(T.generatorHint, () => D.Emit(Cue.GeneratorHint, at: At(D.generator ? D.generator.transform : null)), dark);
            Nudge(T.generatorHintAgain, () => D.Emit(Cue.GeneratorHint, at: At(D.generator ? D.generator.transform : null)), dark);
        }

        public override BeatId Id => BeatId.Wrongness;
        public override float Hard => T.wrongnessHard;
        public override bool Complete => D.Has(StoryFlag.PowerOut | StoryFlag.PowerOn);

        public override void Tick(float t)
        {
            bool powered = !D.Has(StoryFlag.PowerOut);
            if (powered && t >= T.firstScare && scared < T.scareCount && D.EmitScare(Scares[scared % Scares.Length])) scared++;
            if (powered && t >= T.powerOut) PowerOut();
        }

        void PowerOut()
        {
            D.SetPower(false);
            D.Emit(Cue.PowerOut, at: At(D.houseCenter));
        }

        public override void Fallback()
        {
            if (!D.Has(StoryFlag.PowerOut)) PowerOut();
            D.Emit(Cue.PowerReturnsAlone, at: At(D.generator ? D.generator.transform : null));
            D.SetPower(true);
        }
    }

    // 00:12 The same car again. Once most of the group is at the front: the panicked line, then every door bursts open.
    sealed class SecondVisit : StoryBeat
    {
        float burstAt = float.PositiveInfinity;
        bool spoke;

        public SecondVisit(PrologueDirector d) : base(d)
        {
            Func<bool> apart = () => !spoke;
            Nudge(T.visitFlash, () => D.Emit(Cue.HeadlightsFlash, at: At(D.strangerStop)), apart);
            Nudge(T.visitHorn, () => D.Emit(Cue.CarHorn, at: At(D.strangerStop)), apart);
        }

        public override BeatId Id => BeatId.SecondVisit;
        public override float Hard => T.visitHard;
        public override bool Complete => D.Has(StoryFlag.DoorsBurst);

        bool Gathered
        {
            get
            {
                int count = D.Party.Players.Count;
                return count > 0 && D.Party.CountIn(D.front) * 2 > count;
            }
        }

        public override void Enter() => D.Emit(Cue.SecondVisitArrive, at: At(D.strangerStop));

        public override void Tick(float t)
        {
            if (!spoke && t >= T.visitMin && Gathered) Speak(t);
            if (t >= burstAt) D.BurstDoors();
        }

        void Speak(float t)
        {
            spoke = true;
            D.Emit(Cue.CopyingLine, at: At(D.strangerStop));
            burstAt = t + T.burstDelay;
        }

        public override void Fallback()
        {
            if (!spoke) D.Emit(Cue.CopyingLine, at: At(D.strangerStop));
            spoke = true;
            D.BurstDoors();
        }
    }

    // 00:15 Real gameplay: each player escapes on their own; nobody has to wait. Stragglers are picked up at the deadline.
    sealed class Chase : StoryBeat
    {
        readonly HashSet<PlayerNet> out_ = new();

        public Chase(PrologueDirector d) : base(d)
        {
            Nudge(T.roar, () => D.Emit(Cue.CreatureRoar, at: At(D.creatureSpawn)), () => !AllOut);
        }

        public override BeatId Id => BeatId.Chase;
        public override float Hard => T.chaseHard;
        public override bool Complete => D.Has(StoryFlag.PartyEscaped);

        bool AllOut
        {
            get
            {
                var players = D.Party.Players;
                return players.Count > 0 && players.All(D.Escaped);
            }
        }

        public override void Enter()
        {
            D.ServerReport(StoryFlag.CreatureReleased);
            NetDoor.ServerUnlockGates();
            D.Emit(Cue.CreatureRelease, at: At(D.creatureSpawn));
        }

        public override void Tick(float t)
        {
            foreach (var p in D.Party.Players.Where(D.Escaped))
                if (out_.Add(p)) Debug.Log($"DIRECTOR {p.DisplayName} escaped at {t:0} story s");
            if (AllOut) D.ServerReport(StoryFlag.PartyEscaped);
        }

        public override void Fallback()
        {
            foreach (var p in D.Party.Players.Where(p => !D.Escaped(p)).ToList()) D.Rescue(p);
            D.ServerReport(StoryFlag.PartyEscaped);
        }
    }

    // 00:20 The road loop belongs to the road system, which reports LoopEntered and ValleyReached; GPS and radio run on time.
    sealed class Road : StoryBeat
    {
        public Road(PrologueDirector d) : base(d)
        {
            Nudge(T.gpsFail, () => D.Emit(Cue.GpsFail));
            Nudge(T.radio, () =>
            {
                D.Emit(Cue.RadioMessage);
                D.ServerReport(StoryFlag.RadioPlayed);
            });
        }

        public override BeatId Id => BeatId.Road;
        public override float Hard => T.roadHard;
        public override bool Complete => D.Has(StoryFlag.ValleyReached) && D.Has(StoryFlag.RadioPlayed);

        public override void Enter()
        {
            D.ServerReport(StoryFlag.LoopEntered);
            D.Emit(Cue.LoopEnter);
        }

        public override void Fallback()
        {
            if (!D.Has(StoryFlag.RadioPlayed))
            {
                D.Emit(Cue.RadioMessage);
                D.ServerReport(StoryFlag.RadioPlayed);
            }
            D.ServerReport(StoryFlag.ValleyReached);
        }
    }

    // Title over live gameplay, then the procedural campaign takes over.
    sealed class Done : StoryBeat
    {
        public Done(PrologueDirector d) : base(d) {}
        public override BeatId Id => BeatId.Done;

        public override void Enter()
        {
            D.Emit(Cue.ValleyTitle);
            D.Emit(Cue.CampaignStart);
        }
    }
}
