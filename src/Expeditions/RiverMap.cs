using System;
using System.Collections.Generic;
using System.Linq;

namespace BeaverExpeditions
{
    /// <summary>
    /// What the whole town knows about the river: places, camps, which events come next. Shared by all scout buildings. Nothing of the game is in here;
    /// <see cref="RiverLog"/> saves it.
    /// </summary>
    public class RiverMap : IRiver
    {
        private const double CityEarly = .35;
        private const int PlacesBeforeCity = 6;

        private const double CampSupplies = 2;
        private const double CampNewsChance = .125;

        private readonly Random _random = new Random();

        public RiverMap(RiverBook book) => Book = book;

        public RiverBook Book { get; }

        /// <summary>Chosen once for each game, so the events favour other answers in the next one.</summary>
        public int Seed { get; set; }

        /// <summary>The numbers of the places on the map.</summary>
        public HashSet<int> Found { get; } = new HashSet<int>();

        /// <summary>The day of the last visit to the camps of each part.</summary>
        public Dictionary<int, double> Camps { get; } = new Dictionary<int, double>();

        /// <summary>Camps that have more or less to give than usual, until the next visit: -1 or 1.</summary>
        public Dictionary<int, int> CampMoods { get; } = new Dictionary<int, int>();

        /// <summary>The day on which the road of each part was finished.</summary>
        public Dictionary<int, double> Roads { get; } = new Dictionary<int, double>();

        /// <summary>Events of each part that were not met yet, in the order in which they come.</summary>
        public Dictionary<int, List<int>> Coming { get; } = new Dictionary<int, List<int>>();

        public virtual double Today { get; set; }

        public RiverEvent Event(int index) => Book.Events[index];

        public int DrawEvent(int part)
        {
            if (!Coming.TryGetValue(part, out var coming) || coming.Count == 0)
            {
                coming = Enumerable.Range(0, Book.Events.Count).Where(index => Book.Events[index].Part == part).OrderBy(_ => Random()).ToList();
                Coming[part] = coming;
            }

            var next = coming[coming.Count - 1];
            coming.RemoveAt(coming.Count - 1);
            return next;
        }

        public int DrawPerson(int part)
        {
            var people = Enumerable.Range(0, Book.People.Count).Where(index => Book.People[index] == part).ToList();
            return people.Count == 0 ? -1 : people[(int)(Random() * people.Count)];
        }

        public int DrawPlace(int part, bool atTheEnd, IReadOnlyList<int> alreadySeen)
        {
            var left = InPart(part).Where(index => !Found.Contains(index) && !alreadySeen.Contains(index) && Book.Places[index].Kind != PlaceKind.Goal &&
                                                   (Book.Places[index].Kind != PlaceKind.City || atTheEnd)).ToList();
            if (left.Count == 0) return -1;
            var city = left.FindIndex(index => Book.Places[index].Kind == PlaceKind.City);
            if (city >= 0 && (left.Count < PlacesBeforeCity || Random() < CityEarly)) return left[city];
            return left[(int)(Random() * left.Count)];
        }

        public double Known(int part) => InPart(part).Count(Found.Contains) / (double)RiverRules.PlacesPerLevel;

        public double Nature(int theEvent) => RiverRules.Nature(theEvent, Seed);

        public bool CampIsOpen(int part) => Camps.TryGetValue(part, out var visited) && Today - visited <= (HasRoad(part) ? RiverRules.CampDaysWithRoad : RiverRules.CampDays);

        public bool HasRoad(int part) => Roads.ContainsKey(part);

        /// <summary>Wakes a quiet camp too. Does nothing where no camp was found yet.</summary>
        public CampHelp VisitCamp(int part)
        {
            if (!Camps.ContainsKey(part)) return default;
            var isOpen = CampIsOpen(part);
            Camps[part] = Today;
            if (!isOpen) return default;
            CampMoods.TryGetValue(part, out var mood);
            CampMoods.Remove(part);
            return mood switch
            {
                < 0 => new CampHelp(CampSupplies / 2, 0),
                > 0 => new CampHelp(CampSupplies * 2, 99, 1),
                _ => new CampHelp(CampSupplies, 1)
            };
        }

        public static int PartOf(double position) => Expedition<object>.PartAt(position);

        /// <summary>
        /// News from the camp of this part, or -1 on most days. A camp has something to tell about once in eight days. What needs a missing scout
        /// comes only when somebody is missing. The changes to the camp itself are made here, the rest is the caller's.
        /// </summary>
        public int CampNews(int part, bool somebodyIsMissing, bool forSure = false)
        {
            if (!CampIsOpen(part) || !forSure && Random() >= CampNewsChance) return -1;
            var possible = Enumerable.Range(0, Book.CampNews.Count).Where(index =>
                Book.CampNews[index].Effects.All(effect => effect.Key != 'c' || somebodyIsMissing) && (Book.CampNews[index].Effects.All(effect => effect.Key != 'n') || Known(part) < .7)).ToList();
            var news = possible[(int)(Random() * possible.Count)];
            foreach (var effect in Book.CampNews[news].Effects)
            {
                switch (effect.Key)
                {
                    case 'o':
                        Camps[part] += effect.Value;
                        break;
                    case 'u':
                        Camps[part] = Math.Min(Camps[part], Today - (HasRoad(part) ? RiverRules.CampDaysWithRoad : RiverRules.CampDays) + effect.Value - (effect.Value > 0 ? 0 : .01));
                        break;
                    case 'w':
                        CampMoods[part] = 1;
                        break;
                    case 'h':
                        CampMoods[part] = -1;
                        break;
                }
            }

            return news;
        }

        /// <summary>A place of this kind that is on the map, or -1.</summary>
        public int FoundIn(int part, PlaceKind kind) => InPart(part).Where(index => Book.Places[index].Kind == kind && Found.Contains(index)).DefaultIfEmpty(-1).First();

        /// <summary>Whoever can give supplies near a team: the city or camp of a part, a city first. Returns -1 if there is none.</summary>
        public int Supplier(int near, bool toGoOn)
        {
            var helper = -1;
            foreach (var part in Enumerable.Range(1, RiverRules.Levels).OrderBy(part => Math.Abs(part - near)))
            {
                if (toGoOn ? Math.Abs(part - near) > 1 : part > near) continue;
                helper = FoundIn(part, PlaceKind.City);
                if (helper < 0) helper = FoundIn(part, PlaceKind.Camp);
                if (helper >= 0) break;
            }

            return helper;
        }

        /// <summary>The camp that can look for a lost team, or -1.</summary>
        public int NearestCamp(int near) => Camps.Keys.OrderBy(part => Math.Abs(part - near)).Select(part => FoundIn(part, PlaceKind.Camp)).DefaultIfEmpty(-1).First();

        public virtual double Random() => _random.NextDouble();

        /// <summary>Puts places on the map. Returns the new ones, with the goal of a part when all its other places are there.</summary>
        public List<int> Reveal(IEnumerable<int> places)
        {
            var added = new List<int>();
            foreach (var place in places)
            {
                if (!Found.Add(place)) continue;
                added.Add(place);
                var part = Book.Places[place].Part;
                if (Book.Places[place].Kind == PlaceKind.Camp) Camps[part] = Today;
                var left = InPart(part).Where(index => !Found.Contains(index)).ToList();
                if (left.Count != 1 || Book.Places[left[0]].Kind != PlaceKind.Goal) continue;
                Found.Add(left[0]);
                added.Add(left[0]);
            }

            return added;
        }

        public IEnumerable<int> InPart(int part) => Enumerable.Range(0, Book.Places.Count).Where(index => Book.Places[index].Part == part);
    }
}
