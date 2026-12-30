using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using Timberborn.Persistence;
using Timberborn.SingletonSystem;
using Timberborn.TimeSystem;
using Timberborn.WorldPersistence;
using UnityEngine;

namespace BeaverExpeditions
{
    /// <summary>A line of the journal: what came of an event, a place that was found, or news from a camp.</summary>
    public sealed class JournalEntry
    {
        public int Day { get; set; }

        /// <summary>-1 for a place.</summary>
        public int Event { get; set; } = -1;

        public int Choice { get; set; }
        public int Result { get; set; }
        public bool BookHelped { get; set; }
        public int Place { get; set; } = -1;

        /// <summary>News from the camp at this place, or -1.</summary>
        public int CampNews { get; set; } = -1;
    }

    /// <summary>A line of the list of the best scouts.</summary>
    public sealed class FamousScout
    {
        public string Name { get; set; }
        public double Points { get; set; }
        public int Trips { get; set; }
        public int Farthest { get; set; }
    }

    /// <summary>What one team did, also in earlier years.</summary>
    public sealed class TeamRecord
    {
        public int Trips { get; set; }
        public int Places { get; set; }
        public int Lost { get; set; }
    }

    /// <summary>What the town chose at the source of the river.</summary>
    public enum Ending { None, GateOpened, SpringPlanted }

    /// <summary>The river map of this settlement, kept in its save.</summary>
    public sealed class RiverLog : RiverMap, ISaveableSingleton, ILoadableSingleton
    {
        private const int JournalLength = 60;
        private const int ScoutsRemembered = 10;
        private const int MostTeams = 3;
        private const double Favour = 1.1;
        private static readonly SingletonKey LogKey = new SingletonKey("BeaverExpeditions.RiverLog");
        private static readonly PropertyKey<int> SeedKey = new PropertyKey<int>("Seed");
        private static readonly PropertyKey<int> TrustKey = new PropertyKey<int>("Trust");
        private static readonly PropertyKey<int> KeepsakesKey = new PropertyKey<int>("Keepsakes");
        private static readonly PropertyKey<int> TripsKey = new PropertyKey<int>("Trips");
        private static readonly PropertyKey<int> LostKey = new PropertyKey<int>("Lost");
        private static readonly ListKey<string> FoundKey = new ListKey<string>("Found");
        private static readonly ListKey<string> ComingKey = new ListKey<string>("Coming");
        private static readonly ListKey<string> JournalKey = new ListKey<string>("Journal");
        private static readonly ListKey<int> CampPartsKey = new ListKey<int>("CampParts");
        private static readonly ListKey<float> CampDaysKey = new ListKey<float>("CampDays");
        private static readonly ListKey<string> CampMoodsKey = new ListKey<string>("CampMoods");
        private static readonly ListKey<string> RoadsKey = new ListKey<string>("Roads");
        private static readonly ListKey<string> FavoursKey = new ListKey<string>("Favours");
        private static readonly ListKey<string> ScoutsKey = new ListKey<string>("Scouts");
        private static readonly ListKey<string> TeamsKey = new ListKey<string>("Teams");
        private static readonly PropertyKey<bool> HasChosenKey = new PropertyKey<bool>("HasChosen");
        private static readonly ListKey<int> EndingsKey = new ListKey<int>("Endings");
        private static readonly PropertyKey<int> RiversKey = new PropertyKey<int>("Rivers");

        private readonly ISingletonLoader _loader;
        private readonly IDayNightCycle _time;
        private readonly Dictionary<string, int> _eventsById;
        private readonly Dictionary<string, int> _placesById;

        public RiverLog(ISingletonLoader loader, IDayNightCycle time) : base(ReadBook())
        {
            _loader = loader;
            _time = time;
            _eventsById = Book.Events.Select((theEvent, index) => (theEvent.Id, index)).ToDictionary(pair => pair.Id, pair => pair.index);
            _placesById = Book.Places.Select((place, index) => (place.Id, index)).ToDictionary(pair => pair.Id, pair => pair.index);
        }

        public override double Today
        {
            get => _time.PartialDayNumber;
            set => throw new NotSupportedException();
        }

        /// <summary>The newest entry is the last.</summary>
        public List<JournalEntry> Journal { get; } = new List<JournalEntry>();

        /// <summary>What the towns up the river think of us. It makes the contracts of the cities better.</summary>
        public int Trust { get; set; }

        public int Keepsakes { get; set; }
        public int Trips { get; set; }
        public int Lost { get; set; }

        /// <summary>All finished scout buildings.</summary>
        public List<ScoutPost> Posts { get; } = new List<ScoutPost>();

        /// <summary>All finished training yards and road stations.</summary>
        public List<ScoutGym> Gyms { get; } = new List<ScoutGym>();

        public List<RoadStation> Stations { get; } = new List<RoadStation>();

        /// <summary>Camps and cities that get a little more from every deal, by place, and until when. The price of a rescue or a loan.</summary>
        public Dictionary<int, double> Favours { get; } = new Dictionary<int, double>();

        /// <summary>The best first.</summary>
        public List<FamousScout> Scouts { get; } = new List<FamousScout>();

        /// <summary>By the number of the team.</summary>
        public SortedDictionary<int, TeamRecord> Teams { get; } = new SortedDictionary<int, TeamRecord>();

        /// <summary>What the town chose at the source, on this river and on earlier ones. Each choice opens a monument.</summary>
        public HashSet<Ending> Endings { get; } = new HashSet<Ending>();

        /// <summary>The choice for this river is made.</summary>
        public bool HasChosen { get; private set; }

        public bool CanChoose => !HasChosen && FoundIn(RiverRules.Levels, PlaceKind.Goal) >= 0;

        public bool CanStartAgain => HasChosen && Posts.All(post => !post.Trip.IsRunning) && Stations.All(station => station.Part == 0);

        /// <summary>Set by a test button: every open camp has news the next day.</summary>
        public bool TestCampNews { get; set; }

        public event Action<Ending> Chosen;

        /// <summary>How many rivers were drawn from end to end before this one.</summary>
        public int Rivers { get; set; }

        public bool HasRoomForATeam => ExpeditionSettings.ManyTeams || Posts.Count(post => post.Trip.IsRunning) < MostTeams;

        public bool LookoutIsOpen => Book.Places.Select((place, index) => (place, index)).Any(pair =>
            pair.place.Kind == PlaceKind.Camp && pair.place.IsLookout && Found.Contains(pair.index) && CampIsOpen(pair.place.Part));

        public string EventId(int index) => Book.Events[index].Id;

        public bool TryFindEvent(string id, out int index) => _eventsById.TryGetValue(id, out index);

        public string PlaceId(int index) => Book.Places[index].Id;

        public bool TryFindPlace(string id, out int index) => _placesById.TryGetValue(id, out index);

        public void Choose(Ending ending)
        {
            if (!CanChoose) return;
            HasChosen = true;
            Endings.Add(ending);
            Chosen?.Invoke(ending);
        }

        /// <summary>A new river: nothing is known of it, and its events favour other answers. Titles, keepsakes, trust and the lists stay.</summary>
        public void StartAgain()
        {
            if (!CanStartAgain) return;
            HasChosen = false;
            Rivers++;
            Seed = UnityEngine.Random.Range(1, int.MaxValue - 100);
            Found.Clear();
            Coming.Clear();
            Camps.Clear();
            CampMoods.Clear();
            Roads.Clear();
            Favours.Clear();
        }

        public bool HasFavour(int place, double now) => Favours.TryGetValue(place, out var until) && until > now;

        public int WithFavour(int place, int price, double now) => HasFavour(place, now) ? (int)Math.Round(price * Favour) : price;

        /// <summary>Keeps the names of the best, also when they are long gone. A name that comes back counts once.</summary>
        public void Remember(string name, ScoutRecord record)
        {
            Scouts.RemoveAll(scout => scout.Name == name && scout.Points <= record.Points);
            Scouts.Add(new FamousScout { Name = name, Points = record.Points, Trips = record.Trips, Farthest = record.Farthest });
            var best = Scouts.OrderByDescending(scout => scout.Points).Take(ScoutsRemembered).ToList();
            Scouts.Clear();
            Scouts.AddRange(best);
        }

        public void CountTrip(int team)
        {
            Trips++;
            Team(team).Trips++;
        }

        public void CountPlaces(int team, int places) => Team(team).Places += places;

        public void CountLost(int team)
        {
            Lost++;
            Team(team).Lost++;
        }

        public void WriteCampNews(int news, int place) => Write(new JournalEntry { Day = _time.DayNumber, CampNews = news, Place = place });

        public void Write(News news) => Write(new JournalEntry { Day = _time.DayNumber, Event = news.Event, Choice = news.Choice, Result = news.Result, BookHelped = news.BookHelped });

        public void WritePlace(int place) => Write(new JournalEntry { Day = _time.DayNumber, Place = place });

        public void Load()
        {
            if (!_loader.TryGetSingleton(LogKey, out var loader))
            {
                Seed = UnityEngine.Random.Range(1, int.MaxValue - 100);
                return;
            }

            Seed = loader.Get(SeedKey);
            Trust = loader.Get(TrustKey);
            Keepsakes = loader.Get(KeepsakesKey);
            Trips = loader.Get(TripsKey);
            Lost = loader.Get(LostKey);
            foreach (var id in loader.Get(FoundKey))
            {
                if (TryFindPlace(id, out var place)) Found.Add(place);
            }

            foreach (var id in loader.Get(ComingKey))
            {
                if (!TryFindEvent(id, out var coming)) continue;
                var part = Book.Events[coming].Part;
                if (!Coming.TryGetValue(part, out var list)) Coming[part] = list = new List<int>();
                list.Add(coming);
            }

            var parts = loader.Get(CampPartsKey);
            var days = loader.Get(CampDaysKey);
            for (var index = 0; index < parts.Count; index++) Camps[parts[index]] = days[index];
            foreach (var line in loader.Get(JournalKey)) ReadEntry(line);
            if (!loader.Has(RoadsKey)) return; // from the first test version
            foreach (var (part, mood) in Pairs(loader.Get(CampMoodsKey))) CampMoods[part] = (int)mood;
            foreach (var (part, day) in Pairs(loader.Get(RoadsKey))) Roads[part] = day;
            foreach (var (place, day) in Pairs(loader.Get(FavoursKey))) Favours[place - 1] = day;
            foreach (var line in loader.Get(ScoutsKey))
            {
                var facts = line.Split('|');
                Scouts.Add(new FamousScout { Points = Number(facts[0]), Trips = (int)Number(facts[1]), Farthest = (int)Number(facts[2]), Name = string.Join("|", facts.Skip(3)) });
            }

            foreach (var line in loader.Get(TeamsKey))
            {
                var facts = line.Split('|');
                Teams[(int)Number(facts[0])] = new TeamRecord { Trips = (int)Number(facts[1]), Places = (int)Number(facts[2]), Lost = (int)Number(facts[3]) };
            }

            HasChosen = loader.Get(HasChosenKey);
            foreach (var ending in loader.Get(EndingsKey)) Endings.Add((Ending)ending);
            Rivers = loader.Get(RiversKey);
        }

        public void Save(ISingletonSaver singletonSaver)
        {
            var saver = singletonSaver.GetSingleton(LogKey);
            saver.Set(SeedKey, Seed);
            saver.Set(TrustKey, Trust);
            saver.Set(KeepsakesKey, Keepsakes);
            saver.Set(TripsKey, Trips);
            saver.Set(LostKey, Lost);
            saver.Set(FoundKey, Found.Select(PlaceId).ToList());
            saver.Set(ComingKey, Coming.Values.SelectMany(list => list).Select(EventId).ToList());
            saver.Set(CampPartsKey, Camps.Keys.ToList());
            saver.Set(CampDaysKey, Camps.Values.Select(day => (float)day).ToList());
            saver.Set(JournalKey, Journal.Select(Text).ToList());
            saver.Set(CampMoodsKey, CampMoods.Select(pair => Text(pair.Key, pair.Value)).ToList());
            saver.Set(RoadsKey, Roads.Select(pair => Text(pair.Key, pair.Value)).ToList());
            saver.Set(FavoursKey, Favours.Select(pair => Text(pair.Key + 1, pair.Value)).ToList());
            saver.Set(ScoutsKey, Scouts.Select(scout => Text(scout.Points, scout.Trips, scout.Farthest) + "|" + scout.Name).ToList());
            saver.Set(TeamsKey, Teams.Select(pair => Text(pair.Key, pair.Value.Trips, pair.Value.Places, pair.Value.Lost)).ToList());
            saver.Set(HasChosenKey, HasChosen);
            saver.Set(EndingsKey, Endings.Select(ending => (int)ending).ToList());
            saver.Set(RiversKey, Rivers);
        }

        private static string Text(params double[] numbers) => string.Join("|", numbers.Select(number => number.ToString("R", CultureInfo.InvariantCulture)));

        private static double Number(string text) => double.Parse(text, CultureInfo.InvariantCulture);

        private static IEnumerable<(int, double)> Pairs(IEnumerable<string> lines) => lines.Select(line => line.Split('|')).Select(parts => ((int)Number(parts[0]), Number(parts[1])));

        private string Text(JournalEntry entry)
        {
            if (entry.CampNews >= 0) return $"{entry.Day}|{PlaceId(entry.Place)}|{entry.CampNews}";
            return entry.Event < 0 ? $"{entry.Day}|{PlaceId(entry.Place)}" : $"{entry.Day}|{EventId(entry.Event)}|{entry.Choice}|{entry.Result}{(entry.BookHelped ? "|1" : string.Empty)}";
        }

        private TeamRecord Team(int number)
        {
            if (!Teams.TryGetValue(number, out var team)) Teams[number] = team = new TeamRecord();
            return team;
        }

        private void Write(JournalEntry entry)
        {
            Journal.Add(entry);
            if (Journal.Count > JournalLength) Journal.RemoveAt(0);
        }

        private void ReadEntry(string line)
        {
            var parts = line.Split('|');
            if (parts.Length == 2 && TryFindPlace(parts[1], out var place)) Journal.Add(new JournalEntry { Day = int.Parse(parts[0]), Place = place });
            if (parts.Length == 3 && TryFindPlace(parts[1], out var camp)) Journal.Add(new JournalEntry { Day = int.Parse(parts[0]), Place = camp, CampNews = int.Parse(parts[2]) });
            if (parts.Length >= 4 && TryFindEvent(parts[1], out var theEvent))
            {
                Journal.Add(new JournalEntry { Day = int.Parse(parts[0]), Event = theEvent, Choice = int.Parse(parts[2]), Result = int.Parse(parts[3]), BookHelped = parts.Length > 4 });
            }
        }

        private static RiverBook ReadBook()
        {
            using var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("River.txt");
            using var reader = new StreamReader(stream ?? throw new FileNotFoundException("River.txt is not in the DLL"));
            return RiverBook.Read(reader);
        }
    }
}
