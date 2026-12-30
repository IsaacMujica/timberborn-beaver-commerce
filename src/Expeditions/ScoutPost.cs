using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using BeaverKit;
using Timberborn.BaseComponentSystem;
using Timberborn.BlockSystem;
using Timberborn.Characters;
using Timberborn.Goods;
using Timberborn.InventorySystem;
using Timberborn.Localization;
using Timberborn.MortalSystem;
using Timberborn.Persistence;
using Timberborn.QuickNotificationSystem;
using Timberborn.ScienceSystem;
using Timberborn.TemplateSystem;
using Timberborn.TickSystem;
using Timberborn.TimeSystem;
using Timberborn.WorkSystem;
using Timberborn.WorldPersistence;
using UnityEngine;

namespace BeaverExpeditions
{
    /// <summary>Why the team can't leave. The first reason that fits is shown.</summary>
    public enum Obstacle { None, SwitchedOff, TooManyTeams, NeedsScouts, NeedsLeader, NeedsSupplies, NeedsScience }

    /// <summary>
    /// One team and its trip. The game keeps the scouts inside this building, out of sight, for as long as they are away. The trip has its own list
    /// of beavers, because the game may give a worker who is away another job at any time. What they bring home is in ScoutPost.Home.cs, help for
    /// teams in trouble in ScoutPost.Help.cs.
    /// </summary>
    public sealed partial class ScoutPost : TickableComponent, IAwakableComponent, IFinishedStateListener, IPersistentEntity
    {
        public const string Mark = "[BeaverExpeditions] ";
        private const int TicksBetweenLooks = 50;

        private static readonly ComponentKey TripKey = new ComponentKey("BeaverExpeditions.Travel");
        private static readonly ComponentKey PlanKey = new ComponentKey("BeaverExpeditions.Plan");
        private static readonly ListKey<int> PackKey = new ListKey<int>("Pack");
        private static readonly PropertyKey<int> NumberKey = new PropertyKey<int>("Number");
        private static readonly PropertyKey<int> HelpsKey = new PropertyKey<int>("Helps");

        private readonly IDayNightCycle _time;
        private readonly ILoc _loc;
        private readonly QuickNotificationService _notifications;
        private readonly ReferenceSerializer _references;
        private readonly ScienceService _science;
        private readonly RiverLog _log;
        private readonly TravelNeeds _needs;
        private readonly Homecoming _homecoming;
        private readonly BirthStats _births;
        private Workplace _workplace;
        private WantedGoods _wanted;
        private int _ticks;

        public ScoutPost(IDayNightCycle time, ILoc loc, QuickNotificationService notifications, ReferenceSerializer references, ScienceService science, RiverLog log, TravelNeeds needs,
            Homecoming homecoming, BirthStats births)
        {
            _time = time;
            _loc = loc;
            _notifications = notifications;
            _references = references;
            _science = science;
            _log = log;
            _needs = needs;
            _homecoming = homecoming;
            _births = births;
        }

        public Expedition<Character> Trip { get; private set; }

        public TripPlan Plan { get; private set; }

        public Inventory Inventory { get; private set; }

        public ExpeditionsScoutPostSpec Spec { get; private set; }

        /// <summary>The team's number, from 1.</summary>
        public int Number { get; private set; }

        public FactionWay Way => Spec.IronTeeth ? FactionWay.IronTeeth : FactionWay.Folktails;

        /// <summary>Another mod makes food for the way.</summary>
        public bool HasTravelFood => !string.IsNullOrEmpty(Spec.TravelFood);

        public float Now => _time.PartialDayNumber;

        public void Awake()
        {
            _workplace = GetComponent<Workplace>();
            Spec = GetComponent<ExpeditionsScoutPostSpec>();
            Plan = new TripPlan(Way, Spec);
            Trip = new Expedition<Character>(_log, Way);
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
            if (Number == 0) Number = Enumerable.Range(1, _log.Posts.Count + 1).First(number => _log.Posts.All(post => post.Number != number));
            _log.Posts.Add(this);
            WantSupplies();
        }

        /// <summary>Demolished. The game lets everybody out at the door. What they carried and found is lost, what they learned is not.</summary>
        public void OnExitFinishedState()
        {
            if (Trip.IsRunning)
            {
                Log("demolished while a trip was running, the team is home again");
                if (Trip.State != TripState.Gathering) WriteRecords(Trip.Scouts);
                EndTrip();
            }

            _log.Posts.Remove(this);
            Inventory.Disable();
            DisableComponent();
        }

        public int Stock(string good) => Inventory.AmountInStock(good);

        /// <summary>The scouts with the highest titles go.</summary>
        public List<Character> BestCrew(int size) => _workplace.AssignedWorkers.Select(worker => worker.GetComponent<Character>()).Where(beaver => beaver && beaver.Alive && IsFree(beaver))
            .OrderByDescending(beaver => Record(beaver).Points).Take(size).ToList();

        private static bool IsFree(BaseComponent beaver) => Life.AwayWith(beaver) is null or Homecoming.River;

        public List<int> BestTitles() => BestCrew(Plan.Crew).Select(beaver => Record(beaver).Title).ToList();

        /// <summary>There and back, in days of walking.</summary>
        public double DaysOfWay => 2 * RiverRules.DaysBetween(Way, 0, Plan.Level, _log.Known, _log.HasRoad);

        /// <summary>After the player changed something: keeps the plan within what fits, and orders the supplies. Another goal needs other packs.</summary>
        public void ChangePlan(Action<TripPlan> change)
        {
            var level = Plan.Level;
            change(Plan);
            if (Plan.Level != level) Plan.PackFor(DaysOfWay);
            WantSupplies();
        }

        public int Price(IReadOnlyList<int> titles)
        {
            var bundles = Plan.BundlesFor(titles);
            var price = RiverRules.Price(new Packing
            {
                Level = Plan.Level, Titles = titles, FoodDays = Plan.FoodDays, MostFoodDays = Plan.DaysThatFit(Plan.Crew, bundles),
                Letters = Plan.Letters, Medicine = Plan.Medicine, Bundles = bundles, WayDays = DaysOfWay
            });
            return ExpeditionSettings.Price(price);
        }

        /// <summary>Everything the plan needs from the store.</summary>
        public Dictionary<string, int> Supplies(IReadOnlyList<int> titles)
        {
            var supplies = new Dictionary<string, int>
            {
                [Spec.Food] = Plan.TakesTravelFood ? 0 : Plan.Food(Plan.Crew), [Spec.Water] = Plan.Water(Plan.Crew), [Spec.Letter] = Plan.Letters, [Spec.Medicine] = Plan.Medicine,
                [Spec.Book] = Plan.TakesBook ? 1 : 0
            };
            if (HasTravelFood) supplies[Spec.TravelFood] = Plan.TakesTravelFood ? Plan.Food(Plan.Crew) : 0;
            foreach (var bundle in Spec.Bundles) supplies[bundle] = 0;
            foreach (var title in Plan.BundlesFor(titles)) supplies[Spec.Bundles[title - 1]]++;
            return supplies;
        }

        public Obstacle WhatIsMissing()
        {
            if (!ExpeditionSettings.Enabled) return Obstacle.SwitchedOff;
            if (!_log.HasRoomForATeam) return Obstacle.TooManyTeams;
            var titles = BestTitles();
            if (titles.Count < Plan.Crew) return Obstacle.NeedsScouts;
            if (titles.Max() < RiverRules.LeaderTitle(Plan.Level)) return Obstacle.NeedsLeader;
            if (Supplies(titles).Any(supply => Stock(supply.Key) < supply.Value)) return Obstacle.NeedsSupplies;
            return _science.SciencePoints < Price(titles) ? Obstacle.NeedsScience : Obstacle.None;
        }

        public void Send()
        {
            if (Trip.IsRunning || WhatIsMissing() != Obstacle.None) return;
            Trip.Gather(Plan.Level, Plan.Bold, Now);
            AddCrew(Plan.Crew);
            Log($"the team gathers for part {Trip.Level}: {string.Join(", ", Trip.Scouts.Select(scout => scout.Beaver.FirstName + " " + scout.Title))}");
        }

        public void CallHome()
        {
            Log("called home, " + N(Trip.DaysHome) + " days away");
            var gathering = Trip.State == TripState.Gathering;
            Trip.CallHome();
            if (gathering) EndTrip();
        }

        public void Reply(int choice)
        {
            Trip.Reply(choice);
            Log("the player chose answer " + choice);
        }

        /// <summary>A scout who takes the answer to the team, from it or fresh.</summary>
        public void CarryAnswer(Character beaver)
        {
            Trip.CarryAnswer(beaver, Record(beaver).Points, Now);
            Log(beaver.FirstName + " leaves with the answer");
        }

        public override void Tick()
        {
            if (++_ticks % TicksBetweenLooks == 0) WantSupplies(); // titles change, workers come and go
            if (!Trip.IsRunning) return;
            Trip.NobodyDies = ExpeditionSettings.NobodyDies;
            Trip.BooksOff = !ExpeditionSettings.Books;
            if (!ExpeditionSettings.Enabled && (Trip.State == TripState.Gathering || Trip.State == TripState.Out)) CallHome();
            foreach (var scout in Trip.Scouts.Where(scout => !scout.Beaver || !scout.Beaver.Alive).ToList()) Lose(scout.Beaver);
            foreach (var what in Trip.Update(Now)) Handle(what);
            DieAway();
            if (Trip.ReadyToLeave(Now)) Leave();
            MarkAway();
        }

        /// <summary>Asked for each scout about every quarter of an hour while they are away: eat, drink and sleep as at home.</summary>
        public void LookAfter(BaseComponent beaver, Scout<Character> scout)
        {
            if (scout.Place == ScoutPlace.Missing)
            {
                _needs.LiveOffTheLand(beaver, Spec);
                return;
            }

            var food = Trip.TravelFood > 0 && HasTravelFood ? Spec.TravelFood : Spec.Food;
            Trip.Food -= _needs.Eat(beaver, food, Trip.Food, Way.FoodPerDay);
            Trip.Water -= _needs.Eat(beaver, Spec.Water, Trip.Water, RiverRules.WaterPerDay);
            _needs.Sleep(beaver);
        }

        public void Save(IEntitySaver entitySaver)
        {
            var plan = entitySaver.GetComponent(PlanKey);
            plan.Set(PackKey, Plan.Write());
            plan.Set(NumberKey, Number);
            plan.Set(HelpsKey, Helps);
            if (Trip.IsRunning) TripStore.Save(entitySaver.GetComponent(TripKey), Trip, _log, _references);
        }

        public void Load(IEntityLoader entityLoader)
        {
            if (entityLoader.TryGetComponent(PlanKey, out var plan))
            {
                Plan.Read(plan.Get(PackKey));
                if (plan.Has(NumberKey)) Number = plan.Get(NumberKey);
                if (plan.Has(HelpsKey)) Helps = plan.Get(HelpsKey);
            }

            if (!entityLoader.TryGetComponent(TripKey, out var loader)) return;
            var scouts = TripStore.Load(loader, Trip, _log, _references);
            Log($"loaded: {Trip.State} on part {Trip.Level} at {N(Trip.Position)} with {Trip.Scouts.Count} of {scouts} scouts, letter {Trip.Letter}");
        }

        public void Log(string text)
        {
            var place = GetComponent<BlockObject>().Coordinates;
            Debug.Log($"{Mark}day {N(Now)} {GetComponent<TemplateSpec>().TemplateName} {Number} at {place.x},{place.y},{place.z}: {text}");
        }

        private static ScoutRecord Record(BaseComponent beaver) => beaver.GetComponent<ScoutRecord>();

        private static string N(double number) => number.ToString("0.##", CultureInfo.InvariantCulture);

        private void AddCrew(int size)
        {
            foreach (var beaver in BestCrew(size)) Trip.Add(new Scout<Character>(beaver, Record(beaver).Points));
        }

        private void WantSupplies()
        {
            var titles = BestTitles();
            Plan.Strength = _births.Of(BestCrew(Plan.Crew)).Strength;
            Plan.Fit(titles);
            foreach (var supply in Supplies(titles)) _wanted.Set(supply.Key, supply.Value);
        }

        private void Leave()
        {
            var titles = Trip.Scouts.Where(scout => scout.Ready).Select(scout => scout.Title).ToList();
            var price = Trip.IsRescue ? HelpPrice : Price(titles);
            if (_science.SciencePoints < price)
            {
                _notifications.SendWarningNotification(_loc.T("BeaverExpeditions.NoScience"));
                Log("stays home, the science is gone");
                EndTrip();
                return;
            }

            _science.SubtractPoints(price);
            var packs = Trip.IsRescue ? HelpPacks(titles.Count) : TripPacks(titles);
            packs.Price = price;
            packs.Gifts = _births.Of(Trip.Scouts.Where(scout => scout.Ready).Select(scout => (BaseComponent)scout.Beaver));
            Trip.Leave(Now, packs);
            if (Trip.IsRescue) HelpLeaves();
            Log($"left for part {Trip.Level} with {Trip.Scouts.Count} scouts, {Trip.Food} food ({Trip.TravelFood} for the way), {Trip.Water} water, {Trip.Letters} letters, {Trip.Medicine} medicine, bundles " +
                $"{string.Join(",", Trip.Bundles)}, book {Trip.Book}, price {price}");
        }

        private Packs TripPacks(IReadOnlyList<int> titles)
        {
            var bundles = Plan.BundlesFor(titles);
            var travelFood = Plan.TakesTravelFood ? Pack(Spec.TravelFood, Plan.Food(titles.Count)) : 0;
            return new Packs
            {
                Food = travelFood > 0 ? travelFood : Pack(Spec.Food, Plan.Food(titles.Count)), TravelFood = travelFood, Water = Pack(Spec.Water, Plan.Water(titles.Count)), Letters = Pack(Spec.Letter, Plan.Letters),
                Medicine = Pack(Spec.Medicine, Plan.Medicine), Bundles = bundles.Where(title => Pack(Spec.Bundles[title - 1], 1) > 0).ToList(),
                MostDays = Plan.DaysThatFit(titles.Count, bundles),
                Book = !ExpeditionSettings.Books ? TripBook.OldRules : Plan.TakesBook && Pack(Spec.Book, 1) > 0 ? TripBook.Whole : TripBook.None
            };
        }

        private int Pack(string good, int most)
        {
            var amount = Mathf.Min(most, Inventory.UnreservedAmountInStock(good));
            if (amount > 0) Inventory.TakeConsumed(new GoodAmount(good, amount));
            return amount;
        }

        /// <summary>What nobody wants here is carried away by the game's own rule.</summary>
        private void Unpack(string good, int amount)
        {
            if (amount <= 0) return;
            Inventory.GiveExistingIgnoringCapacity(new GoodAmount(good, amount));
            _wanted.Check(good);
        }

        private void EndTrip()
        {
            Trip.End();
            Helps = 0;
            MarkAway();
        }
    }
}
