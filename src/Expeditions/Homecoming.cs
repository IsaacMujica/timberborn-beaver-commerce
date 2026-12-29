using System;
using BeaverKit;
using Timberborn.BaseComponentSystem;
using Timberborn.Beavers;
using Timberborn.BlockSystem;
using Timberborn.Characters;
using Timberborn.Coordinates;
using Timberborn.SingletonSystem;

namespace BeaverExpeditions
{
    /// <summary>Beavers from the river who want to live here.</summary>
    public sealed class Homecoming : ILoadableSingleton
    {
        /// <summary>Our name for beavers that are away on the river, and for where newcomers from there come from.</summary>
        public const string River = "BeaverExpeditions.River";

        private const float Age = .2f;

        private readonly BeaverFactory _beavers;

        private readonly EventBus _events;
        private double _points;

        public Homecoming(BeaverFactory beavers, EventBus events)
        {
            _beavers = beavers;
            _events = events;
        }

        public void Load()
        {
            Life.AddAwayOwner(River);
            Memory.Keep(ScoutRecord.MemoryKey);
            _events.Register(this);
        }

        public static string GoodOf(char what) => what switch
        {
            'g' => "Gear", 'p' => "Plank", 'm' => "MetalBlock", _ => throw new ArgumentOutOfRangeException(nameof(what), what, null)
        };

        /// <summary>They arrive at the door of this building. Some have walked the river before.</summary>
        public void Welcome(BaseComponent building, int count, double points)
        {
            var door = CoordinateSystem.GridToWorldCentered(building.GetComponent<BlockObject>().PositionedEntrance.DoorstepCoordinates);
            _points = points;
            try
            {
                Family.Newcomers(River, () =>
                {
                    for (; count > 0; count--) _beavers.CreateAdult(door, Age);
                });
            }
            finally
            {
                _points = 0;
            }
        }

        /// <summary>The game creates a beaver without handing it over, but tells about it before it goes on.</summary>
        [OnEvent]
        public void OnCharacterCreated(CharacterCreatedEvent created)
        {
            if (_points > 0 && created.Character.GetComponent<ScoutRecord>() is { } record) record.Points = _points;
        }
    }
}
