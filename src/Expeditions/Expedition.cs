using System;
using System.Collections.Generic;
using System.Linq;

namespace BeaverExpeditions
{
    /// <summary>
    /// One trip up the river, without anything of the game: who is where, how far away, what is left to eat, the letter and what they found. All times
    /// are days. A trip has no fixed end: it ends when the supplies last only for the way back, when too many are hurt, or when the player calls.
    /// Events and letters are in Expedition.Events.cs, hunger, wounds and help in Expedition.Danger.cs.
    /// </summary>
    public sealed partial class Expedition<T> where T : class
    {
        public const double GatherDays = 8.0 / 24;
        private const int FewestToLeave = 2;
        private const double HungrySpeed = .6;
        private const double AtOnce = 1e-9;

        private readonly IRiver _river;
        private readonly FactionWay _way;
        private readonly List<Scout<T>> _scouts = new List<Scout<T>>();

        public Expedition(IRiver river, FactionWay way)
        {
            _river = river;
            _way = way;
        }

        public IReadOnlyList<Scout<T>> Scouts => _scouts;
        public TripState State { get; set; }
        public int Level { get; set; } = 1;

        /// <summary>The standing order: what the team does when it can't ask.</summary>
        public bool Bold { get; set; }

        /// <summary>Until when the trip is worked out.</summary>
        public double Time { get; set; }

        public double GatheringSince { get; set; }
        public double LeftOn { get; set; }

        /// <summary>In parts of the river: 0 is home, 1 the end of the first part.</summary>
        public double Position { get; set; }

        public int Food { get; set; }

        /// <summary>How much travel food they left with. What they find or get on the way is eaten first, so no more than this comes home of it.</summary>
        public int TravelFood { get; set; }

        public int Water { get; set; }
        public int Letters { get; set; }
        public int Medicine { get; set; }

        /// <summary>The title of each bundle.</summary>
        public List<int> Bundles { get; } = new List<int>();

        public TripBook Book { get; set; }

        /// <summary>Most days of food that fit into the packs.</summary>
        public double MostDays { get; set; }

        /// <summary>What those who left were born with. 0 without Beaver Library.</summary>
        public TeamGifts Gifts { get; set; }

        /// <summary>The science that was paid.</summary>
        public int Price { get; set; }

        /// <summary>Until when something holds the team up.</summary>
        public double HeldUntil { get; set; }

        /// <summary>Days of walking still to win back, from short cuts.</summary>
        public double Ahead { get; set; }

        /// <summary>Whole days spent at the end of the trip, and when the next one is over.</summary>
        public int DaysThere { get; set; }

        public double NextDay { get; set; }

        /// <summary>When wounds, hunger and luck are looked at again.</summary>
        public double NextNight { get; set; }

        public List<int> PlacesSeen { get; } = new List<int>();

        /// <summary>By the letter of the event list: g gears, p planks, m metal, s science, k keepsakes, b beavers, q trust.</summary>
        public Dictionary<char, double> Finds { get; } = new Dictionary<char, double>();

        public bool IsRunning => State != TripState.None;
        public bool HasLeft => State == TripState.Out || State == TripState.WayHome;

        /// <summary>The scouts who are neither at home nor missing.</summary>
        public int Away => _scouts.Count(IsOnTheRoad);

        public int Missing => _scouts.Count(scout => scout.Place == ScoutPlace.Missing);

        public int BestTitle => _scouts.Where(IsOnTheRoad).Select(scout => scout.Title).DefaultIfEmpty().Max();

        public double DaysHome => RiverRules.DaysBetween(_way, 0, Position, _river.Known, _river.HasRoad);

        public int Part => PartAt(Position);

        private int Hurting => _scouts.Count(scout => scout.Hurt && IsOnTheRoad(scout));

        /// <summary>The caller keeps this beaver out of sight.</summary>
        public static bool IsAway(Scout<T> scout) => scout.Place != ScoutPlace.Home;

        public static bool IsOnTheRoad(Scout<T> scout) => scout.Place != ScoutPlace.Home && scout.Place != ScoutPlace.Missing;

        public static int PartAt(double position) => Math.Max(1, Math.Min(RiverRules.Levels, (int)Math.Ceiling(position - AtOnce)));

        public Scout<T> Find(T beaver)
        {
            foreach (var scout in _scouts)
            {
                if (ReferenceEquals(scout.Beaver, beaver)) return scout;
            }

            return null;
        }

        /// <summary>How long food and water last for everybody who is away.</summary>
        public double DaysOfSupplies()
        {
            var mouths = Math.Max(1, Away);
            return Math.Min(Food / (mouths * _way.FoodPerDay), Water / (mouths * RiverRules.WaterPerDay));
        }

        public void Gather(int level, bool bold, double now)
        {
            if (IsRunning) throw new InvalidOperationException("The team is already gathering or away.");
            End();
            State = TripState.Gathering;
            Level = level;
            Bold = bold;
            GatheringSince = Time = now;
        }

        /// <summary>Puts a beaver on the list of those who go.</summary>
        public void Add(Scout<T> scout) => _scouts.Add(scout);

        /// <summary>Everybody is inside, or waiting longer makes no sense. A trip never leaves without a leader.</summary>
        public bool ReadyToLeave(double now)
        {
            if (State != TripState.Gathering) return false;
            var ready = _scouts.Where(scout => scout.Ready).ToList();
            if (ready.Count == 0 || !IsRescue && ready.Max(scout => scout.Title) < RiverRules.LeaderTitle(Level)) return false;
            return ready.Count == _scouts.Count || ready.Count >= FewestToLeave && now - GatheringSince >= GatherDays;
        }

        /// <summary>Those who did not come in time stay at home.</summary>
        public void Leave(double now, Packs packs)
        {
            _scouts.RemoveAll(scout => !scout.Ready);
            State = TripState.Out;
            Time = LeftOn = now;
            NextNight = now + 1;
            Food = packs.Food;
            TravelFood = packs.TravelFood;
            Water = packs.Water;
            Letters = packs.Letters;
            Medicine = packs.Medicine;
            Bundles.AddRange(packs.Bundles);
            MostDays = packs.MostDays;
            Price = packs.Price;
            Gifts = packs.Gifts;
            Book = packs.Book;
            if (IsRescue) HelpArrives = now + RescueDays();
            Tell();
        }

        public void CallHome()
        {
            if (State == TripState.Gathering) End();
            if (State != TripState.Out || IsRescue) return;
            StartHome();
        }

        /// <summary>Takes a beaver off the list, because it died or is gone.</summary>
        public void Lose(T beaver) => _scouts.RemoveAll(scout => ReferenceEquals(scout.Beaver, beaver));

        /// <summary>Moves the trip on. Returns what happened since the last time.</summary>
        public List<TripEvent> Update(double now)
        {
            var happened = new List<TripEvent>();
            if (State == TripState.Gathering)
            {
                KeepGathering(now, happened);
                return happened;
            }

            var days = now - Time;
            Time = now;
            if (State == TripState.None || days <= 0) return happened;
            GiveUpMissing();
            if (HelpArrives > 0 && Time >= HelpArrives) ArriveWithHelp(happened);
            if (State == TripState.Searching)
            {
                if (Missing == 0) happened.Add(TripEvent.SearchOver); // the caller calls End
                return happened;
            }

            if (Away == 0)
            {
                happened.Add(TripEvent.NobodyLeft); // the caller tells the player, then calls End or StartSearch
                return happened;
            }

            MoveRunners(happened);
            foreach (var scout in _scouts.Where(IsOnTheRoad)) Learn(scout, RiverRules.PointsForDays(Part, days));
            if (Time >= NextNight) PassNight(happened);
            if (IsRescue && State == TripState.Out || StrandedSince > 0) return happened; // the way there is counted in days, and stranded beavers wait
            if (Open != null && !MayGoOn(happened)) return happened;
            if (Time < HeldUntil) return happened;
            if (TakeSupplies()) happened.Add(TripEvent.Supplied);
            if (State == TripState.Out && ShouldTurnBack()) TurnBack(happened);
            if (State == TripState.Out && Position >= Level && !GoesBackForSupplies) LookAround(happened);
            else Walk(days, happened);
            return happened;
        }

        /// <summary>The team is home, but somebody is still missing. Only the missing stay on the list.</summary>
        public void StartSearch()
        {
            _scouts.RemoveAll(scout => scout.Place != ScoutPlace.Missing);
            State = TripState.Searching;
            Open = null;
            Letter = LetterState.None;
            SupplyPart = 0;
            StrandedSince = HungrySince = 0;
        }

        public void End()
        {
            _scouts.Clear();
            State = TripState.None;
            Position = HeldUntil = Ahead = NextDay = NextNight = DecideAt = HungrySince = StrandedSince = HelpArrives = LastLetter = MostDays = TurnedOn = 0;
            Food = TravelFood = Water = Letters = Medicine = DaysThere = EventsMet = Answer = SupplyPart = LostPart = Price = 0;
            SupplyToGoOn = WasRescued = IsRescue = false;
            Gifts = default;
            Book = TripBook.OldRules;
            Letter = LetterState.None;
            Open = null;
            LastReport = Waiting = null;
            Bundles.Clear();
            Untold.Clear();
            PlacesSeen.Clear();
            Finds.Clear();
        }

        private void KeepGathering(double now, List<TripEvent> happened)
        {
            var ready = _scouts.Where(scout => scout.Ready).ToList();
            var hasLeader = IsRescue || ready.Any(scout => scout.Title >= RiverRules.LeaderTitle(Level));
            Time = now;
            if (now - GatheringSince < GatherDays || ready.Count >= FewestToLeave && hasLeader) return;
            End();
            happened.Add(TripEvent.GaveUp);
        }

        private bool ShouldTurnBack()
        {
            if (!Bold && Hurting * 3 >= Away) return true;
            if (SupplyPart > 0) return false;
            var least = DaysHome + RiverRules.DaysToSpare(Bold, Position >= Level);
            return DaysOfSupplies() <= Math.Max(.1, least);
        }

        private void StartHome()
        {
            State = TripState.WayHome;
            NextDay = Time;
            if (TurnedOn <= 0) TurnedOn = Time;
        }

        private void TurnBack(List<TripEvent> happened)
        {
            StartHome();
            happened.Add(TripEvent.TurnedBack);
        }

        /// <summary>At the end of the trip: every second day a new place, every fourth an event.</summary>
        private void LookAround(List<TripEvent> happened)
        {
            if (NextDay <= 0) NextDay = Time + 1;
            if (Time < NextDay) return;
            NextDay = Time + 1;
            DaysThere++;
            if (DaysThere % 2 == 1) Discover();
            if (DaysThere % 4 == 0) Meet(happened);
        }

        private void Walk(double days, List<TripEvent> happened)
        {
            if (State == TripState.WayHome && Time >= NextDay)
            {
                NextDay = Time + 1;
                if (_river.Random() < RiverRules.BadDayChance(Part, Bundles.Count > 0, _river.Known(Part), _river.HasRoad(Part)))
                {
                    HeldUntil = Time + 1;
                    happened.Add(TripEvent.BadDay);
                    return;
                }
            }

            if (Food == 0 || Water == 0) days *= HungrySpeed;
            days *= 1 + Gifts.Stamina;
            var won = Math.Min(Ahead, days);
            Ahead -= won;
            days += won;
            while (days > 0 && Open == null)
            {
                var there = State == TripState.Out && !GoesBackForSupplies;
                var end = there ? Math.Floor(Position) + 1 : Math.Ceiling(Position) - 1;
                var part = (int)(there ? end : end + 1);
                if (!there && Position <= AtOnce) break;
                var stretch = RiverRules.Stretch(_way, part, _river.Known(part), _river.HasRoad(part));
                var needed = Math.Abs(end - Position) * stretch;
                if (needed > days)
                {
                    Position += (there ? days : -days) / stretch;
                    return;
                }

                days -= needed;
                Position = end;
                if (end <= 0) break;
                RestAtCamp((int)end);
                happened.Add(TripEvent.ReachedPart);
                if (TakeSupplies()) happened.Add(TripEvent.Supplied);
                if (!there) continue;
                NextDay = 0;
                if (end >= Level || end > 1 && (int)end % 2 == Level % 2)
                {
                    Discover();
                    Meet(happened);
                }

                if (end >= Level) return;
            }

            if (State != TripState.WayHome || Position > AtOnce) return;
            Position = 0;
            happened.Add(TripEvent.CameHome); // the caller unpacks, then calls End or StartSearch
        }

        private void RestAtCamp(int part)
        {
            var help = _river.VisitCamp(part);
            if (help.Days > 0) Fill(DaysOfSupplies() + help.Days);
            Ahead += help.ShortCut;
            foreach (var hurt in _scouts.Where(scout => scout.Hurt && scout.Place == ScoutPlace.WithTeam).Take(help.Healed)) hurt.Hurt = false;
        }

        private void Discover()
        {
            DiscoverOne();
            if (Gifts.Intelligence > 0 && _river.Random() < Gifts.Intelligence) DiscoverOne(); // bright eyes see more on the same day
        }

        private void DiscoverOne()
        {
            var isBlind = BookNow == TripBook.None && Part == RiverRules.Levels; // the last part is full of old signs
            if (isBlind && _river.Random() < RiverRules.HiddenWithoutBook) return;
            var place = _river.DrawPlace(Part, Part == Level && !isBlind, PlacesSeen);
            if (place >= 0) PlacesSeen.Add(place);
        }

        private void Learn(Scout<T> scout, double points)
        {
            points *= 1 + Gifts.Intelligence;
            scout.Points += points;
            if (BookNow == TripBook.Whole) scout.PointsWithBook += points;
        }

        /// <summary>At home, once: a little more of what this scout learned while the book was whole. After a rescue only half of it.</summary>
        public void LearnFromBook(Scout<T> scout)
        {
            scout.Points += RiverRules.BookPoints * (WasRescued ? .5 : 1) * scout.PointsWithBook;
            scout.PointsWithBook = 0;
        }

        /// <summary>Food and water for so many days, but never more than the packs hold.</summary>
        private void Fill(double days)
        {
            days = Math.Min(days, MostDays);
            Food = Math.Max(Food, (int)Math.Ceiling(days * Away * _way.FoodPerDay - 1e-6));
            Water = Math.Max(Water, (int)Math.Ceiling(days * Away * RiverRules.WaterPerDay - 1e-6));
        }
    }
}
