using System;
using System.Linq;
using System.Numerics;

namespace WhileYouWereOut.Rules
{
    /// <summary>
    /// How the police come. An alarm brings them with the siren on. Anybody calling, or a cop on the radio, brings them quietly. And if there's
    /// a patrol car out on the street that would get there sooner, it's that one that goes. (docs/plan-cops.md)
    /// </summary>
    public sealed partial class BreakIn
    {
        /// <summary>Seconds from the call till a patrol car turns around for it.</summary>
        public const float Reacts = 8;

        /// <summary>A patrol car that's left its round for this: which, when, and whether it's coming from the van's end of the street instead of from behind it.</summary>
        public readonly struct Answer
        {
            public readonly int Id;
            public readonly float Leaves;
            public readonly bool OtherWay;
            public Answer(int id, float leaves, bool otherWay) => (Id, Leaves, OtherWay) = (id, leaves, otherWay);
        }

        public Answer? Answering { get; private set; }

        /// <summary>Told once, when a patrol car leaves its round for good, so that nobody else sees it carry on. The server listens.</summary>
        public Action<int> PulledOff;

        /// <summary>Which lot this is on the street, or -1 if that's never been said.</summary>
        public int OnLot => _patrols == null ? -1 : _lot;

        /// <summary>The police going around while this is on. The server keeps it up with whatever's changed out there.</summary>
        public Patrols OnBeat => _patrols;

        /// <summary>How long before they arrive their car can be seen coming.</summary>
        public float CarDrives => Answering is { } a && PoliceAt < float.MaxValue ? Math.Max(Police.SirensFor, PoliceAt - a.Leaves) : Police.SirensFor;

        /// <summary>The car's on the street, on its way here.</summary>
        public bool CarIsComing => !PoliceHere && PoliceAt < float.MaxValue && Time >= PoliceAt - CarDrives;

        float _calledFor = float.MaxValue, _askedAt = -1; // when somebody's call gets them here, and when it was made
        bool _sent, _pulledOff;

        /// <summary>Somebody's told the police, one way or another, and they'll come without a siren. Only for whoever keeps the time.</summary>
        void CallIn(float at)
        {
            if (_askedAt < 0) _askedAt = Time;
            _calledFor = Math.Min(_calledFor, at);
            if (at < PoliceAt) (PoliceAt, _quietAt, _radioed) = (at, at, true);
        }

        /// <summary>They'll be here then instead, however they were coming.</summary>
        void ComeAt(float at)
        {
            if (QuietPolice) _quietAt = at;
            PoliceAt = at;
        }

        /// <summary>The alarm's been stopped before it called anybody. If somebody else did, that still stands.</summary>
        void CallOffAlarm()
        {
            (AlarmAt, PoliceAt) = (-1, _calledFor);
            if (_calledFor < float.MaxValue) (_quietAt, _radioed) = (_calledFor, true);
            // A car that was picked to beat the alarm's hasn't left yet, so it's picked again for whoever did call, if anybody.
            if (Answering is { } picked && !_pulledOff && Time < picked.Leaves) (Answering, _sent) = (null, false);
        }

        /// <summary>Once somebody's called, the nearest patrol car that would beat the ones from the station goes instead.</summary>
        void SendNearest()
        {
            if (Answering is { } picked && !_pulledOff && Time >= picked.Leaves && IsAfterThem(picked.Id)) Answering = null; // it found them by itself, and it's busy
            if (Answering is { } going && !_pulledOff && Time >= going.Leaves)
            {
                _pulledOff = true;
                PulledOff?.Invoke(going.Id);
            }
            if (_sent || PoliceTake == null || _patrols == null || StartedAt is not { } started || PoliceHere || PoliceAt == float.MaxValue) return;
            float call = AlarmAt >= 0 ? AlarmAt + (HasClerk ? 0 : Police.CallDelay) : float.MaxValue;
            if (_askedAt >= 0) call = Math.Min(call, _askedAt);
            if (Time < call) return;
            _sent = true;
            float leaves = Time + Reacts, soonest = PoliceAt;
            var spot = Road.OutOfLot(_lot, CarSpot.X, CarSpot.Z);
            float here = Road.From(spot.X, spot.Y).along;
            foreach (var one in _patrols.At(started.AddSeconds(leaves), LateBy))
            {
                if (one.Kind != PatrolKind.Car || one.Id < 0 || IsAfterThem(one.Id) || LetGoBy?.Id == one.Id || _patrols.IsBusy(one.Id)) continue;
                // They all drive up the main road, so that's what it's measured by.
                float along = Road.From(one.X, one.Z).along - here;
                if (!Road.IsMain(along + here)) continue;
                float at = leaves + Math.Abs(along) / Police.Speed;
                if (at >= soonest) continue;
                soonest = at;
                Answering = new Answer(one.Id, leaves, along > 0 != (_lot % 2 == 0));
            }
            if (Answering != null) ComeAt(soonest);
        }

        /// <summary>The server says a patrol car's on its way, and it's not on its round any more.</summary>
        public void HearAnswer(int id, float leaves, bool otherWay) => Answering = new Answer(id, leaves, otherWay);
    }
}
