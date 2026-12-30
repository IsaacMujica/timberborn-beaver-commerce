using System;
using System.Collections.Generic;
using System.Linq;

namespace BeaverExpeditions
{
    /// <summary>What the two factions do differently on a trip.</summary>
    public sealed class FactionWay
    {
        public static readonly FactionWay Folktails = new FactionWay { FoodPerDay = 1.78, KnownBoost = .5, RoadSpeed = 2.5 };
        public static readonly FactionWay IronTeeth = new FactionWay { FoodPerDay = 2.4, KnownBoost = 1.2, RoadSpeed = 4 };

        /// <summary>Food that one beaver takes out of the packs in a day. Folktails find some of theirs on the banks.</summary>
        public double FoodPerDay { get; private set; }

        /// <summary>How much faster a part of the river is when all of it is on the map.</summary>
        public double KnownBoost { get; private set; }

        /// <summary>How much faster a part is with a zipline or tubeway of our own.</summary>
        public double RoadSpeed { get; private set; }
    }

    /// <summary>What goes into the packs, and who carries them.</summary>
    public sealed class Packing
    {
        public int Level { get; set; } = 1;

        /// <summary>The title of each beaver who goes.</summary>
        public IReadOnlyList<int> Titles { get; set; } = Array.Empty<int>();

        public double FoodDays { get; set; }
        public double MostFoodDays { get; set; }
        public int Letters { get; set; }
        public int Medicine { get; set; }

        /// <summary>The title of each bundle that goes along.</summary>
        public IReadOnlyList<int> Bundles { get; set; } = Array.Empty<int>();

        /// <summary>The walk there and back over what is known now.</summary>
        public double WayDays { get; set; }
    }

    /// <summary>
    /// The numbers of a trip: price, titles, hidden chances and the length of the way, for all seven parts of the river. Nothing of the game is in here.
    /// </summary>
    public static class RiverRules
    {
        public const int Levels = 7;
        public const int PlacesPerLevel = 12;
        public const int Results = 5;
        public const double PackRoom = 20;
        public const double WaterPerDay = .7 / .33;

        /// <summary>One in five bundles wears out on a trip.</summary>
        public const double BundleLasts = .8;

        /// <summary>A camp goes quiet when nobody visits it for so many days.</summary>
        public const double CampDays = 15;

        /// <summary>The same with a road, on which somebody comes by more often.</summary>
        public const double CampDaysWithRoad = 30;

        public const int MostMedicine = 6;

        /// <summary>From this bundle on somebody carries a frame pack, which gives every pack more room.</summary>
        public const int FrameBundle = 3;

        public const double FrameRoom = 7;

        /// <summary>What the town pays of a road when a city lends the rest.</summary>
        public const double OwnShare = .3;

        /// <summary>How much more travel food fits into the packs than bread or corn rations.</summary>
        public const double TravelFoodFits = 1.1;

        /// <summary>From this trip on a book needs as much room as a day of food. Before, only that of one good.</summary>
        public const int LongTrips = 4;

        /// <summary>What those who learned while the book was whole get on top, at home.</summary>
        public const double BookPoints = .1;

        /// <summary>On a trip to the last part without a book: the share of what they would find there that stays hidden. Its city always does.</summary>
        public const double HiddenWithoutBook = .5;

        private const double PointsScale = 1.45;
        private const double LeastPrice = .4;
        private const double ShiftPower = .62;

        private static readonly int[] CrewSizes = { 0, 3, 3, 4, 5, 6, 7, 8 };

        private static readonly int[][] Advised =
        {
            new int[0], new int[0], new[] { 1 }, new[] { 2, 1 }, new[] { 3, 2, 2 }, new[] { 4, 3, 3 }, new[] { 5, 4, 3, 3 }, new[] { 6, 5, 5, 4 }
        };
        private static readonly double[] TitlePoints = { 0, 6, 16, 32, 56, 90, 135, 190 };
        private static readonly double[] TopPrices = { 0, 300, 700, 1700, 4000, 9000, 20000, 50000 };
        private static readonly double[] WayDays = { 0, 1, 1, 1, 1, 1.25, 1.25, 1.5 };
        private const double TilesPerDay = 240;
        private const double Interest = 1.25;
        private const double WorthPerDay = 37.5; // a tenth of a full trade flight, every three days, in beaver-hours

        // Beaver-hours for one of each good, from the stock recipes.
        private static readonly Dictionary<string, double> FolktailHours = new Dictionary<string, double> { ["Log"] = 1, ["Plank"] = 2.25, ["Gear"] = 5.25, ["MetalBlock"] = 11.9 };
        private static readonly Dictionary<string, double> IronTeethHours = new Dictionary<string, double> { ["Plank"] = 2.25, ["Gear"] = 5.25, ["MetalBlock"] = 8.2 };
        private static readonly double[] CarefulChances = { 6, 23, 41, 21, 9 };
        private static readonly double[] BoldChances = { 18, 20, 19, 22, 21 };
        private static readonly double[] SignChances = { 0, 0, 0, 0, .15, .25, .35, .5 };
        private static readonly double[] HarderWithoutBook = { 0, 0, 0, 0, 0, .1, .2, .6 };
        private static readonly double[] EventPoints = { 2, 1.2, .8, 1, 1.2 };

        public static int CrewSize(int level) => CrewSizes[level];

        /// <summary>The titles that make a part passable for a careful team, the leader's first. The rest may be newcomers.</summary>
        public static IReadOnlyList<int> AdvisedTitles(int level) => Advised[level];

        /// <summary>Only the leader is required, and may be one title below the level.</summary>
        public static int LeaderTitle(int level) => level - 1;

        public static int Title(double points)
        {
            var title = 0;
            while (title < Levels && points >= TitlePoints[title + 1]) title++;
            return title;
        }

        /// <summary>The points of the next title, or 0 after the last one.</summary>
        public static double NextTitleAt(int title) => title < Levels ? TitlePoints[title + 1] : 0;

        /// <summary>Points towards a title for a day out there.</summary>
        public static double PointsForDays(int part, double days) => PointsScale * .5 * part * days;

        /// <summary>Points for each beaver after an event. Newcomers learn faster from masters on the later parts.</summary>
        public static double PointsForEvent(int part, int result, int tripLevel, int bestTitle, int ownTitle)
        {
            var ahead = bestTitle - ownTitle;
            var boost = tripLevel >= 5 && ahead >= 3 ? 2 : tripLevel >= 3 && ahead >= 2 ? 1.5 : 1;
            return PointsScale * part * EventPoints[result] * boost;
        }

        /// <summary>The chance that the old signs near an event lead a team with a book, worn or not, to one more place.</summary>
        public static double SignChance(int tripLevel) => SignChances[tripLevel];

        /// <summary>How much harder every event of a trip is for a team without a book.</summary>
        public static double Harder(int tripLevel) => HarderWithoutBook[tripLevel];

        /// <summary>Most days of food that fit beside the letters and bundles, and beside a book for a trip of this level, or 0 without one.
        /// Travel food takes less room.</summary>
        public static double MostFoodDays(FactionWay way, int crew, int letters, int medicine, IReadOnlyList<int> bundles, double strength = 0, int bookLevel = 0,
            bool travelFood = false)
        {
            var room = crew * (PackRoom + (bundles.Any(title => title >= FrameBundle) ? FrameRoom : 0)) * (1 + strength);
            var (goods, days) = bookLevel == 0 ? (0, 0) : bookLevel < LongTrips ? (1, 0) : (0, 1);
            return Math.Max(2, Math.Floor((room - letters - medicine - bundles.Count - goods) * (travelFood ? TravelFoodFits : 1) / (way.FoodPerDay * crew)) - days);
        }

        /// <summary>Who gets a bundle: the scouts with the highest titles, each the best one up to its own title.</summary>
        public static List<int> Bundles(IEnumerable<int> titles, int most, int best) =>
            titles.Where(title => title > 0).OrderByDescending(title => title).Take(most).Select(title => Math.Min(title, best)).ToList();

        /// <summary>Supplies from a camp or city: full packs to go on, or just enough to come home.</summary>
        public static int SupplyPrice(int level, bool goOn) => Round(TopPrices[level] * (goOn ? .15 : .075));

        public static int RescuePrice(int tripPrice) => Round(tripPrice * .25);

        public static int Price(Packing packing)
        {
            var level = packing.Level;
            var seats = (double)CrewSizes[level];
            var titles = packing.Titles;
            var full = packing.FoodDays / packing.MostFoodDays;
            var days = Math.Max(packing.WayDays, packing.FoodDays);
            var share = .20
                        + .25 * Part(titles.Sum(title => Math.Min(title, level)) / (seats * level))
                        + .15 * Part(titles.Count(title => title >= Math.Max(1, level - 2)) / seats)
                        + .06 * Part(full) + .03 * Part(full)
                        + .03 * Part(packing.Letters / (level + 2.0))
                        + .03 * Part(packing.Medicine / (double)MostMedicine)
                        + .15 * Part(packing.Bundles.Sum() / (seats * level))
                        + .10 * Part(days / (2 * (level + 1) + 6.0));
            return Round(TopPrices[level] * Math.Max(LeastPrice, share));
        }

        /// <summary>Days for one part of the river. The share of it that is on the map makes it faster.</summary>
        public static double Stretch(FactionWay way, int part, double known, bool road = false) => WayDays[part] / (road ? way.RoadSpeed : 1 + way.KnownBoost * known);

        /// <summary>A team turns back while its supplies still last for the way home and this many days more.</summary>
        public static double DaysToSpare(bool bold, bool hasArrived) => bold ? -1 : hasArrived ? 1.2 : .5;

        /// <summary>Days between two points of the river, counted in parts from home.</summary>
        public static double DaysBetween(FactionWay way, double from, double to, Func<int, double> known, Func<int, bool> road = null)
        {
            if (from > to) (from, to) = (to, from);
            double days = 0;
            for (var part = 1; part <= Levels; part++)
            {
                var over = Math.Min(to, part) - Math.Max(from, part - 1);
                if (over > 0) days += over * Stretch(way, part, known(part), road != null && road(part));
            }

            return days;
        }

        /// <summary>The state of the team against the trip: a number that is 0 for a team that is just good enough. Never shown to the player.</summary>
        public static double Readiness(TeamState team, double danger, int helpingTitle)
        {
            var titles = team.Titles;
            var count = Math.Max(1, titles.Count);
            var best = titles.Count == 0 ? 0 : titles.Max();
            var average = titles.Sum(title => Math.Min(title, danger + 1)) / count;
            var expertise = Between((best - (danger - .6)) * .35 + (average - .5 * danger) / (.3 * danger + .6) * .6 + (best >= helpingTitle ? .12 : -.2));
            var supplies = Supplies(team);
            var tools = Between(2.6 * team.Bundles.Sum() / (count * danger) - 1);
            var health = Between(1 - 4.0 * team.Hurt / count);
            var land = 2 * team.Known - 1;
            return -.12 * (danger - 2) + .38 * expertise + .24 * supplies + .18 * tools + .10 * health + .10 * land;
        }

        /// <summary>The whole trip counts, not only the place: a trip to the source is dangerous near home too.</summary>
        public static double Danger(int part, int tripLevel) => (part + 2.0 * Math.Max(part, tripLevel)) / 3;

        /// <summary>The chances of very good, good, medium, bad and very bad. Nature is what this event rewards in this game: -1 careful, 1 bold.</summary>
        public static double[] Chances(TeamState team, int part, int tripLevel, int helpingTitle, bool bold, double nature, double harder = 0)
        {
            var ready = Readiness(team, Danger(part, tripLevel), helpingTitle);
            var shift = bold ? 1.7 * ready + .42 * nature - .1 : .6 * ready - .42 * nature + .05 - .75 * Math.Max(0, -Supplies(team)) * .24 * 2;
            shift -= harder;
            var weights = (bold ? BoldChances : CarefulChances).Select((chance, index) => chance * Math.Exp(ShiftPower * shift * (2 - index))).ToArray();
            var sum = weights.Sum();
            return weights.Select(weight => weight / sum).ToArray();
        }

        /// <summary>The result for a roll from 0 to 1 that was made when the event began, so loading a save doesn't change it.</summary>
        public static int Result(double[] chances, double roll)
        {
            var result = 0;
            while (result < Results - 1 && (roll -= chances[result]) > 0) result++;
            return result;
        }

        /// <summary>Drawn anew for every game, so no list on the web can hold the right answers.</summary>
        public static double Nature(int theEvent, int seed)
        {
            unchecked
            {
                var mixed = ((uint)(theEvent + 1) * 0x9E3779B1u) ^ ((uint)(seed + 7) * 0x85EBCA6Bu);
                mixed ^= mixed >> 15;
                mixed *= 0xC2B2AE35u;
                mixed ^= mixed >> 13;
                return 2 * (mixed / 4294967296.0) - 1;
            }
        }

        /// <summary>How much one point of a result is worth: f food, s science, a medicine, everything else goods.</summary>
        public static double Unit(char what, int part)
        {
            var more = 1 + .25 * (part - 1);
            return what switch
            {
                'f' => 3 * more,
                's' => Math.Max(30 * more, .004 * TopPrices[part]),
                'a' => 1,
                _ => 2 * more
            };
        }

        /// <summary>The stock prices of a zipline pylon for every 30 tiles, or of tubeway tiles for the half that isn't dug yet, and a station at each end.</summary>
        public static Dictionary<string, int> RoadGoods(FactionWay way, int part)
        {
            var tiles = WayDays[part] * TilesPerDay;
            return way == FactionWay.Folktails
                ? new Dictionary<string, int> { ["Log"] = 40, ["Plank"] = (int)(80 + 20 * tiles / 30), ["Gear"] = (int)(10 * tiles / 30), ["MetalBlock"] = (int)(40 + 10 * tiles / 30) }
                : new Dictionary<string, int> { ["Plank"] = (int)(80 + tiles), ["Gear"] = 40, ["MetalBlock"] = (int)(40 + tiles / 2) };
        }

        /// <summary>For how long a city gets a little more from every deal after it paid most of a road.</summary>
        public static int LoanDays(FactionWay way, int part)
        {
            var hours = way == FactionWay.Folktails ? FolktailHours : IronTeethHours;
            return (int)Math.Floor((1 - OwnShare) * RoadGoods(way, part).Sum(good => good.Value * hours[good.Key]) * Interest / WorthPerDay + .5);
        }

        /// <summary>A lost day on the way home: storms, high water, a lost path.</summary>
        public static double BadDayChance(int part, bool hasBundles, double known, bool road = false) => .07 + .022 * part - (hasBundles ? .05 : 0) - .07 * known - (road ? .1 : 0);

        /// <summary>How many more are hurt than the event itself says.</summary>
        public static int ExtraHurt(int part, int tripLevel, int result, bool bold, bool someoneIsMissing)
        {
            if (result == 4 && part >= 3 && !someoneIsMissing) return tripLevel >= 6 ? 2 : 1;
            return result == 3 && part >= 5 && bold ? 1 : 0;
        }

        /// <summary>The chance of a stranded team, each day, to find its own way out.</summary>
        public static double SelfRescueChance(int part, int bestTitle, bool hasBundles) => .015 + .012 * bestTitle + (hasBundles ? .03 : 0) + (part <= 2 ? .05 : 0);

        private static double Supplies(TeamState team) =>
            Between((team.SupplyDays / Math.Max(1, team.DaysHome) - 1.6) * .9 - (team.HasMedicine ? 0 : .15) - (team.Letters > 0 ? 0 : .1));

        private static int Round(double price) => (int)Math.Floor(price / 10 + .5) * 10;

        private static double Part(double share) => Math.Max(0, Math.Min(1, share));

        private static double Between(double value) => Math.Max(-1, Math.Min(1, value));
    }

    /// <summary>What the hidden chances look at.</summary>
    public sealed class TeamState
    {
        public IReadOnlyList<int> Titles { get; set; } = Array.Empty<int>();
        public double SupplyDays { get; set; }
        public double DaysHome { get; set; }
        public int Letters { get; set; }

        /// <summary>The title of each bundle.</summary>
        public IReadOnlyList<int> Bundles { get; set; } = Array.Empty<int>();

        public int Hurt { get; set; }

        /// <summary>The share of this part of the river that is on the map.</summary>
        public double Known { get; set; }

        public bool HasMedicine { get; set; }
    }
}
