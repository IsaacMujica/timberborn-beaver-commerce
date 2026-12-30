using System;
using System.Collections.Generic;
using System.Linq;
using Timberborn.Goods;
using Timberborn.InventorySystem;
using Timberborn.TemplateInstantiation;

namespace BeaverExpeditions
{
    /// <summary>
    /// How much of each good the next trip needs. The game asks for it before it brings more, and carries away what is over. A good that is not in the
    /// list isn't wanted at all.
    /// </summary>
    public sealed class WantedGoods : IGoodDisallower
    {
        private readonly Dictionary<string, int> _wanted = new Dictionary<string, int>();

        public event EventHandler<DisallowedGoodsChangedEventArgs> DisallowedGoodsChanged;

        public int AllowedAmount(string goodId) => _wanted.TryGetValue(goodId, out var amount) ? amount : 0;

        public void Set(string good, int amount)
        {
            if (_wanted.TryGetValue(good, out var before) && before == amount) return;
            _wanted[good] = amount;
            Check(good);
        }

        /// <summary>Tells the game to look at this good again, after somebody left more of it here.</summary>
        public void Check(string good) => DisallowedGoodsChanged?.Invoke(this, new DisallowedGoodsChangedEventArgs(good));
    }

    /// <summary>The store of a trip's supplies. Haulers and the post's own workers fill it.</summary>
    public sealed class ScoutPostInventory : IDedicatedDecoratorInitializer<ScoutPost, Inventory>
    {
        private const string InventoryName = "BeaverExpeditions.ScoutPost";

        private readonly InventoryInitializerFactory _factory;

        public ScoutPostInventory(InventoryInitializerFactory factory) => _factory = factory;

        public void Initialize(ScoutPost subject, Inventory decorator)
        {
            var spec = subject.GetComponent<ExpeditionsScoutPostSpec>();
            var goods = new List<(string Good, int Most)>
            {
                (spec.Food, spec.FoodCapacity), (spec.Water, spec.WaterCapacity), (spec.Letter, spec.LetterCapacity), (spec.Medicine, spec.MedicineCapacity),
                (spec.Book, spec.BookCapacity)
            };
            if (!string.IsNullOrEmpty(spec.TravelFood)) goods.Add((spec.TravelFood, spec.TravelFoodCapacity));
            goods.AddRange(spec.Bundles.Select(bundle => (bundle, spec.BundleCapacity)));
            subject.InitializeInventory(decorator, Fill(_factory, decorator, InventoryName, goods));
        }

        internal static WantedGoods Fill(InventoryInitializerFactory factory, Inventory inventory, string name, IReadOnlyCollection<(string Good, int Most)> goods)
        {
            var initializer = factory.Create(inventory, goods.Sum(good => good.Most), name);
            initializer.AddAllowedGoods(goods.Select(good => new StorableGoodAmount(StorableGood.CreateAsGivable(good.Good), good.Most)));
            var wanted = new WantedGoods();
            initializer.AddGoodDisallower(wanted);
            initializer.Initialize();
            return wanted;
        }
    }
}
