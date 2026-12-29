using System.Collections.Generic;
using System.Linq;

namespace BeaverCommerce
{
    public enum Refusal
    {
        None,
        NoTown,
        NotFound,
        SameCity,
        ProjectDone,
        GoodEnough,
        TooManyDocks,
        SameGood,
        NotEnoughScience
    }

    /// <summary>What another dock is doing: the good its contract sends and where to, or null when only its last flight is still out.</summary>
    public readonly struct BusyDock
    {
        public BusyDock(string sends, string town = null)
        {
            Sends = sends;
            Town = town;
        }

        public string Sends { get; }

        public string Town { get; }
    }

    /// <summary>What the scouts know of the river cities.</summary>
    public interface IRiverNews
    {
        bool KnowsCity(int part);

        bool OwesFavour(int part);
    }

    /// <summary>The towns and river cities this faction can meet, and when a contract may be signed. No game objects, like Town.</summary>
    public sealed class TradeRules
    {
        /// <summary>Small colonies gain the most from this limit: a colony of 40 can trade as much as one of 400.</summary>
        public const int MaxDocks = 4;

        public TradeRules(string faction)
        {
            Towns = new[]
            {
                new Town("Rustdeep", 1), new Town("Highpine", 2), new Town(faction == "Folktails" ? "Lanternreach" : "Greasewick", 3),
                Town.City("Willowford", 1, 85), Town.City("Stiltwater", 2, 88), Town.City("Oldbarn", 3, 91), Town.City("Maskhaven", 4, 94),
                Town.City("Highnest", 5, 97), Town.City("Roofhold", 6, 100), Town.City("Firstwater", 7, 105)
            };
        }

        public IReadOnlyList<Town> Towns { get; }

        public int WonderLaunches { get; set; }

        /// <summary>Null when there are no expeditions, as in a test.</summary>
        public IRiverNews River { get; set; }

        /// <summary>The setting that opens every town without a Wonder.</summary>
        public bool OpenWithoutWonder { get; set; }

        /// <summary>The setting that keeps the limit of working docks. On unless the player turns it off.</summary>
        public bool LimitDocks { get; set; } = true;

        public Town this[string id] => Towns.First(town => town.Id == id);

        /// <summary>We can trade with it: a Wonder founded the town, or scouts found the city.</summary>
        public bool IsFounded(Town town) => town.IsCity ? River != null && River.KnowsCity(town.Part) : OpenWithoutWonder || WonderLaunches >= town.LaunchesNeeded;

        /// <summary>Looks up who gets a better deal from us now.</summary>
        public void CountFavours()
        {
            foreach (var city in Towns.Where(town => town.IsCity)) city.HasFavour = River != null && River.OwesFavour(city.Part);
        }

        public Refusal WhyNot(CommerceFlightSpec flight, int science, IReadOnlyCollection<BusyDock> otherDocks)
        {
            var town = this[flight.Town];
            if (!IsFounded(town)) return town.IsCity ? Refusal.NotFound : Refusal.NoTown;
            if (flight.IsProject && town.ProjectDone) return Refusal.ProjectDone;
            if (flight.IsProject && town.StillWants(flight.Sends) == 0) return Refusal.GoodEnough;
            if (LimitDocks && otherDocks.Count >= MaxDocks) return Refusal.TooManyDocks;
            if (otherDocks.Any(dock => dock.Sends == flight.Sends)) return Refusal.SameGood;
            if (town.IsCity && otherDocks.Any(dock => dock.Town == town.Id)) return Refusal.SameCity;
            return town.ScienceDue(flight) > science ? Refusal.NotEnoughScience : Refusal.None;
        }
    }
}
