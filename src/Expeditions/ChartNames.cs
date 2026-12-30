using System;
using System.Collections.Generic;
using System.Linq;

namespace BeaverExpeditions
{
    /// <summary>
    /// Finds room for the names on the big map. Each name has some spots where it may stand, the best one first, and takes the one where it covers
    /// the least. All names are placed at once, also of places nobody has found yet, so that none jumps when a new one appears.
    /// </summary>
    public sealed class ChartNames
    {
        private const double PixelsPerUnit = 4.4; // of the big map as it first opens, 720 wide. A larger one only leaves more room
        private const double LetterWidth = .59; // of the height of the letters, on average
        private const double LineHeight = 1.25;
        private const int LongName = 11; // letters
        public const double Gap = .5;
        private const int Moves = 120000; // about 20 milliseconds, once
        private const double MostPatience = 80;
        private const double LaterChoice = .3;
        private const double Distance = 12; // for each unit between a name and its spot

        private readonly List<Name> _names = new List<Name>();
        private readonly List<Box> _spots = new List<Box>();
        private readonly List<ChartPoint> _lines = new List<ChartPoint>();

        public static double Units(double pixels) => pixels / PixelsPerUnit;

        public static double HalfWidth(string text, double size) => Units(text.Split('\n').Max(line => line.Length) * size * LetterWidth / 2);

        public static double HalfHeight(string text, double size) => Units(size / 2 + (text.Split('\n').Length - 1) * size * LineHeight / 2);

        /// <summary>The name as it is, and a long one also in two lines.</summary>
        public static IEnumerable<string> Shapes(string text)
        {
            yield return text;
            var gaps = Enumerable.Range(0, text.Length).Where(index => text[index] == ' ').ToList();
            if (text.Length < LongName || gaps.Count == 0) yield break;
            var gap = gaps.OrderBy(index => Math.Max(index, text.Length - index - 1)).First();
            yield return text.Substring(0, gap) + "\n" + text.Substring(gap + 1);
        }

        public void AddSpot(ChartPoint at, double size) => _spots.Add(new Box(at, Units(size / 2), Units(size / 2)));

        /// <summary>The river and its road. A name on them can be read, but not well.</summary>
        public void AddLine(IEnumerable<ChartPoint> points) => _lines.AddRange(points);

        /// <summary>With an owner: the spot that the name belongs to. No other spot with a name should be nearer.</summary>
        public Name Add(double size, IEnumerable<(ChartPoint At, string Text)> choices, ChartPoint? owner = null)
        {
            var name = new Name(size, choices.ToList(), owner);
            _names.Add(name);
            return name;
        }

        /// <summary>
        /// Starts with the best spot for each name alone, then moves one name after the other by chance: at first also to worse spots, later only to
        /// better ones, so that two names can make room for each other. The dice are always the same, and so is the map.
        /// </summary>
        public void Place()
        {
            var dice = new Random(1);
            foreach (var name in _names)
            {
                var lines = _lines.Where(name.Reach.Holds).ToArray();
                name.Costs = name.Boxes.Select((box, index) => CostAlone(name, box, lines) + index * LaterChoice).ToList();
                name.Chosen = name.Costs.IndexOf(name.Costs.Min());
            }

            foreach (var name in _names) name.Neighbours = _names.Where(other => other != name && other.Reach.Shared(name.Reach) > 0).ToArray();
            for (var move = 0; move < Moves; move++)
            {
                var name = _names[dice.Next(_names.Count)];
                var other = dice.Next(name.Choices.Count);
                var worse = Cost(name, other) - Cost(name, name.Chosen);
                var patience = MostPatience * (1 - move / (.8 * Moves));
                if (worse < 0 || patience > 0 && dice.NextDouble() < Math.Exp(-worse / patience)) name.Chosen = other;
            }
        }

        private double Cost(Name name, int choice)
        {
            var box = name.Boxes[choice];
            var cost = name.Costs[choice];
            foreach (var other in name.Neighbours) cost += Covered(box.Shared(other.Boxes[other.Chosen]));
            return cost;
        }

        /// <summary>Also a little of a letter or a place that is covered looks wrong.</summary>
        private static double Covered(double area) => area > 0 ? 25 + 80 * area : 0;

        private double CostAlone(Name name, Box box, ChartPoint[] lines)
        {
            var cost = box.IsOnChart ? 0 : 1000.0;
            foreach (var spot in _spots) cost += Covered(box.Shared(spot));
            foreach (var point in lines)
            {
                if (box.Holds(point)) cost += 6;
            }

            if (name.Owner is not { } own) return cost;
            cost += Distance * box.WayTo(own);
            var near = box.WayTo(own) + 1;
            foreach (var other in _names)
            {
                if (other != name && other.Owner is { } spot && box.WayTo(spot) < near) return cost + 200;
            }

            return cost;
        }

        public sealed class Name
        {
            internal Name(double size, List<(ChartPoint At, string Text)> choices, ChartPoint? owner)
            {
                (Size, Choices, Owner) = (size, choices, owner);
                Boxes = choices.Select(choice => new Box(choice.At, HalfWidth(choice.Text, size) + Gap, HalfHeight(choice.Text, size) + Gap)).ToArray();
                Reach = Boxes.Aggregate((one, other) => one.With(other));
            }

            public string Text => Choices[Chosen].Text;
            public double Size { get; }
            public ChartPoint At => Choices[Chosen].At;
            internal ChartPoint? Owner { get; }
            internal int Chosen { get; set; }
            internal List<(ChartPoint At, string Text)> Choices { get; }
            internal List<double> Costs { get; set; }
            internal Box[] Boxes { get; }

            /// <summary>Everything that one of the choices covers.</summary>
            internal Box Reach { get; }

            /// <summary>The names that can get in the way of this one.</summary>
            internal Name[] Neighbours { get; set; }
        }

        internal readonly struct Box
        {
            private readonly double _left, _right, _bottom, _top;

            public Box(ChartPoint middle, double halfWidth, double halfHeight) =>
                (_left, _right, _bottom, _top) = (middle.X - halfWidth, middle.X + halfWidth, middle.Y - halfHeight, middle.Y + halfHeight);

            private Box(double left, double right, double bottom, double top) => (_left, _right, _bottom, _top) = (left, right, bottom, top);

            public Box With(Box other) => new Box(Math.Min(_left, other._left), Math.Max(_right, other._right), Math.Min(_bottom, other._bottom), Math.Max(_top, other._top));

            public bool IsOnChart => _left >= 0 && _right <= RiverChart.Width && _bottom >= 0 && _top <= RiverChart.Height;

            public bool Holds(ChartPoint point) => point.X > _left && point.X < _right && point.Y > _bottom && point.Y < _top;

            public double WayTo(ChartPoint point)
            {
                double x = Math.Max(0, Math.Max(_left - point.X, point.X - _right)), y = Math.Max(0, Math.Max(_bottom - point.Y, point.Y - _top));
                return Math.Sqrt(x * x + y * y);
            }

            public double Shared(Box other) =>
                Math.Max(0, Math.Min(_right, other._right) - Math.Max(_left, other._left)) * Math.Max(0, Math.Min(_top, other._top) - Math.Max(_bottom, other._bottom));
        }
    }
}
