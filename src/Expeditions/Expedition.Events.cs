using System;
using System.Collections.Generic;
using System.Linq;

namespace BeaverExpeditions
{
    /// <summary>Events, the letters about them, and what comes of the answers.</summary>
    public sealed partial class Expedition<T>
    {
        public const double AnswerDays = 3;
        private const int MostEvents = 9;
        private const int BadResult = 3;
        private const int RunnerTitle = 2;
        private const int SurveyTitle = 5;
        private const double RunnerSpeed = 2;
        private const double LanternSpeed = 3; // with a lantern a runner also walks at night
        private const double DeepRunner = 1.6; // how much longer it takes without open camps on the way

        public int EventsMet { get; set; }
        public LetterState Letter { get; set; }

        /// <summary>The event that waits for a decision.</summary>
        public News Open { get; set; }

        /// <summary>When the team stops waiting for an answer.</summary>
        public double DecideAt { get; set; }

        /// <summary>1 or 2 after the player's answer.</summary>
        public int Answer { get; set; }

        /// <summary>What nobody at home knows yet.</summary>
        public List<News> Untold { get; } = new List<News>();

        /// <summary>What the player was last told about them.</summary>
        public Report LastReport { get; set; }

        /// <summary>What stands in the letter that is on its way.</summary>
        public Report Waiting { get; set; }

        /// <summary>The day on which the last letter came home.</summary>
        public double LastLetter { get; set; }

        /// <summary>After an answer somebody has to carry it to the team.</summary>
        public bool WaitsForCarrier => HasLeft && Letter == LetterState.Answered && _scouts.All(scout => scout.Place != ScoutPlace.CarryingAnswer);

        public void Reply(int choice)
        {
            if (Letter != LetterState.Unread) return;
            Answer = choice;
            Letter = LetterState.Answered;
        }

        /// <summary>This beaver, from the team or fresh, leaves home with the answer.</summary>
        public void CarryAnswer(T beaver, double points, double now)
        {
            if (!WaitsForCarrier) return;
            var scout = Find(beaver);
            if (scout == null) _scouts.Add(scout = new Scout<T>(beaver, points));
            scout.Place = ScoutPlace.CarryingAnswer;
            scout.Until = now + RunnerDays(scout);
        }

        /// <summary>The state that the hidden chances of the open event look at.</summary>
        public double[] ChancesOf(News news, int choice)
        {
            var theEvent = _river.Event(news.Event);
            var away = _scouts.Where(IsOnTheRoad).ToList();
            var team = new TeamState
            {
                Titles = away.Select(scout => scout.Title).ToList(), SupplyDays = DaysOfSupplies(), DaysHome = DaysHome, Letters = Letters,
                Bundles = Bundles, Hurt = Hurting, Known = _river.Known(theEvent.Part), HasMedicine = Medicine > 0
            };
            return RiverRules.Chances(team, theEvent.Part, Level, theEvent.Choices[choice].HelpingTitle, choice == 1, _river.Nature(news.Event),
                BookNow == TripBook.None ? RiverRules.Harder(Level) : 0);
        }

        /// <summary>The player knows now what the last letter says, or what the team told at home.</summary>
        public void Tell()
        {
            LastReport = Waiting ?? MakeReport();
            LastLetter = Time;
            Waiting = null;
        }

        private Report MakeReport() => new Report
        {
            Day = Time, DaysHome = DaysHome, SupplyDays = DaysOfSupplies(), Position = Position, Letters = Letters, Hurt = Hurting, Scouts = Away, Missing = Missing,
            BookIsWhole = Book == TripBook.Whole
        };

        private void MoveRunners(List<TripEvent> happened)
        {
            foreach (var scout in _scouts)
            {
                if (scout.Place != ScoutPlace.CarryingLetter && scout.Place != ScoutPlace.CarryingAnswer || Time < scout.Until) continue;
                if (scout.Place == ScoutPlace.CarryingLetter)
                {
                    scout.Place = ScoutPlace.Home;
                    if (Letter == LetterState.OnItsWay) Letter = LetterState.Unread;
                    if (BookNow != TripBook.OldRules) DiscoverOne(); // on the map that they drew into the letter
                    happened.Add(TripEvent.LetterArrived); // the caller reads the report, then calls Tell
                }
                else
                {
                    scout.Place = ScoutPlace.WithTeam;
                    if (Letter == LetterState.Answered && Open != null) happened.Add(TripEvent.AnswerArrived);
                }
            }
        }

        /// <summary>While an event is open the team stays where it is, until the answer comes, the time is up, the food runs low or you call them.</summary>
        private bool MayGoOn(List<TripEvent> happened)
        {
            if (happened.Contains(TripEvent.AnswerArrived))
            {
                Resolve(Answer - 1, happened);
                return true;
            }

            var lostRunner = Letter == LetterState.OnItsWay && _scouts.All(scout => scout.Place != ScoutPlace.CarryingLetter);
            var canWait = DaysOfSupplies() > DaysHome + .25 || SupplyPart > 0;
            if (State == TripState.Out && Time < DecideAt && !lostRunner && canWait) return false;
            happened.Add(TripEvent.DecidedAlone);
            Resolve(Bold ? 1 : 0, happened);
            return true;
        }

        private void Meet(List<TripEvent> happened)
        {
            if (++EventsMet > MostEvents) return;
            Open = new News
            {
                Event = _river.DrawEvent(Part), Person = _river.DrawPerson(Part), Weather = (int)(_river.Random() * 3), Roll = _river.Random()
            };
            var team = _scouts.Where(scout => scout.Place == ScoutPlace.WithTeam).ToList();
            if (Letters == 0 || team.Count < FewestToLeave)
            {
                happened.Add(TripEvent.DecidedAlone);
                Resolve(Bold && (Letters > 0 || BookNow == TripBook.OldRules) ? 1 : 0, happened); // without paper nobody at home would know, so they take care
                return;
            }

            if (team.Any(scout => scout.Title >= SurveyTitle)) Discover(); // a mapmaker puts more into each letter
            Letters--;
            Letter = LetterState.OnItsWay;
            var healthy = team.Where(scout => !scout.Hurt).DefaultIfEmpty(team[team.Count - 1]).ToList();
            var runner = healthy.Where(scout => scout.Title >= RunnerTitle).OrderBy(scout => scout.Title).FirstOrDefault() ?? healthy[healthy.Count - 1];
            runner.Place = ScoutPlace.CarryingLetter;
            runner.Until = Time + RunnerDays(runner);
            DecideAt = Time + 2 * RunnerDays(runner) + AnswerDays;
            Waiting = MakeReport();
            happened.Add(TripEvent.LetterSent);
        }

        private void Resolve(int choice, List<TripEvent> happened)
        {
            var news = Open;
            var theEvent = _river.Event(news.Event);
            news.Choice = choice;
            news.Result = RiverRules.Result(ChancesOf(news, choice), news.Roll);
            if (BookNow == TripBook.Whole && news.Result >= BadResult) LookItUp(news);
            CloseEvent();
            var best = BestTitle;
            var effects = theEvent.Choices[choice].Results[news.Result];
            foreach (var effect in effects) Apply(effect.Key, effect.Value, theEvent.Part);
            WoundMore(theEvent.Part, news.Result, choice == 1, effects);
            if (BookNow >= TripBook.Whole && _river.Random() < RiverRules.SignChance(Level)) DiscoverOne();
            foreach (var scout in _scouts.Where(IsOnTheRoad))
            {
                Learn(scout, RiverRules.PointsForEvent(theEvent.Part, news.Result, Level, best, scout.Title));
            }

            Untold.Add(news);
            happened.Add(TripEvent.Resolved);
        }

        /// <summary>The book knows what to do. It gets wet, torn or eaten on the way, and only the old signs in it stay readable.</summary>
        private void LookItUp(News news)
        {
            news.Result--;
            news.BookHelped = true;
            Book = TripBook.Worn;
        }

        private void CloseEvent()
        {
            Open = null;
            Letter = LetterState.None;
            Answer = 0;
            foreach (var scout in _scouts.Where(scout => scout.Place == ScoutPlace.CarryingAnswer)) scout.Until = Math.Min(scout.Until, Time);
        }

        private void Apply(char what, double amount, int part)
        {
            var mouths = Math.Max(1, Away);
            switch (what)
            {
                case 'f':
                    var food = amount * RiverRules.Unit('f', part);
                    AddDays(food / (mouths * _way.FoodPerDay), food > 0); // where there is food there is water
                    break;
                case 'w':
                    if (amount > 0) AddDays(amount * .3, true);
                    else Water = Math.Max(0, Water + (int)Math.Round(amount * .3 * mouths * RiverRules.WaterPerDay));
                    break;
                case 'd':
                    if (amount > 0) HeldUntil = Math.Max(Time, HeldUntil) + amount;
                    else Ahead -= amount;
                    break;
                case 'r':
                    Letters = Math.Max(0, Letters + (int)amount);
                    break;
                case 'a':
                    Medicine = Math.Max(0, Medicine + (int)Math.Round(amount * RiverRules.Unit('a', part)));
                    break;
                case 'n':
                    for (var count = 0; count < Math.Min(2, amount); count++) Discover();
                    break;
                case 'h':
                    for (var count = 0; count < amount; count++) Wound();
                    break;
                case 'x':
                    LoseSight();
                    break;
                default:
                    Finds.TryGetValue(what, out var before);
                    Finds[what] = before + ("kbq".IndexOf(what) >= 0 ? amount : amount * RiverRules.Unit(what, part));
                    break;
            }
        }

        /// <summary>A little more than the packs hold is fine for what they find on the way.</summary>
        private void AddDays(double days, bool withWater)
        {
            const double more = 4;
            var mouths = Math.Max(1, Away);
            var mostFood = Math.Max(Food, (MostDays + more) * mouths * _way.FoodPerDay);
            Food = (int)Math.Round(Math.Max(0, Math.Min(mostFood, Food + days * mouths * _way.FoodPerDay)));
            if (!withWater) return;
            var mostWater = Math.Max(Water, (MostDays + more) * mouths * RiverRules.WaterPerDay);
            Water = (int)Math.Round(Math.Min(mostWater, Water + days * mouths * RiverRules.WaterPerDay));
        }

        private double RunnerDays(Scout<T> scout)
        {
            var part = Part;
            var isDeep = part > 4 && !_river.HasRoad(part) && !_river.CampIsOpen(part - 1) && !_river.CampIsOpen(part - 2) && !_river.CampIsOpen(part - 3);
            var hasLantern = scout.Title >= RunnerTitle || Bundles.Any(title => title >= RunnerTitle);
            return Math.Max(.2, DaysHome / (hasLantern ? LanternSpeed : RunnerSpeed) * (isDeep ? DeepRunner : 1));
        }
    }
}
