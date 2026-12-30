using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using BeaverKit;
using Timberborn.Characters;
using Timberborn.MortalSystem;
using UnityEngine;

namespace BeaverExpeditions
{
    /// <summary>What a trip tells the town, and what the team brings home.</summary>
    public sealed partial class ScoutPost
    {
        private readonly HashSet<Character> _away = new HashSet<Character>();

        private void Handle(TripEvent what)
        {
            Log($"{what}: at {N(Trip.Position)}, {N(Trip.DaysHome)} days from home, {Trip.Food} food, {Trip.Water} water, {Trip.Away} away, {Trip.Missing} missing");
            switch (what)
            {
                case TripEvent.GaveUp:
                    Warn("GaveUp");
                    EndTrip();
                    break;
                case TripEvent.LetterArrived:
                    HealAtHome();
                    ReadNews();
                    Notify(Trip.Letter == LetterState.Unread ? "LetterArrived" : "LetterLate");
                    break;
                case TripEvent.Resolved:
                    var news = Trip.Untold[Trip.Untold.Count - 1];
                    Log($"event {_log.EventId(news.Event)}, choice {news.Choice + 1}, result {news.Result + 1} of 5{(news.BookHelped ? " thanks to the book" : string.Empty)}, nature {N(_log.Nature(news.Event))}, chances " +
                        string.Join("/", Trip.ChancesOf(news, news.Choice).Select(chance => Math.Round(chance * 100))));
                    break;
                case TripEvent.HelpCame:
                    if (Trip.State != TripState.Searching) ReadNews();
                    Notify("HelpCame");
                    break;
                case TripEvent.CameHome:
                    ComeHome();
                    break;
                case TripEvent.NobodyLeft:
                    Warn(Trip.Missing > 0 ? "OnlyMissingLeft" : "NobodyLeft");
                    SearchOrEnd();
                    break;
                case TripEvent.SearchOver:
                    WriteRecords(Trip.Scouts);
                    HealAtHome();
                    Notify("SearchOver");
                    EndTrip();
                    break;
            }
        }

        private void ComeHome()
        {
            foreach (var scout in Trip.Scouts.Where(Expedition<Character>.IsOnTheRoad)) scout.Place = ScoutPlace.Home;
            HealAtHome();
            if (Trip.WasRescued) LoseHalf();
            ReadNews();
            WriteRecords(Trip.Scouts.Where(scout => scout.Place == ScoutPlace.Home));
            var travelFood = HasTravelFood ? Math.Min(Trip.TravelFood, Trip.Food) : 0; // the mod that made it may be gone
            if (travelFood > 0) Unpack(Spec.TravelFood, travelFood);
            Unpack(Spec.Food, Trip.Food - travelFood);
            Unpack(Spec.Water, Trip.Water);
            Unpack(Spec.Letter, Trip.Letters);
            Unpack(Spec.Medicine, Trip.Medicine);
            if (Trip.Book == TripBook.Whole) Unpack(Spec.Book, 1);
            var worn = 0;
            foreach (var title in Trip.Bundles)
            {
                if (_log.Random() < RiverRules.BundleLasts) Unpack(Spec.Bundles[title - 1], 1);
                else worn++;
            }

            foreach (var find in Trip.Finds) Bring(find.Key, Mathf.RoundToInt((float)find.Value));
            _log.CountTrip(Number);
            Notify(Trip.WasRescued ? "CameHomeRescued" : "CameHome");
            Log($"home after {N(Now - Trip.LeftOn)} days with {string.Join(", ", Trip.Finds.Select(find => find.Key + N(find.Value)))}, {worn} bundles worn out, book {Trip.Book}, rescued {Trip.WasRescued}");
            SearchOrEnd();
        }

        private void SearchOrEnd()
        {
            if (Trip.Missing > 0) Trip.StartSearch();
            else EndTrip();
        }

        /// <summary>The price of a rescue: half of the goods, the points and the new map.</summary>
        private void LoseHalf()
        {
            foreach (var find in Trip.Finds.Where(find => find.Value > 0).ToList()) Trip.Finds[find.Key] = Math.Floor(find.Value / 2);
            Trip.PlacesSeen.RemoveAll(_ => _log.Random() < .5);
            Trip.HalvePoints();
        }

        private void Bring(char what, int amount)
        {
            if (what == 'q')
            {
                _log.Trust += amount;
                return;
            }

            if (amount <= 0) return; // they used up more planks or gears than they found
            switch (what)
            {
                case 's':
                    _science.AddPoints(amount);
                    break;
                case 'k':
                    _log.Keepsakes += amount;
                    break;
                case 'b':
                    _homecoming.Welcome(this, amount, 0);
                    break;
                default:
                    Unpack(Homecoming.GoodOf(what), amount);
                    break;
            }
        }

        /// <summary>Goods and beavers that a camp sends. They come to this building.</summary>
        public void Receive(char what, int amount) => Bring(what, amount);

        public void ReceiveGood(string good, int amount) => Unpack(good, amount);

        /// <summary>Puts what they told on the map and into the journal.</summary>
        private void ReadNews()
        {
            foreach (var news in Trip.Untold) _log.Write(news);
            var added = _log.Reveal(Trip.PlacesSeen);
            foreach (var place in added) _log.WritePlace(place);
            _log.CountPlaces(Number, added.Count);
            Trip.Untold.Clear();
            Trip.PlacesSeen.Clear();
            Trip.Tell();
        }

        private void HealAtHome()
        {
            foreach (var scout in Trip.Scouts.Where(scout => scout.Hurt && scout.Place == ScoutPlace.Home && scout.Beaver))
            {
                scout.Hurt = false;
                _needs.Hurt(scout.Beaver);
            }
        }

        private void WriteRecords(IEnumerable<Scout<Character>> scouts)
        {
            foreach (var scout in scouts.Where(scout => scout.Beaver && scout.Beaver.Alive).ToList())
            {
                var record = Record(scout.Beaver);
                Trip.LearnFromBook(scout);
                record.AddTrip(scout.Points, (float)Math.Max(0, Now - Trip.LeftOn), Trip.Level);
                _log.Remember(scout.Beaver.FirstName, record);
            }
        }

        /// <summary>
        /// Those who die out there: of what happened on the trip, or because the game says it is time, as for old age. The body stays there too: left in
        /// the building, it would lie at the door after the next load.
        /// </summary>
        private void DieAway()
        {
            foreach (var scout in Trip.Scouts.Where(scout => scout.Fate != Fate.None || IsGone(scout) && scout.Beaver.GetComponent<Mortal>().IsTimeToDie).ToList())
            {
                var beaver = scout.Beaver;
                var why = scout.Fate != Fate.None ? scout.Fate.ToString() : beaver.GetComponent<Mortal>().ShouldDiePublicly ? "Illness" : "OldAge";
                Log($"{beaver.FirstName} dies on the trip: {why}");
                WriteRecords(new[] { scout }); // the family book tells of the last trip too, also of a newcomer
                Life.DieAway(beaver, string.Format(CultureInfo.InvariantCulture, _loc.T("BeaverExpeditions.Fate." + why), beaver.FirstName));
                Lose(beaver);
            }
        }

        /// <summary>Tells the other mods who is out there, so that they leave these beavers alone, and who is back.</summary>
        private void MarkAway()
        {
            foreach (var scout in Trip.Scouts)
            {
                if (IsGone(scout) && scout.Beaver && _away.Add(scout.Beaver) && !Life.SendAway(scout.Beaver, Homecoming.River, this)) Log(scout.Beaver.FirstName + " is away with another mod too");
            }

            if (_away.Count == 0) return;
            foreach (var beaver in _away.Where(beaver => !beaver || !(Trip.Find(beaver) is { } scout) || !IsGone(scout)).ToList())
            {
                _away.Remove(beaver);
                if (beaver) Life.BringBack(beaver, Homecoming.River);
            }
        }

        private bool IsGone(Scout<Character> scout) => (Trip.HasLeft || Trip.State == TripState.Searching) && Expedition<Character>.IsAway(scout);

        private void Lose(Character beaver)
        {
            Trip.Lose(beaver);
            if (Trip.State != TripState.Gathering) _log.CountLost(Number);
            Log("a scout is gone, " + Trip.Scouts.Count + " left");
        }

        private void Notify(string key) => _notifications.SendNotification(_loc.T("BeaverExpeditions." + key));

        private void Warn(string key) => _notifications.SendWarningNotification(_loc.T("BeaverExpeditions." + key));
    }
}
