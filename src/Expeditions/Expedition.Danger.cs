using System;
using System.Collections.Generic;
using System.Linq;

namespace BeaverExpeditions
{
    /// <summary>Wounds, hunger, scouts who lost their way, and help from home, camps and other teams.</summary>
    public sealed partial class Expedition<T>
    {
        public const double DaysMissing = 12;
        public const double FoundAlive = .8;
        public const int RescueTeam = 4;
        private const double WoundDays = 8;
        private const int WoundsKillFrom = 4;
        private const int HealerTitle = 4;
        private const double WalkHungry = 3;
        private const double StarveAfter = 5;
        private const double StarveChance = .38;
        private const int Weakest = 3;
        private const double RescueSpeed = .8;
        private const double SpareDays = 2;
        private const double RescueSpareDays = 4;
        private const double QuietDays = 7;
        private const double ShortDays = 1;

        /// <summary>Since when there is nothing to eat or drink, or 0.</summary>
        public double HungrySince { get; set; }

        /// <summary>Since when they wait for help, or 0.</summary>
        public double StrandedSince { get; set; }

        /// <summary>The part of the camp or city that has supplies ready for them, or 0.</summary>
        public int SupplyPart { get; set; }

        /// <summary>Full packs to go on. Otherwise enough to come home.</summary>
        public bool SupplyToGoOn { get; set; }

        /// <summary>When a rescue reaches them, or 0. On a rescue itself: when it reaches the others.</summary>
        public double HelpArrives { get; set; }

        /// <summary>Half of what they gained is lost.</summary>
        public bool WasRescued { get; set; }

        /// <summary>This team only goes to help another one.</summary>
        public bool IsRescue { get; set; }

        /// <summary>Where the last missing scout was seen.</summary>
        public int LostPart { get; set; }

        /// <summary>Nobody dies of a wound, hunger or a lost way. A game setting.</summary>
        public bool NobodyDies { get; set; }

        /// <summary>No rules of books, also for a team that is away. A book in its packs only comes home again. A game setting.</summary>
        public bool BooksOff { get; set; }

        private TripBook BookNow => BooksOff ? TripBook.OldRules : Book;

        /// <summary>Where help has to go, as far as the player knows.</summary>
        public int KnownPart => State == TripState.Searching ? Math.Max(1, LostPart) : PartAt(LastReport?.Position ?? 0);

        private bool GoesBackForSupplies => SupplyPart > 0 && SupplyToGoOn && Position > SupplyPart + AtOnce;

        /// <summary>From the last letter and the calendar, never from what really happens out there.</summary>
        public Advice AdviceAt(double now)
        {
            if (HelpArrives > 0 || IsRescue) return Advice.None;
            if (State == TripState.Searching) return Advice.Rescue;
            if (!HasLeft || LastReport == null) return Advice.None;
            var left = LastReport.SupplyDays - (now - LastReport.Day);
            var isQuiet = LastReport.DaysHome > 0 && now - LastLetter >= QuietDays;
            if (LastReport.Missing > 0 || LastReport.DaysHome > 0 && left < 0 && SupplyPart == 0 || isQuiet) return Advice.Rescue;
            if (State == TripState.Out && SupplyPart == 0 && LastReport.DaysHome > 0 && left < LastReport.DaysHome + ShortDays) return Advice.SupplyOrCallHome;
            return LastReport.Letters == 0 && LastReport.DaysHome > 0 ? Advice.NoPaper : Advice.None;
        }

        /// <summary>A camp or city will have supplies ready. Those for the way home also call the team home.</summary>
        public void OrderSupplies(int part, bool toGoOn)
        {
            if (!HasLeft || IsRescue) return;
            SupplyPart = part;
            SupplyToGoOn = toGoOn && State == TripState.Out;
            if (!SupplyToGoOn) CallHome();
        }

        /// <summary>Somebody goes to look for them, and arrives on this day.</summary>
        public void ExpectHelp(double day) => HelpArrives = day;

        /// <summary>This team walks to another one that needs help.</summary>
        public void GatherToHelp(int part, bool bold, double now)
        {
            Gather(part, bold, now);
            IsRescue = true;
        }

        public double RescueDays() => Math.Max(1, RescueSpeed * RiverRules.DaysBetween(_way, 0, Level, _river.Known, _river.HasRoad));

        /// <summary>What the team keeps after it had to be rescued: half of the points it gained.</summary>
        public void HalvePoints()
        {
            foreach (var scout in _scouts) scout.Points -= (scout.Points - scout.PointsBefore) / 2;
        }

        /// <summary>Somebody who was missing turned up at a camp.</summary>
        public void FindOneAlive()
        {
            var scout = _scouts.FirstOrDefault(one => one.Place == ScoutPlace.Missing && one.Fate == Fate.None);
            if (scout == null) return;
            scout.Hurt = false;
            scout.Place = State == TripState.Searching ? ScoutPlace.Home : ScoutPlace.WithTeam;
        }

        private void ArriveWithHelp(List<TripEvent> happened)
        {
            HelpArrives = 0;
            if (IsRescue)
            {
                Position = Level;
                foreach (var scout in _scouts.Where(IsOnTheRoad)) Learn(scout, RiverRules.PointsForDays(Level, 4));
                MostDays = 99;
                Fill(DaysHome + RescueSpareDays);
                StartHome();
                happened.Add(TripEvent.FoundTeam);
                return;
            }

            foreach (var scout in _scouts.Where(scout => scout.Place == ScoutPlace.Missing).ToList())
            {
                if (_river.Random() >= FoundAlive && !NobodyDies)
                {
                    scout.Fate = Fate.NeverFound;
                    continue;
                }

                scout.Hurt = false;
                scout.Place = State == TripState.Searching ? ScoutPlace.Home : ScoutPlace.WithTeam;
            }

            happened.Add(TripEvent.HelpCame);
            if (State == TripState.Searching) return;
            foreach (var scout in _scouts) scout.Hurt = false;
            WasRescued = true;
            StrandedSince = HungrySince = HeldUntil = 0;
            SupplyPart = 0;
            if (Open != null) CloseEvent();
            StartHome();
            Fill(DaysHome + SpareDays);
        }

        /// <summary>Once a day: the healer, wounds that nobody treats, hunger, and the luck of the stranded.</summary>
        private void PassNight(List<TripEvent> happened)
        {
            NextNight = Time + 1;
            foreach (var scout in _scouts.Where(scout => scout.Hurt && IsOnTheRoad(scout)).ToList())
            {
                if (Medicine > 0 && _scouts.Any(other => other.Title >= HealerTitle && IsOnTheRoad(other)))
                {
                    Medicine--;
                    scout.Hurt = false;
                }
                else if (Part >= WoundsKillFrom && Time - scout.HurtSince > WoundDays) Doom(scout, Fate.Wound);
            }

            if (Food > 0 && Water > 0) HungrySince = 0;
            else if (HungrySince <= 0) HungrySince = Time;
            if (StrandedSince <= 0 && HungrySince > 0 && Time - HungrySince > WalkHungry && DaysHome > 1)
            {
                StrandedSince = Time;
                if (Open != null) CloseEvent();
                happened.Add(TripEvent.Stranded);
            }

            if (StrandedSince <= 0) return;
            if (_river.Random() < RiverRules.SelfRescueChance(Part, BestTitle, Bundles.Count > 0) * (1 + Gifts.Stamina))
            {
                StrandedSince = HungrySince = 0;
                StartHome();
                Fill(DaysHome + 1);
                happened.Add(TripEvent.SavedThemselves);
            }
            else if (Time - HungrySince > StarveAfter && _river.Random() < StarveChance * (1 - Gifts.Stamina))
            {
                var weakest = _scouts.Where(IsOnTheRoad).OrderBy(scout => scout.Points).Take(Weakest).ToList();
                Doom(weakest[(int)(_river.Random() * weakest.Count)], Fate.Hunger);
            }
        }

        private void GiveUpMissing()
        {
            foreach (var scout in _scouts.Where(scout => scout.Place == ScoutPlace.Missing && Time >= scout.Until && scout.Fate == Fate.None && HelpArrives <= 0))
            {
                if (!NobodyDies) scout.Fate = Fate.NeverFound;
                else scout.Place = State == TripState.Searching ? ScoutPlace.Home : ScoutPlace.WithTeam; // finds the way back alone
            }
        }

        /// <summary>Supplies that a camp or city has ready. They may bring them a little towards a team on its way home.</summary>
        private bool TakeSupplies()
        {
            if (SupplyPart <= 0) return false;
            if (SupplyToGoOn && State == TripState.Out ? Math.Abs(Position - SupplyPart) > AtOnce : Position > SupplyPart + AtOnce) return false;
            Fill(SupplyToGoOn ? MostDays : DaysHome + SpareDays);
            HungrySince = 0;
            SupplyPart = 0;
            return true;
        }

        /// <summary>For tests in the game: to the end of the next part at once.</summary>
        public void TestMove()
        {
            HeldUntil = 0;
            if (State == TripState.Out && Position < Level) Position = Math.Min(Level, Math.Floor(Position) + .999);
            else if (State == TripState.WayHome) Position = Math.Max(.001, Math.Ceiling(Position) - .999);
        }

        public void TestLoseSight() => LoseSight();

        public void TestStrand()
        {
            Food = Water = 0;
            HungrySince = Time - WalkHungry - .01;
            NextNight = Time;
        }

        private void WoundMore(int part, int result, bool bold, List<KeyValuePair<char, double>> effects)
        {
            var more = RiverRules.ExtraHurt(part, Level, result, bold, effects.Any(effect => effect.Key == 'x'));
            if (result == RiverRules.Results - 1) more -= (int)effects.Where(effect => effect.Key == 'h').Sum(effect => effect.Value);
            for (var count = 0; count < more; count++) Wound();
        }

        private void Wound()
        {
            var team = _scouts.Where(scout => scout.Place == ScoutPlace.WithTeam && scout.Fate == Fate.None).ToList();
            if (team.Count < FewestToLeave) return;
            if (Gifts.Strength > 0 && _river.Random() < Gifts.Strength) return; // strong enough to hold on
            var scout = team[(int)(_river.Random() * team.Count)];
            if (scout.Hurt) Doom(scout, Fate.SecondWound);
            scout.Hurt = true;
            scout.HurtSince = Time;
        }

        /// <summary>The scout with the fewest points loses the others.</summary>
        private void LoseSight()
        {
            var team = _scouts.Where(scout => scout.Place == ScoutPlace.WithTeam && scout.Fate == Fate.None).OrderBy(scout => scout.Points).ToList();
            if (team.Count <= FewestToLeave) return;
            team[0].Place = ScoutPlace.Missing;
            team[0].Until = Time + DaysMissing;
            LostPart = Part;
        }

        private void Doom(Scout<T> scout, Fate fate)
        {
            if (!NobodyDies && scout.Fate == Fate.None) scout.Fate = fate;
        }
    }
}
