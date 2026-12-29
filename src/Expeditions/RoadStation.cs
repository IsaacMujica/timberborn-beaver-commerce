using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using Timberborn.BaseComponentSystem;
using Timberborn.BlockSystem;
using Timberborn.BlueprintSystem;
using Timberborn.Goods;
using Timberborn.InventorySystem;
using Timberborn.Localization;
using Timberborn.Persistence;
using Timberborn.QuickNotificationSystem;
using Timberborn.TemplateInstantiation;
using Timberborn.TickSystem;
using Timberborn.TimeSystem;
using Timberborn.WorldPersistence;
using UnityEngine;

namespace BeaverExpeditions
{
    public sealed record ExpeditionsRoadStationSpec : ComponentSpec
    {
        /// <summary>The goods a road is made of, and the most that the longest part needs.</summary>
        [Serialize] public ImmutableArray<GoodAmountSpec> Goods { get; init; }

        [Serialize] public bool IronTeeth { get; init; }
    }

    /// <summary>
    /// The first station of the road up the river. The player starts one part after the other, haulers bring the material, and when all of it is here
    /// the camps upstream build it.
    /// </summary>
    public sealed class RoadStation : TickableComponent, IAwakableComponent, IFinishedStateListener, IPersistentEntity
    {
        private static readonly ComponentKey RoadKey = new ComponentKey("BeaverExpeditions.Road");
        private static readonly PropertyKey<int> PartKey = new PropertyKey<int>("Part");
        private static readonly PropertyKey<int> LenderKey = new PropertyKey<int>("Lender");

        private readonly IDayNightCycle _time;
        private readonly ILoc _loc;
        private readonly QuickNotificationService _notifications;
        private readonly RiverLog _log;
        private WantedGoods _wanted;

        public RoadStation(IDayNightCycle time, ILoc loc, QuickNotificationService notifications, RiverLog log)
        {
            _time = time;
            _loc = loc;
            _notifications = notifications;
            _log = log;
        }

        public ExpeditionsRoadStationSpec Spec { get; private set; }

        public Inventory Inventory { get; private set; }

        /// <summary>The part of the river that is being built, or 0.</summary>
        public int Part { get; private set; }

        /// <summary>The city that pays most of it, or -1.</summary>
        public int Lender { get; private set; } = -1;

        public FactionWay Way => Spec.IronTeeth ? FactionWay.IronTeeth : FactionWay.Folktails;

        /// <summary>The next part that can get a road, or 0. Somebody has to live there.</summary>
        public int NextPart
        {
            get
            {
                var next = Enumerable.Range(1, RiverRules.Levels).FirstOrDefault(part => !_log.HasRoad(part));
                var isTaken = _log.Stations.Any(station => station.Part == next);
                return next == 0 || isTaken || _log.FoundIn(next, PlaceKind.Camp) < 0 && _log.FoundIn(next, PlaceKind.City) < 0 ? 0 : next;
            }
        }

        public void Awake()
        {
            Spec = GetComponent<ExpeditionsRoadStationSpec>();
            DisableComponent();
        }

        public void InitializeInventory(Inventory inventory, WantedGoods wanted)
        {
            Inventory = inventory;
            _wanted = wanted;
        }

        public void OnEnterFinishedState()
        {
            EnableComponent();
            Inventory.Enable();
            _log.Stations.Add(this);
            WantGoods();
        }

        public void OnExitFinishedState()
        {
            _log.Stations.Remove(this);
            Inventory.Disable();
            DisableComponent();
        }

        /// <summary>A city on that side of the road that would pay most of it, or -1.</summary>
        public int LenderFor(int part) => Enumerable.Range(part, RiverRules.Levels - part + 1).Select(near => _log.FoundIn(near, PlaceKind.City)).Where(city => city >= 0).DefaultIfEmpty(-1).First();

        public Dictionary<string, int> Cost(int part, bool withLoan) =>
            RiverRules.RoadGoods(Way, part).ToDictionary(good => good.Key, good => withLoan ? (int)Math.Ceiling(good.Value * RiverRules.OwnShare) : good.Value);

        public void Begin(bool withLoan)
        {
            var part = NextPart;
            if (Part > 0 || part == 0) return;
            Part = part;
            Lender = withLoan ? LenderFor(part) : -1;
            WantGoods();
            Debug.Log($"{ScoutPost.Mark}road to part {Part} begun, lender {Lender}");
        }

        /// <summary>What was brought is carried away again.</summary>
        public void Cancel()
        {
            Part = 0;
            Lender = -1;
            WantGoods();
        }

        public override void Tick()
        {
            if (Part == 0) return;
            var cost = Cost(Part, Lender >= 0);
            if (cost.Any(good => Inventory.UnreservedAmountInStock(good.Key) < good.Value)) return;
            foreach (var good in cost) Inventory.TakeConsumed(new GoodAmount(good.Key, good.Value));
            _log.Roads[Part] = _time.PartialDayNumber;
            if (Lender >= 0) _log.Favours[Lender] = Math.Max(_time.PartialDayNumber, _log.Favours.TryGetValue(Lender, out var until) ? until : 0) + RiverRules.LoanDays(Way, Part);
            _notifications.SendNotification(_loc.T("BeaverExpeditions.RoadDone"));
            Debug.Log($"{ScoutPost.Mark}road to part {Part} is done, lender {Lender}");
            Cancel();
        }

        public void Save(IEntitySaver entitySaver)
        {
            if (Part == 0) return;
            var saver = entitySaver.GetComponent(RoadKey);
            saver.Set(PartKey, Part);
            saver.Set(LenderKey, Lender);
        }

        public void Load(IEntityLoader entityLoader)
        {
            if (!entityLoader.TryGetComponent(RoadKey, out var loader)) return;
            Part = loader.Get(PartKey);
            Lender = loader.Get(LenderKey);
        }

        private void WantGoods()
        {
            var cost = Part > 0 ? Cost(Part, Lender >= 0) : new Dictionary<string, int>();
            foreach (var good in Spec.Goods) _wanted.Set(good.Id, cost.TryGetValue(good.Id, out var amount) ? amount : 0);
        }
    }

    public sealed class RoadStationInventory : IDedicatedDecoratorInitializer<RoadStation, Inventory>
    {
        private readonly InventoryInitializerFactory _factory;

        public RoadStationInventory(InventoryInitializerFactory factory) => _factory = factory;

        public void Initialize(RoadStation subject, Inventory decorator)
        {
            var goods = subject.GetComponent<ExpeditionsRoadStationSpec>().Goods.Select(good => (good.Id, good.Amount)).ToList();
            subject.InitializeInventory(decorator, ScoutPostInventory.Fill(_factory, decorator, "BeaverExpeditions.RoadStation", goods));
        }
    }
}
