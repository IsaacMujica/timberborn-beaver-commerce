using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Timberborn.Characters;
using Timberborn.Persistence;
using Timberborn.WorldPersistence;

namespace BeaverExpeditions
{
    /// <summary>Keeps a running trip in the save.</summary>
    internal static class TripStore
    {
        private static readonly PropertyKey<int> StateKey = new PropertyKey<int>("State");
        private static readonly PropertyKey<int> LevelKey = new PropertyKey<int>("Level");
        private static readonly PropertyKey<bool> BoldKey = new PropertyKey<bool>("Bold");
        private static readonly PropertyKey<int> LetterKey = new PropertyKey<int>("Letter");
        private static readonly PropertyKey<int> ScoutsKey = new PropertyKey<int>("Scouts");
        private static readonly ListKey<float> TimesKey = new ListKey<float>("Times");
        private static readonly ListKey<int> CountsKey = new ListKey<int>("Counts");
        private static readonly ListKey<int> BundlesKey = new ListKey<int>("Bundles");
        private static readonly ListKey<string> NewsKey = new ListKey<string>("News");
        private static readonly PropertyKey<string> OpenKey = new PropertyKey<string>("Open");
        private static readonly ListKey<string> PlacesKey = new ListKey<string>("Places");
        private static readonly ListKey<string> FindsKey = new ListKey<string>("Finds");
        private static readonly ListKey<float> ReportKey = new ListKey<float>("Report");
        private static readonly ListKey<float> WaitingKey = new ListKey<float>("Waiting");

        internal static void Save(IObjectSaver saver, Expedition<Character> trip, RiverLog log, ReferenceSerializer references)
        {
            saver.Set(StateKey, (int)trip.State);
            saver.Set(LevelKey, trip.Level);
            saver.Set(BoldKey, trip.Bold);
            saver.Set(LetterKey, (int)trip.Letter);
            saver.Set(TimesKey, new[]
            {
                trip.Time, trip.GatheringSince, trip.LeftOn, trip.Position, trip.HeldUntil, trip.Ahead, trip.NextDay, trip.NextNight, trip.DecideAt, trip.LastLetter, trip.HungrySince,
                trip.StrandedSince, trip.HelpArrives, trip.MostDays, trip.Gifts.Strength, trip.Gifts.Stamina, trip.Gifts.Intelligence, trip.TurnedOn
            }.Select(time => (float)time).ToList());
            saver.Set(CountsKey, new List<int>
            {
                trip.Food, trip.Water, trip.Letters, trip.Medicine, trip.DaysThere, trip.EventsMet, trip.Answer, trip.Price, trip.SupplyPart, trip.LostPart, trip.SupplyToGoOn ? 1 : 0,
                trip.WasRescued ? 1 : 0, trip.IsRescue ? 1 : 0, (int)trip.Book, trip.TravelFood
            });
            saver.Set(BundlesKey, trip.Bundles);
            saver.Set(NewsKey, trip.Untold.Select(news => Text(news, log)).ToList());
            if (trip.Open != null) saver.Set(OpenKey, Text(trip.Open, log));
            saver.Set(PlacesKey, trip.PlacesSeen.Select(log.PlaceId).ToList());
            saver.Set(FindsKey, trip.Finds.Select(find => find.Key + find.Value.ToString("R", CultureInfo.InvariantCulture)).ToList());
            if (trip.LastReport != null) saver.Set(ReportKey, Numbers(trip.LastReport));
            if (trip.Waiting != null) saver.Set(WaitingKey, Numbers(trip.Waiting));
            var scouts = trip.Scouts.Where(scout => scout.Beaver && scout.Beaver.Alive).ToList();
            saver.Set(ScoutsKey, scouts.Count);
            for (var index = 0; index < scouts.Count; index++)
            {
                var scout = scouts[index];
                saver.Set(BeaverKey(index), scout.Beaver, references.Of<Character>());
                saver.Set(FactsKey(index), new List<float> { (float)scout.Points, (int)scout.Place, (float)scout.Until, scout.Hurt ? 1 : 0, scout.Ready ? 1 : 0, (float)scout.PointsBefore, (float)scout.HurtSince, (int)scout.Fate, (float)scout.PointsWithBook });
            }
        }

        /// <summary>Returns how many scouts the save has. A beaver who can't be found is left out.</summary>
        internal static int Load(IObjectLoader loader, Expedition<Character> trip, RiverLog log, ReferenceSerializer references)
        {
            trip.State = (TripState)loader.Get(StateKey);
            trip.Level = loader.Get(LevelKey);
            trip.Bold = loader.Get(BoldKey);
            trip.Letter = (LetterState)loader.Get(LetterKey);
            var times = loader.Get(TimesKey);
            trip.Time = times[0];
            trip.GatheringSince = times[1];
            trip.LeftOn = times[2];
            trip.Position = times[3];
            trip.HeldUntil = times[4];
            trip.Ahead = times[5];
            trip.NextDay = times[6];
            trip.NextNight = times[7];
            trip.DecideAt = times[8];
            trip.LastLetter = times[9];
            trip.HungrySince = times[10];
            trip.StrandedSince = times[11];
            trip.HelpArrives = times[12];
            trip.MostDays = times[13];
            if (times.Count > 16) trip.Gifts = new TeamGifts(times[14], times[15], times[16]); // since version 0.7
            trip.TurnedOn = times.Count > 17 ? times[17] : trip.State == TripState.WayHome ? trip.Time : 0; // since version 0.8
            var counts = loader.Get(CountsKey);
            trip.Food = counts[0];
            trip.Water = counts[1];
            trip.Letters = counts[2];
            trip.Medicine = counts[3];
            trip.DaysThere = counts[4];
            trip.EventsMet = counts[5];
            trip.Answer = counts[6];
            trip.Price = counts[7];
            trip.SupplyPart = counts[8];
            trip.LostPart = counts[9];
            trip.SupplyToGoOn = counts[10] > 0;
            trip.WasRescued = counts[11] > 0;
            trip.IsRescue = counts[12] > 0;
            if (counts.Count > 13) trip.Book = (TripBook)counts[13]; // since version 0.9
            if (counts.Count > 14) trip.TravelFood = counts[14]; // since version 0.10
            trip.Bundles.AddRange(loader.Get(BundlesKey));
            foreach (var text in loader.Get(NewsKey))
            {
                if (TryRead(text, log, out var news)) trip.Untold.Add(news);
            }

            if (loader.Has(OpenKey) && TryRead(loader.Get(OpenKey), log, out var open)) trip.Open = open;
            else trip.Letter = LetterState.None;
            foreach (var id in loader.Get(PlacesKey))
            {
                if (log.TryFindPlace(id, out var place)) trip.PlacesSeen.Add(place);
            }

            foreach (var find in loader.Get(FindsKey)) trip.Finds[find[0]] = double.Parse(find.Substring(1), CultureInfo.InvariantCulture);
            if (loader.Has(ReportKey)) trip.LastReport = ReadReport(loader.Get(ReportKey));
            if (loader.Has(WaitingKey)) trip.Waiting = ReadReport(loader.Get(WaitingKey));
            var scouts = loader.Get(ScoutsKey);
            for (var index = 0; index < scouts; index++)
            {
                if (!loader.GetObsoletable(BeaverKey(index), references.Of<Character>(), out var beaver)) continue;
                var facts = loader.Get(FactsKey(index));
                trip.Add(new Scout<Character>(beaver, facts[0])
                {
                    Place = (ScoutPlace)(int)facts[1], Until = facts[2], Hurt = facts[3] > 0, Ready = facts[4] > 0, PointsBefore = facts[5], HurtSince = facts[6], Fate = (Fate)(int)facts[7],
                    PointsWithBook = facts.Count > 8 ? facts[8] : 0
                });
            }

            return scouts;
        }

        private static string Text(News news, RiverLog log) => string.Join("|", log.EventId(news.Event), news.Choice, news.Result, news.Person, news.Weather,
            news.Roll.ToString("R", CultureInfo.InvariantCulture), news.BookHelped ? 1 : 0);

        private static bool TryRead(string text, RiverLog log, out News news)
        {
            var parts = text.Split('|');
            news = null;
            if (!log.TryFindEvent(parts[0], out var theEvent)) return false;
            var person = int.Parse(parts[3], CultureInfo.InvariantCulture);
            news = new News
            {
                Event = theEvent, Choice = int.Parse(parts[1], CultureInfo.InvariantCulture), Result = int.Parse(parts[2], CultureInfo.InvariantCulture),
                Person = person < log.Book.People.Count ? person : -1, Weather = int.Parse(parts[4], CultureInfo.InvariantCulture),
                Roll = double.Parse(parts[5], CultureInfo.InvariantCulture), BookHelped = parts.Length > 6 && parts[6] == "1"
            };
            return true;
        }

        private static List<float> Numbers(Report report) => new List<float>
        {
            (float)report.Day, (float)report.DaysHome, (float)report.SupplyDays, (float)report.Position, report.Letters, report.Hurt, report.Scouts, report.Missing, report.BookIsWhole ? 1 : 0
        };

        private static Report ReadReport(List<float> numbers) => new Report
        {
            Day = numbers[0], DaysHome = numbers[1], SupplyDays = numbers[2], Position = numbers[3], Letters = (int)numbers[4], Hurt = (int)numbers[5], Scouts = (int)numbers[6],
            Missing = (int)numbers[7], BookIsWhole = numbers.Count > 8 && numbers[8] > 0
        };

        private static PropertyKey<Character> BeaverKey(int index) => new PropertyKey<Character>("Scout" + index);

        private static ListKey<float> FactsKey(int index) => new ListKey<float>("Scout" + index + ".Facts");
    }
}
