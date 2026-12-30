using System;
using System.Collections.Generic;
using System.Linq;

namespace BeaverExpeditions
{
    /// <summary>What the player packs for the next trip.</summary>
    public sealed class TripPlan
    {
        private const int FewestFoodDays = 2;

        private readonly FactionWay _way;
        private readonly ExpeditionsScoutPostSpec _spec;

        public TripPlan(FactionWay way, ExpeditionsScoutPostSpec spec)
        {
            _way = way;
            _spec = spec;
        }

        public int Level { get; private set; } = 1;
        public int FoodDays { get; private set; } = 5;
        public int Letters { get; private set; } = 2;
        public int Medicine { get; private set; }

        /// <summary>How many scouts get a bundle, and the best kind that is handed out.</summary>
        public int Bundles { get; private set; }

        public int BestBundle { get; private set; } = 1;
        public bool Bold { get; private set; }

        /// <summary>What the player chose, also while books are switched off.</summary>
        public bool Book { get; private set; }

        public bool TakesBook => Book && ExpeditionSettings.Books;

        /// <summary>What the player chose, also while there is no travel food.</summary>
        public bool TravelFood { get; private set; }

        public bool TakesTravelFood => TravelFood && !string.IsNullOrEmpty(_spec.TravelFood);

        /// <summary>What the strength of those who would go adds to the packs. Never shown, and not saved.</summary>
        public double Strength { get; set; }

        public int Crew => RiverRules.CrewSize(Level);

        public int MostFoodDays(IReadOnlyList<int> titles) =>
            (int)Math.Min(DaysThatFit(Crew, BundlesFor(titles)), Math.Floor((TakesTravelFood ? _spec.TravelFoodCapacity : _spec.FoodCapacity) / (Crew * _way.FoodPerDay)));

        /// <summary>Most days of food in the packs of so many scouts, whatever the store holds.</summary>
        public double DaysThatFit(int crew, IReadOnlyList<int> bundles) =>
            RiverRules.MostFoodDays(_way, crew, Letters, Medicine, bundles, Strength, TakesBook ? Level : 0, TakesTravelFood);

        public int Food(int crew) => (int)Math.Ceiling(FoodDays * crew * _way.FoodPerDay - 1e-6);

        public int Water(int crew) => (int)Math.Ceiling(FoodDays * crew * RiverRules.WaterPerDay - 1e-6);

        /// <summary>The title of each bundle that this team would take.</summary>
        public List<int> BundlesFor(IReadOnlyList<int> titles) => RiverRules.Bundles(titles, Bundles, BestBundle);

        public void ChangeLevel(int by) => Level = Between(Level + by, 1, RiverRules.Levels);

        /// <summary>With no more than this for a way there and back of so many days, the team turns back before it arrives.</summary>
        public double TooFewDays(double way) => way + RiverRules.DaysToSpare(Bold, false);

        /// <summary>Food for the way there and back, and a day or two for bad luck.</summary>
        public void PackFor(double way) => FoodDays = (int)Math.Floor(way + RiverRules.DaysToSpare(false, false)) + 2;

        public void ChangeFood(int by) => FoodDays += by;

        public void ChangeLetters(int by) => Letters += by;

        public void ChangeMedicine(int by) => Medicine += by;

        public void ChangeBundles(int by) => Bundles += by;

        public void ChangeBestBundle(int by) => BestBundle = Between(BestBundle + by, 1, RiverRules.Levels);

        public void ChangeOrder() => Bold = !Bold;

        public void ChangeBook() => Book = !Book;

        public void ChangeFoodKind() => TravelFood = !TravelFood;

        /// <summary>Nothing more than the store and the packs hold.</summary>
        public void Fit(IReadOnlyList<int> titles)
        {
            Letters = Between(Letters, 0, Math.Min(Level + 2, _spec.LetterCapacity));
            Medicine = Between(Medicine, 0, Math.Min(RiverRules.MostMedicine, _spec.MedicineCapacity));
            Bundles = Between(Bundles, 0, Math.Min(Crew, _spec.BundleCapacity));
            FoodDays = Between(FoodDays, FewestFoodDays, MostFoodDays(titles));
        }

        public List<int> Write() => new List<int> { Level, FoodDays, Letters, Bundles, Medicine, BestBundle, Bold ? 1 : 0, Book ? 1 : 0, TravelFood ? 1 : 0 };

        public void Read(IReadOnlyList<int> numbers)
        {
            if (numbers.Count < 7) return; // from a test version
            Level = numbers[0];
            FoodDays = numbers[1];
            Letters = numbers[2];
            Bundles = numbers[3];
            Medicine = numbers[4];
            BestBundle = numbers[5];
            Bold = numbers[6] > 0;
            Book = numbers.Count > 7 && numbers[7] > 0; // since version 0.9
            TravelFood = numbers.Count > 8 && numbers[8] > 0; // since version 0.10
        }

        private static int Between(int value, int least, int most) => Math.Max(least, Math.Min(most, value));
    }
}
