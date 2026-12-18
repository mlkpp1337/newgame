using System;
using Net;
using UnityEngine;

namespace Prologue
{
    public enum BeatId : byte {NotStarted, Arrival, Stranger, Wrongness, SecondVisit, Chase, Road, Done}

    // World facts the story reads. Gameplay systems report them through PrologueDirector.ServerReport.
    [Flags]
    public enum StoryFlag : uint
    {
        None = 0,
        StrangerArrived = 1 << 0,
        DealResolved = 1 << 1,
        DealAccepted = 1 << 2,
        DoorShutOnStranger = 1 << 3,
        SuitcaseAtDoor = 1 << 4,
        SuitcaseInside = 1 << 5,
        PowerOut = 1 << 6,
        PowerOn = 1 << 7,
        DoorsBurst = 1 << 8,
        CreatureReleased = 1 << 9,
        VanKeysFound = 1 << 10,
        GateOpen = 1 << 11,
        PartyEscaped = 1 << 12,
        LoopEntered = 1 << 13,
        RadioPlayed = 1 << 14,
        ValleyReached = 1 << 15,
    }

    // Requests from the director to presentation and gameplay systems (NPC, audio, hallucinations, road).
    // A cue nobody handles is listed on the debug screen: that system is not built yet.
    // Values travel in RPCs as bytes: append new cues at the end.
    public enum Cue : byte
    {
        StrangerArrive, StrangerKnock, StrangerHonk, PhoneRing, StrangerLeavesCase,
        TvReplay, ClockStop, MusicSlow, FigureAtWindow, PowerOut, GeneratorHint, PowerReturnsAlone,
        SecondVisitArrive, HeadlightsFlash, CarHorn, CopyingLine, DoorsBurst,
        CreatureRelease, CreatureRoar, StragglerRescued,
        LoopEnter, GpsFail, RadioMessage, ValleyTitle, CampaignStart,
        ForestReturn,
    }

    public readonly struct CueArgs
    {
        public readonly Cue Cue;
        public readonly BeatId Beat;
        public readonly PlayerNet Target;
        public readonly Vector3? At;

        public CueArgs(Cue cue, BeatId beat, PlayerNet target, Vector3? at)
        {
            Cue = cue;
            Beat = beat;
            Target = target;
            At = at;
        }
    }

    // Story seconds (the 00:00 → 00:20 script). -prologue-speed N divides them by N.
    [Serializable]
    public sealed class PrologueTimings
    {
        [Header("00:00 Arrival — free play")]
        public float arrivalMin = 180;
        public float arrivalTarget = 300;
        [Tooltip("Leave Arrival after Min once nobody has moved or used anything for this long.")]
        public float arrivalIdle = 45;

        [Header("00:05 Stranger")]
        public float strangerKnock = 30;
        public float strangerHonk = 60;
        public float strangerPhone = 90;
        public float strangerHard = 150;

        [Header("00:08 Something is wrong")]
        public float firstScare = 10;
        [Tooltip("Minimum story time between two scares (tension budget).")]
        public float scareBudget = 25;
        public int scareCount = 3;
        public float powerOut = 90;
        public float generatorHint = 120;
        public float generatorHintAgain = 170;
        public float wrongnessHard = 240;

        [Header("00:12 Second visit")]
        public float visitMin = 20;
        public float visitFlash = 30;
        public float visitHorn = 60;
        public float burstDelay = 8;
        public float visitHard = 120;

        [Header("00:15 Chase")]
        public float roar = 60;
        public float chaseHard = 300;

        [Header("00:20 Road")]
        public float gpsFail = 60;
        public float radio = 120;
        public float roadHard = 420;
    }
}
