using System;

namespace BeaverExpeditions
{
    /// <summary>Where the town thinks a team is. It never knows more than the last letter says, so this is worked out from it and the calendar.</summary>
    public sealed partial class Expedition<T>
    {
        private const double JustOutside = .02;

        /// <summary>When the team began to walk home, or 0.</summary>
        public double TurnedOn { get; set; }

        /// <summary>In parts of the river. Bad days, wounds and hunger show only when the next letter comes.</summary>
        public double ReckonedPosition(double now)
        {
            if (!HasLeft) return 0;
            double from = LastReport?.Position ?? 0, since = LastReport?.Day ?? LeftOn;
            if (IsRescue)
            {
                var days = HelpArrives - LeftOn;
                if (State == TripState.Out) return Math.Max(JustOutside, days <= 0 ? Level : Level * Math.Max(0, Math.Min(1, (now - LeftOn) / days)));
                (from, since) = (Level, TurnedOn);
            }
            else if (State == TripState.Out || TurnedOn > since)
            {
                from = Walked(from, Level, (State == TripState.Out ? now : TurnedOn) - since);
                since = TurnedOn;
            }

            return Math.Max(JustOutside, State == TripState.Out ? from : Walked(from, 0, now - since));
        }

        /// <summary>How far somebody comes in so many days who walks from one point towards another.</summary>
        private double Walked(double from, double to, double days)
        {
            while (days > 0 && Math.Abs(to - from) > AtOnce)
            {
                var up = to > from;
                var end = up ? Math.Min(to, Math.Floor(from + AtOnce) + 1) : Math.Max(to, Math.Ceiling(from - AtOnce) - 1);
                var part = (int)Math.Ceiling(Math.Max(from, end) - AtOnce);
                var stretch = RiverRules.Stretch(_way, part, _river.Known(part), _river.HasRoad(part));
                var needed = Math.Abs(end - from) * stretch;
                if (needed > days) return from + (up ? days : -days) / stretch;
                days -= needed;
                from = end;
            }

            return from;
        }
    }
}
