using Bindito.Core;
using Timberborn.Beavers;
using Timberborn.Emptying;
using Timberborn.EntityPanelSystem;
using Timberborn.InventorySystem;
using Timberborn.TemplateInstantiation;
using Timberborn.ToolSystem;
using Timberborn.WorkSystem;
using Timberborn.Workshops;

namespace BeaverExpeditions
{
    [Context("Game")]
    public sealed class ExpeditionsConfigurator : Configurator
    {
        protected override void Configure()
        {
            Bind<ScoutPostInventory>().AsSingleton();
            Bind<ScoutPostFragment>().AsSingleton();
            Bind<ScoutRecordFragment>().AsSingleton();
            Bind<GymFragment>().AsSingleton();
            Bind<RoadFragment>().AsSingleton();
            Bind<RoadStationInventory>().AsSingleton();
            Bind<TravelNeeds>().AsSingleton();
            Bind<BirthStats>().AsSingleton();
            Bind<Homecoming>().AsSingleton();
            Bind<CampLife>().AsSingleton();
            Bind<MonumentLocker>().AsSingleton();
            Bind<MonumentGiver>().AsSingleton();
            MultiBind<IToolLocker>().ToExisting<MonumentLocker>();
            Bind<RiverLog>().AsSingleton();
            Bind<RiverTexts>().AsSingleton();
            Bind<MapWindow>().AsSingleton();
            Bind<RiverOnMaps>().AsSingleton();
            Bind<ScoutRecord>().AsTransient();
            Bind<ScoutPost>().AsTransient();
            Bind<ScoutTripWorkplaceBehavior>().AsTransient();
            Bind<TrainingWorkplaceBehavior>().AsTransient();
            Bind<ScoutGym>().AsTransient();
            Bind<RoadStation>().AsTransient();
            MultiBind<TemplateModule>().ToProvider<Templates>().AsSingleton();
            MultiBind<EntityPanelModule>().ToProvider<Panels>().AsSingleton();
        }

        private sealed class Templates : IProvider<TemplateModule>
        {
            private readonly ScoutPostInventory _inventory;
            private readonly RoadStationInventory _road;

            public Templates(ScoutPostInventory inventory, RoadStationInventory road)
            {
                _inventory = inventory;
                _road = road;
            }

            /// <summary>The order counts: a worker is asked for a trip first, then fills the store, then trains, and only then sits inside.</summary>
            public TemplateModule Get()
            {
                var builder = new TemplateModule.Builder();
                builder.AddDecorator<AdultSpec, ScoutRecord>();
                builder.AddDecorator<ExpeditionsScoutPostSpec, ScoutPost>();
                builder.AddDecorator<ScoutPost, AutoEmptiable>();
                builder.AddDecorator<ScoutPost, Emptiable>();
                builder.AddDecorator<ScoutPost, FillInputHaulBehaviorProvider>();
                builder.AddDedicatedDecorator(_inventory);
                builder.AddDecorator<ScoutPost, ScoutTripWorkplaceBehavior>();
                builder.AddDecorator<ScoutPost, EmptyInventoriesWorkplaceBehavior>();
                builder.AddDecorator<ScoutPost, FillInputWorkplaceBehavior>();
                builder.AddDecorator<ScoutPost, RemoveUnwantedStockWorkplaceBehavior>();
                builder.AddDecorator<ScoutPost, TrainingWorkplaceBehavior>();
                builder.AddDecorator<ScoutPost, WaitInsideIdlyWorkplaceBehavior>();
                builder.AddDecorator<ExpeditionsGymSpec, ScoutGym>();
                builder.AddDecorator<ExpeditionsRoadStationSpec, RoadStation>();
                builder.AddDecorator<RoadStation, AutoEmptiable>();
                builder.AddDecorator<RoadStation, Emptiable>();
                builder.AddDecorator<RoadStation, FillInputHaulBehaviorProvider>();
                // Haulers ask every store what to do with it. Without all three the game stops when one of them looks for work.
                builder.AddDecorator<RoadStation, EmptyInventoriesWorkplaceBehavior>();
                builder.AddDecorator<RoadStation, FillInputWorkplaceBehavior>();
                builder.AddDecorator<RoadStation, RemoveUnwantedStockWorkplaceBehavior>();
                builder.AddDedicatedDecorator(_road);
                return builder.Build();
            }
        }

        private sealed class Panels : IProvider<EntityPanelModule>
        {
            private readonly ScoutPostFragment _post;
            private readonly ScoutRecordFragment _record;
            private readonly GymFragment _gym;
            private readonly RoadFragment _road;

            public Panels(ScoutPostFragment post, ScoutRecordFragment record, GymFragment gym, RoadFragment road)
            {
                _gym = gym;
                _road = road;
                _post = post;
                _record = record;
            }

            public EntityPanelModule Get()
            {
                var builder = new EntityPanelModule.Builder();
                builder.AddMiddleFragment(_post);
                builder.AddMiddleFragment(_record);
                builder.AddMiddleFragment(_gym);
                builder.AddMiddleFragment(_road);
                return builder.Build();
            }
        }
    }
}
