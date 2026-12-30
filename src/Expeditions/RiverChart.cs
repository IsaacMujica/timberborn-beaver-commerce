using System;
using System.Collections.Generic;
using System.Linq;

namespace BeaverExpeditions
{
    /// <summary>A point on the chart: x to the right, y up.</summary>
    public readonly struct ChartPoint
    {
        public ChartPoint(double x, double y) => (X, Y) = (x, y);

        public double X { get; }
        public double Y { get; }

        public override string ToString() => FormattableString.Invariant($"{X:0.#},{Y:0.#}");
    }

    /// <summary>What a mark on the chart stands for. The order is that of the legend.</summary>
    public enum ChartInk { Camp, City, Goal, Place, Unknown, Team, Missing, Road, RoadToCome, River, Words, Home }

    /// <summary>Draws the chart. Sizes of spots and words are in pixels, everything else is in units of the chart.</summary>
    public interface IChartPen
    {
        /// <summary>The big map has room for names.</summary>
        bool Big { get; }

        /// <summary>From 0 to 1: how strong the ink is.</summary>
        void Band(IReadOnlyList<ChartPoint> points, ChartInk ink, double width, double strength);

        void Spot(ChartPoint at, ChartInk ink, double size, Func<string> tooltip, Action click);

        /// <summary>The point is the middle of the words.</summary>
        void Words(ChartPoint at, string text, double size);
    }

    /// <summary>A team on its way, or one that lost somebody.</summary>
    public sealed class ChartTeam
    {
        public int Number { get; set; }

        /// <summary>In parts of the river, as far as the town can reckon.</summary>
        public double Position { get; set; }

        /// <summary>Where somebody was seen last, or below 0.</summary>
        public double MissingAt { get; set; } = -1;

        public bool IsAway { get; set; }
        public Func<string> Tooltip { get; set; }
        public Action Click { get; set; }
    }

    /// <summary>
    /// The river drawn from above, from home at the lower left to the source at the upper right. Places have no position of their own in the river's
    /// list, so each gets its spot here, always the same one: along its part, by turns on both banks. Nothing of the game is in here.
    /// </summary>
    public sealed class RiverChart
    {
        public const int Width = 160;
        public const int Height = 90;

        private const int StepsPerPart = 24;
        private const double Bank = 6.5; // from the middle of the river to a place
        private const double RoadSide = 3.1;
        private const double PartName = 16;
        private const double SpotName = 12;
        private const double HomeName = 13;
        private const double HomeSpot = 20;
        private const double Small = .55; // on the small map
        private const double Apart = .075; // two teams at the same spot would hide each other
        private const double Edge = 4;

        private static readonly (double X, double Y)[] Bends =
            { (8, 13), (40, 16), (75, 11), (110, 17), (138, 15), (147, 29), (137, 43), (105, 40), (72, 46), (42, 41), (31, 45), (24, 58), (32, 71), (57, 73), (88, 68), (118, 75), (145, 70) };

        private readonly RiverMap _river;
        private readonly ChartPoint[] _line = Trace(Bends, RiverRules.Levels * StepsPerPart);
        private Dictionary<(ChartInk Ink, int Number), ChartNames.Name> _names;

        public RiverChart(RiverMap river) => _river = river;

        public Func<int, string> PlaceName { get; set; }
        public Func<int, string> PlaceText { get; set; }
        public Func<int, string> NameOfPart { get; set; }
        public Func<string> UnknownText { get; set; }
        public Func<string> HomeText { get; set; }
        public Action<int> ClickPart { get; set; }

        /// <summary>The part of the river that a road station builds a road for.</summary>
        public Func<int, bool> RoadIsBuilt { get; set; } = _ => false;

        public Func<IReadOnlyList<ChartTeam>> Teams { get; set; } = Array.Empty<ChartTeam>;

        /// <summary>A point of the river: 0 is home, 1 the end of the first part.</summary>
        public ChartPoint At(double position) => Beside(position, 0);

        /// <summary>Where a place stands. The goal of a part stands on the river, at its end.</summary>
        public ChartPoint PlaceAt(int place)
        {
            var part = _river.Book.Places[place].Part;
            var order = _river.InPart(part).OrderBy(one => _river.Book.Places[one].Kind == PlaceKind.Goal).ToList();
            var index = order.IndexOf(place);
            if (_river.Book.Places[place].Kind == PlaceKind.Goal) return At(part - .03);
            return Beside(part - 1 + (index + .7) / order.Count, index % 2 == 0 ? Bank : -Bank);
        }

        public void Draw(IChartPen pen)
        {
            for (var part = 1; part <= RiverRules.Levels; part++) DrawPart(pen, part);
            pen.Spot(At(0), ChartInk.Home, HomeSpot * (pen.Big ? 1 : Small), HomeText, null);
            Write(pen, ChartInk.Home, 0);
            for (var place = 0; place < _river.Book.Places.Count; place++) DrawPlace(pen, place);
            DrawTeams(pen);
        }

        /// <summary>Changes with everything that is drawn or said, except the days in a letter's age.</summary>
        public int Version()
        {
            unchecked
            {
                var version = _river.Found.Count + 31 * (int)Math.Floor(_river.Today);
                foreach (var part in _river.Roads.Keys) version = version * 31 + part;
                for (var part = 1; part <= RiverRules.Levels; part++) version = version * 31 + (RoadIsBuilt(part) ? 2 : 0) + (_river.CampIsOpen(part) ? 1 : 0);
                foreach (var team in Teams())
                {
                    version = version * 31 + team.Number;
                    version = version * 31 + (team.IsAway ? (int)Math.Round(team.Position * 50) : -1);
                    version = version * 31 + (int)Math.Round(team.MissingAt * 50);
                }

                return version;
            }
        }

        private void DrawPart(IChartPen pen, int part)
        {
            var first = (part - 1) * StepsPerPart;
            var points = _line.Skip(first).Take(StepsPerPart + 1).ToList();
            var known = _river.Known(part);
            pen.Band(points, ChartInk.River, 4.6 - .4 * part, known > 0 ? .55 + .45 * known : .3);
            var road = _river.HasRoad(part);
            if (road || RoadIsBuilt(part)) pen.Band(Enumerable.Range(first, StepsPerPart + 1).Select(step => Beside(step / (double)StepsPerPart, RoadSide)).ToList(), road ? ChartInk.Road : ChartInk.RoadToCome, .9, 1);
            Write(pen, ChartInk.River, part);
        }

        private void Write(IChartPen pen, ChartInk ink, int number)
        {
            if (!pen.Big) return;
            var name = (_names ??= FindRoom())[(ink, number)];
            pen.Words(name.At, name.Text, name.Size);
        }

        /// <summary>Beside each spot, and for a part somewhere along it, farther from the river than its places.</summary>
        private Dictionary<(ChartInk, int), ChartNames.Name> FindRoom()
        {
            var found = new Dictionary<(ChartInk, int), ChartNames.Name>();
            var names = new ChartNames();
            foreach (var side in new[] { -1.5, 0, 1.5, RoadSide }) names.AddLine(Enumerable.Range(0, _line.Length).Select(step => Beside(step / (double)StepsPerPart, side)));
            names.AddSpot(At(0), HomeSpot);
            found[(ChartInk.Home, 0)] = names.Add(HomeName, Around(At(0), HomeSpot, HomeText(), HomeName), At(0));
            for (var place = 0; place < _river.Book.Places.Count; place++)
            {
                var at = PlaceAt(place);
                names.AddSpot(at, SizeOf(place));
                if (HasName(place)) found[(ChartInk.Place, place)] = names.Add(SpotName, Around(at, SizeOf(place), PlaceName(place), SpotName), at);
            }

            for (var part = 1; part <= RiverRules.Levels; part++)
            {
                var end = part;
                found[(ChartInk.River, part)] = names.Add(PartName, new[] { 11, 13, 15, 9, 17 }.SelectMany(side => new[] { .5, .4, .6, .3, .7, .2, .8, .1, .9 }
                    .SelectMany(along => new[] { (Beside(end - 1 + along, side), NameOfPart(end)), (Beside(end - 1 + along, -side), NameOfPart(end)) })));
            }

            names.Place();
            return found;
        }

        private static IEnumerable<(ChartPoint, string)> Around(ChartPoint at, double spot, string text, double size) =>
            ChartNames.Shapes(text).SelectMany(shape => PointsAround(at, spot, shape, size).Select(point => (point, shape)));

        private static IEnumerable<ChartPoint> PointsAround(ChartPoint at, double spot, string text, double size)
        {
            double high = ChartNames.Units(spot / 2 + size * .2) + ChartNames.HalfHeight(text, size), wide = ChartNames.Units(spot / 2 + 3) + ChartNames.HalfWidth(text, size);
            ChartPoint At(double x, double y)
            {
                var least = ChartNames.HalfWidth(text, size) + ChartNames.Gap;
                return new ChartPoint(Math.Max(least, Math.Min(Width - least, at.X + x * wide)), at.Y + y * high);
            }

            yield return At(0, -1);
            yield return At(0, 1);
            yield return At(1, 0);
            yield return At(-1, 0);
            foreach (var y in new[] { 1, 1.4, 1.8 }) // the later ones reach over to the other side of a road or a river
            {
                foreach (var x in new[] { .25, .5, .75, 1 })
                {
                    yield return At(x, -y);
                    yield return At(-x, -y);
                    yield return At(x, y);
                    yield return At(-x, y);
                }

                if (y > 1) yield return At(0, -y);
                if (y > 1) yield return At(0, y);
            }
        }

        private bool HasName(int place) => _river.Book.Places[place].Kind != PlaceKind.Place;

        private double SizeOf(int place) => HasName(place) ? 18 : 12;

        private void DrawPlace(IChartPen pen, int place)
        {
            var facts = _river.Book.Places[place];
            var at = PlaceAt(place);
            if (!_river.Found.Contains(place))
            {
                if (_river.Known(facts.Part) > 0) pen.Spot(at, ChartInk.Unknown, pen.Big ? 10 : 5, UnknownText, () => ClickPart(facts.Part));
                return;
            }

            pen.Spot(at, facts.Kind switch { PlaceKind.Camp => ChartInk.Camp, PlaceKind.City => ChartInk.City, PlaceKind.Goal => ChartInk.Goal, _ => ChartInk.Place },
                SizeOf(place) * (pen.Big ? 1 : Small), () => PlaceText(place), () => ClickPart(facts.Part));
            if (HasName(place)) Write(pen, ChartInk.Place, place);
        }

        private void DrawTeams(IChartPen pen)
        {
            var teams = Teams();
            var last = double.NegativeInfinity;
            foreach (var team in teams.Where(team => team.IsAway).OrderBy(team => team.Position))
            {
                last = Math.Min(RiverRules.Levels, Math.Max(team.Position, last + Apart));
                pen.Spot(At(last), ChartInk.Team, pen.Big ? 24 : 14, team.Tooltip, team.Click);
                pen.Words(At(last), team.Number.ToString(System.Globalization.CultureInfo.InvariantCulture), pen.Big ? 14 : 10);
            }

            foreach (var team in teams.Where(team => team.MissingAt >= 0))
            {
                var at = Beside(Math.Max(.1, team.MissingAt), -RoadSide);
                pen.Spot(at, ChartInk.Missing, pen.Big ? 18 : 11, team.Tooltip, team.Click);
                pen.Words(at, "?", pen.Big ? 13 : 9);
            }
        }

        /// <summary>So far to the left of somebody who walks up the river, and always on the chart.</summary>
        private ChartPoint Beside(double position, double side)
        {
            var step = Math.Max(0, Math.Min(_line.Length - 1, position * StepsPerPart));
            var before = Math.Min(_line.Length - 2, (int)step);
            var from = _line[before];
            var to = _line[before + 1];
            double x = to.X - from.X, y = to.Y - from.Y, length = Math.Sqrt(x * x + y * y), over = step - before;
            return new ChartPoint(Inside(from.X + x * over - y / length * side, Width), Inside(from.Y + y * over + x / length * side, Height));
        }

        private static double Inside(double value, double most) => Math.Max(Edge, Math.Min(most - Edge, value));

        private static double Distance(ChartPoint a, ChartPoint b) => Math.Sqrt((a.X - b.X) * (a.X - b.X) + (a.Y - b.Y) * (a.Y - b.Y));

        /// <summary>A smooth line through all bends, cut into steps of the same length.</summary>
        private static ChartPoint[] Trace((double X, double Y)[] bends, int steps)
        {
            const int fine = 40;
            var points = new List<ChartPoint>();
            for (var index = 0; index < bends.Length - 1; index++)
            {
                var (before, from, to, after) = (bends[Math.Max(0, index - 1)], bends[index], bends[index + 1], bends[Math.Min(bends.Length - 1, index + 2)]);
                for (var part = 0; part < fine; part++) points.Add(new ChartPoint(Bend(before.X, from.X, to.X, after.X, part / (double)fine), Bend(before.Y, from.Y, to.Y, after.Y, part / (double)fine)));
            }

            points.Add(new ChartPoint(bends[bends.Length - 1].X, bends[bends.Length - 1].Y));
            var way = new double[points.Count];
            for (var index = 1; index < points.Count; index++) way[index] = way[index - 1] + Distance(points[index - 1], points[index]);
            var line = new ChartPoint[steps + 1];
            for (int step = 0, index = 0; step <= steps; step++)
            {
                var wanted = way[way.Length - 1] * step / steps;
                while (index < points.Count - 2 && way[index + 1] < wanted) index++;
                var over = (wanted - way[index]) / (way[index + 1] - way[index]);
                line[step] = new ChartPoint(points[index].X + (points[index + 1].X - points[index].X) * over, points[index].Y + (points[index + 1].Y - points[index].Y) * over);
            }

            return line;
        }

        /// <summary>Catmull-Rom: the curve goes through every point.</summary>
        private static double Bend(double a, double b, double c, double d, double t) =>
            .5 * (2 * b + (c - a) * t + (2 * a - 5 * b + 4 * c - d) * t * t + (3 * b - a - 3 * c + d) * t * t * t);
    }
}
