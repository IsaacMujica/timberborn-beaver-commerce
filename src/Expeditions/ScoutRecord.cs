using System.Globalization;
using BeaverKit;
using Timberborn.BaseComponentSystem;
using Timberborn.EntitySystem;
using Timberborn.Persistence;
using Timberborn.WorldPersistence;

namespace BeaverExpeditions
{
    /// <summary>
    /// What one adult beaver did on the river. Titles are for life and change nothing at home. Package Beaver keeps it in the save, and in its family
    /// book after death. Towns from before version 0.7 have it in a block of our own, which is only read.
    /// </summary>
    public sealed class ScoutRecord : BaseComponent, IPersistentEntity, IPostInitializableEntity
    {
        /// <summary>The text is a version, points, trips, days and the farthest part, with | between them.</summary>
        public const string MemoryKey = "BeaverExpeditions.ScoutRecord";

        private const string Version = "1";

        private static readonly ComponentKey OldKey = new ComponentKey(MemoryKey);
        private static readonly PropertyKey<float> PointsKey = new PropertyKey<float>("Points");
        private static readonly PropertyKey<int> TripsKey = new PropertyKey<int>("Trips");
        private static readonly PropertyKey<float> DaysKey = new PropertyKey<float>("Days");
        private static readonly PropertyKey<int> FarthestKey = new PropertyKey<int>("Farthest");

        private double _points;

        public double Points
        {
            get => _points;
            set
            {
                _points = value;
                Memory.Set(this, MemoryKey, Text());
            }
        }

        public int Trips { get; private set; }
        public float Days { get; private set; }

        /// <summary>The highest part of the river this beaver has seen the end of.</summary>
        public int Farthest { get; private set; }

        public int Title => RiverRules.Title(Points);

        public void AddTrip(double points, float days, int farthest)
        {
            Trips++;
            Days += days;
            if (farthest > Farthest) Farthest = farthest;
            Points = points > Points ? points : Points;
        }

        /// <summary>Nothing: Package Beaver saves it. The game asks everything that can load.</summary>
        public void Save(IEntitySaver entitySaver)
        {
        }

        public void Load(IEntityLoader entityLoader)
        {
            if (!entityLoader.TryGetComponent(OldKey, out var loader)) return;
            _points = loader.Get(PointsKey);
            Trips = loader.Get(TripsKey);
            Days = loader.Get(DaysKey);
            Farthest = loader.Get(FarthestKey);
        }

        /// <summary>By now everything of this beaver is loaded, whatever came first.</summary>
        public void PostInitializeEntity()
        {
            if (Memory.Get(this, MemoryKey) is { } text) Read(text);
            else if (_points > 0) Memory.SetIfEmpty(this, MemoryKey, Text());
        }

        /// <summary>Most beavers never go, and leave nothing in the save.</summary>
        private string Text() => _points <= 0 ? null : string.Join("|", Version, _points.ToString("R", CultureInfo.InvariantCulture), Trips.ToString(CultureInfo.InvariantCulture),
            Days.ToString("R", CultureInfo.InvariantCulture), Farthest.ToString(CultureInfo.InvariantCulture));

        private void Read(string text)
        {
            var parts = text.Split('|');
            if (parts.Length < 5 || parts[0] != Version) return; // from a later version
            if (!double.TryParse(parts[1], NumberStyles.Float, CultureInfo.InvariantCulture, out var points) || !float.TryParse(parts[3], NumberStyles.Float, CultureInfo.InvariantCulture, out var days)
                || !int.TryParse(parts[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out var trips) || !int.TryParse(parts[4], NumberStyles.Integer, CultureInfo.InvariantCulture, out var farthest)) return;
            _points = points;
            Days = days;
            Trips = trips;
            Farthest = farthest;
        }
    }
}
