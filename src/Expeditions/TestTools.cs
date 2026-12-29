using System;
using System.Linq;
using Timberborn.Characters;
using Timberborn.InventorySystem;
using Timberborn.WorkSystem;

namespace BeaverExpeditions
{
    /// <summary>Buttons that shorten a test in the game. They only show with the separate test mod.</summary>
    internal static class TestTools
    {
        internal static readonly (string Key, Action<ScoutPost, RiverLog> Action, bool Away)[] All =
        {
            ("Test.Train", (post, _) => Train(post), false),
            ("Test.Fill", (post, _) => Fill(post), false),
            ("Test.Map", (_, log) => DrawMap(log), false),
            ("Test.Camps", (_, log) => log.TestCampNews = true, false),
            ("Test.Part", (post, _) => post.Trip.TestMove(), true),
            ("Test.Missing", (post, _) => post.Trip.TestLoseSight(), true),
            ("Test.Hungry", (post, _) => post.Trip.TestStrand(), true),
            ("Test.Death", (post, _) => Kill(post), true)
        };

        private static void Train(ScoutPost post)
        {
            foreach (var record in post.GetComponent<Workplace>().AssignedWorkers.Select(worker => worker.GetComponent<ScoutRecord>()).Where(record => record.Title < RiverRules.Levels))
            {
                record.Points = RiverRules.NextTitleAt(record.Title);
            }

            post.Log("TEST: every worker here has the next title");
        }

        private static void Fill(ScoutPost post)
        {
            foreach (var supply in post.Supplies(post.BestTitles())) post.ReceiveGood(supply.Key, supply.Value - post.Stock(supply.Key));
            post.Log("TEST: supplies filled");
        }

        private static void Kill(ScoutPost post)
        {
            var last = post.Trip.Scouts.LastOrDefault(Expedition<Character>.IsOnTheRoad);
            if (last != null) last.Fate = Fate.Wound;
        }

        /// <summary>All places of the first part that isn't finished.</summary>
        private static void DrawMap(RiverLog log)
        {
            var part = Enumerable.Range(1, RiverRules.Levels).FirstOrDefault(one => log.Known(one) < 1);
            if (part > 0) log.Reveal(log.InPart(part).Where(place => log.Book.Places[place].Kind != PlaceKind.Goal).ToList());
        }
    }
}
