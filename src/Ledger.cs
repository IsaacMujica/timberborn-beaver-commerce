using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using Timberborn.EntitySystem;
using Timberborn.GameFactionSystem;
using Timberborn.Goods;
using Timberborn.Localization;
using Timberborn.Persistence;
using Timberborn.QuickNotificationSystem;
using Timberborn.ScienceSystem;
using Timberborn.SingletonSystem;
using Timberborn.TickSystem;
using Timberborn.TimeSystem;
using Timberborn.Wonders;
using Timberborn.Workshops;
using Timberborn.WorldPersistence;
using UnityEngine;
using Debug = UnityEngine.Debug;

namespace BeaverCommerce
{
    /// <summary>
    /// What belongs to the settlement and not to one dock: the towns, and flights whose dock was demolished, which land at another dock.
    /// Also writes the state of every dock to Player.log once a day.
    /// </summary>
    public sealed class Ledger : ILoadableSingleton, IPostLoadableSingleton, ISaveableSingleton, ITickableSingleton
    {
        internal const string Mark = "[BeaverCommerce] ";

        /// <summary>Ticks between two log lines about the time the docks' own code takes.</summary>
        private const int TimedTicks = 250;

        private static readonly SingletonKey LedgerKey = new SingletonKey("BeaverCommerce.Ledger");
        private static readonly PropertyKey<int> LaunchesKey = new PropertyKey<int>("WonderLaunches");

        private static readonly ListKey<string> StrayGoodsKey = new ListKey<string>("StrayGoods");
        private static readonly ListKey<int> StrayAmountsKey = new ListKey<int>("StrayAmounts");
        private static readonly ListKey<float> StrayDaysKey = new ListKey<float>("StrayDays");

        private readonly EventBus _eventBus;
        private readonly ISingletonLoader _loader;
        private readonly IDayNightCycle _time;
        private readonly EntityComponentRegistry _registry;
        private readonly ScienceService _science;
        private readonly QuickNotificationService _notifications;
        private readonly ILoc _loc;
        private readonly FactionService _factions;
        private readonly IRiverNews _river;
        private readonly List<(GoodAmount Payment, float LandsOnDay)> _strays = new List<(GoodAmount, float)>();
        private IObjectLoader _saved;
        private TradeRules _rules;
        private int _day = -1;
        private int _ticks;
        private long _timeSpent;

        public Ledger(EventBus eventBus, ISingletonLoader loader, IDayNightCycle time, EntityComponentRegistry registry, ScienceService science,
            QuickNotificationService notifications, ILoc loc, FactionService factions, IRiverNews river)
        {
            _eventBus = eventBus;
            _loader = loader;
            _time = time;
            _registry = registry;
            _science = science;
            _notifications = notifications;
            _loc = loc;
            _factions = factions;
            _river = river;
        }

        public TradeRules Rules
        {
            get
            {
                _rules ??= CreateRules();
                _rules.OpenWithoutWonder = CommerceSettings.OpenWithoutWonder;
                _rules.LimitDocks = CommerceSettings.LimitDocks;
                return _rules;
            }
        }

        /// <summary>The town whose project just got its last flight.</summary>
        public event Action<Town> ProjectFinished;

        public int BusyDocks => _registry.GetEnabled<TradeDock>().Count(dock => dock.IsBusy);

        public void Load()
        {
            _eventBus.Register(this);
            if (!_loader.TryGetSingleton(LedgerKey, out var saved)) return;
            _saved = saved;
            if (!saved.Has(StrayGoodsKey)) return;
            var goods = saved.Get(StrayGoodsKey);
            var amounts = saved.Get(StrayAmountsKey);
            var days = saved.Get(StrayDaysKey);
            for (var i = 0; i < goods.Count; i++) _strays.Add((new GoodAmount(goods[i], amounts[i]), days[i]));
        }

        public void PostLoad()
        {
            Log($"loaded, day {_time.DayNumber}, {State()}");
            WriteDocks();
        }

        public void Save(ISingletonSaver singletonSaver)
        {
            var saver = singletonSaver.GetSingleton(LedgerKey);
            saver.Set(LaunchesKey, Rules.WonderLaunches);
            foreach (var town in Rules.Towns)
            {
                saver.Set(ContractsDoneKey(town), town.ContractsDone);
                saver.Set(StagesDoneKey(town), town.StagesDone);
                saver.Set(StagePaidKey(town), town.StagePaid);
                saver.Set(SentGoodsKey(town), town.Sent.Keys.ToList());
                saver.Set(SentFlightsKey(town), town.Sent.Values.ToList());
            }

            if (_strays.Count == 0) return;
            saver.Set(StrayGoodsKey, _strays.ConvertAll(stray => stray.Payment.GoodId));
            saver.Set(StrayAmountsKey, _strays.ConvertAll(stray => stray.Payment.Amount));
            saver.Set(StrayDaysKey, _strays.ConvertAll(stray => stray.LandsOnDay));
        }

        [OnEvent]
        public void OnWonderActivated(WonderActivatedEvent wonderActivatedEvent)
        {
            var before = Rules.Towns.Where(Rules.IsFounded).ToList();
            Rules.WonderLaunches++;
            Log($"WONDER LAUNCH seen on day {_time.DayNumber}, number {Rules.WonderLaunches}");
            foreach (var town in Rules.Towns.Where(Rules.IsFounded).Except(before)) Tell($"BeaverCommerce.{town.Id}.Founded");
        }

        /// <summary>Adds what one dock's tick took, in Stopwatch ticks.</summary>
        public void CountTime(long elapsed) => _timeSpent += elapsed;

        public void Tick()
        {
            WriteTime();
            if (_day == _time.DayNumber) return;
            var first = _day < 0;
            _day = _time.DayNumber;
            if (!first) WriteDocks();
        }

        public Town TownOf(CommerceFlightSpec flight) => Rules[flight.Town];

        public string NameOf(Town town) => _loc.T($"BeaverCommerce.{town.Id}.Name");

        /// <summary>Why this dock can't sign each of its trades now.</summary>
        public IEnumerable<(RecipeSpec Trade, CommerceFlightSpec Flight, Refusal Refusal)> Look(TradeDock asking, IEnumerable<RecipeSpec> trades)
        {
            var others = OtherDocks(asking);
            Rules.CountFavours();
            foreach (var trade in trades)
            {
                var flight = trade.Blueprint.GetSpec<CommerceFlightSpec>();
                yield return (trade, flight, Rules.WhyNot(flight, _science.SciencePoints, others));
            }
        }

        /// <summary>Science that is still needed before this one can be signed.</summary>
        public int MissingScience(CommerceFlightSpec flight) => Math.Max(0, TownOf(flight).ScienceDue(flight) - _science.SciencePoints);

        /// <summary>Signs a contract for a dock, or tells the player why the town won't.</summary>
        public bool Sign(TradeDock signer, CommerceFlightSpec flight)
        {
            var refusal = Rules.WhyNot(flight, _science.SciencePoints, OtherDocks(signer));
            var town = TownOf(flight);
            if (refusal != Refusal.None)
            {
                Log($"contract with {town.Id} refused: {refusal}");
                Warn("BeaverCommerce.Refused." + refusal, NameOf(town), Need(refusal, town, flight));
                return false;
            }

            var science = town.ScienceDue(flight);
            if (science > 0)
            {
                _science.SubtractPoints(science);
                town.StagePaid = true;
                Log($"paid {science} science for stage {town.StagesDone + 1} of the project of {town.Id}");
            }

            return true;
        }

        /// <summary>
        /// Whether a dock may start to pack for the open stage. Docks work on one stage together, so none packs a load that the others already
        /// have in their crates.
        /// </summary>
        public bool WantsLoad(Town town, TradeDock asking)
        {
            var packed = 0;
            foreach (var dock in _registry.GetEnabled<TradeDock>())
            {
                if (dock != asking && dock.PacksForProjectOf == town.Id) packed++;
            }

            return !town.ProjectDone && packed < Town.StageFlights - town.SentInStage;
        }

        /// <summary>Each faction gets its own gift from a town.</summary>
        public string GiftName(Town town) => _loc.T($"BeaverCommerce.{town.Id}.Gift.{_factions.Current.Id}");

        /// <summary>After the last stage it stays the last one: a contract is still in the panel for a moment when its project is done.</summary>
        public string StageName(Town town, int stage) => _loc.T($"BeaverCommerce.{town.Id}.Stage{Math.Min(stage, Town.Stages - 1) + 1}");

        public void ProjectFlightSent(Town town, CommerceFlightSpec flight)
        {
            var stage = town.StagesDone;
            var finished = town.AddFlight(flight.Sends, flight.CountsAs);
            Log($"project flight with {flight.Sends} to {town.Id}, stage {stage + 1}: {(finished ? "done" : $"{town.SentInStage} of {Town.StageFlights}")}");
            if (!finished) return;
            if (town.ProjectDone)
            {
                Tell("BeaverCommerce.ProjectFinished", NameOf(town), town.Terms, GiftName(town));
                ProjectFinished?.Invoke(town);
            }
            else Tell("BeaverCommerce.StageFinished", NameOf(town), StageName(town, stage), StageName(town, town.StagesDone));
        }

        public void ContractDone(Town town)
        {
            var before = town.IsTrusted;
            town.ContractsDone++;
            Log($"contract with {town.Id} finished, {town.ContractsDone} in all");
            Tell(town.IsTrusted && !before ? "BeaverCommerce.TrustEarned" : "BeaverCommerce.ContractFinished", NameOf(town), town.Terms);
        }

        /// <summary>The dock is gone. Its payment lands at the next dock that is free.</summary>
        public void AddStray(GoodAmount payment, float landsOnDay)
        {
            _strays.Add((payment, landsOnDay));
            Log($"dock removed, {payment.Amount} {payment.GoodId} will land at another dock");
        }

        public bool TryTakeStray(out GoodAmount payment)
        {
            payment = default;
            if (_strays.Count == 0) return false; // every free dock asks each tick
            var index = _strays.FindIndex(stray => _time.PartialDayNumber >= stray.LandsOnDay);
            if (index < 0) return false;
            payment = _strays[index].Payment;
            _strays.RemoveAt(index);
            return true;
        }

        /// <summary>Not in Load: the faction may not be known that early, and the third town depends on it.</summary>
        private TradeRules CreateRules()
        {
            var rules = new TradeRules(_factions.Current.Id) { River = _river };
            if (_saved == null) return rules;
            rules.WonderLaunches = Read(_saved, LaunchesKey);
            foreach (var town in rules.Towns)
            {
                town.ContractsDone = Read(_saved, ContractsDoneKey(town));
                ReadProject(_saved, town);
            }

            _saved = null;
            return rules;
        }

        private static void ReadProject(IObjectLoader saved, Town town)
        {
            if (!saved.Has(StagesDoneKey(town)))
            {
                town.TakeOverFirstProject(Read(saved, ProjectFlightsKey(town)));
                return;
            }

            town.StagesDone = saved.Get(StagesDoneKey(town));
            town.StagePaid = saved.Get(StagePaidKey(town));
            var goods = saved.Get(SentGoodsKey(town));
            var flights = saved.Get(SentFlightsKey(town));
            for (var i = 0; i < goods.Count; i++) town.AddFlight(goods[i], flights[i]);
        }

        private List<BusyDock> OtherDocks(TradeDock asking) =>
            _registry.GetEnabled<TradeDock>().Where(dock => dock != asking && dock.IsBusy).Select(dock => new BusyDock(dock.Sends, dock.SendsTo)).ToList();

        private static int Need(Refusal refusal, Town town, CommerceFlightSpec flight) => refusal switch
        {
            Refusal.NoTown => town.LaunchesNeeded,
            Refusal.TooManyDocks => TradeRules.MaxDocks,
            Refusal.NotFound => town.Part,
            _ => flight.Science
        };

        private static PropertyKey<int> ContractsDoneKey(Town town) => new PropertyKey<int>(town.Id + ".ContractsDone");

        private static PropertyKey<int> ProjectFlightsKey(Town town) => new PropertyKey<int>(town.Id + ".ProjectFlightsSent");

        private static PropertyKey<int> StagesDoneKey(Town town) => new PropertyKey<int>(town.Id + ".StagesDone");

        private static PropertyKey<bool> StagePaidKey(Town town) => new PropertyKey<bool>(town.Id + ".StagePaid");

        private static ListKey<string> SentGoodsKey(Town town) => new ListKey<string>(town.Id + ".SentGoods");

        private static ListKey<int> SentFlightsKey(Town town) => new ListKey<int>(town.Id + ".SentFlights");

        private static int Read(IObjectLoader saved, PropertyKey<int> key) => saved.Has(key) ? saved.Get(key) : 0;

        private string State() =>
            $"Wonder launches {Rules.WonderLaunches}, flights without a dock {_strays.Count}, " + string.Join(", ", Rules.Towns.Select(town =>
                $"{town.Id} {(Rules.IsFounded(town) ? "founded" : "not founded")}: contracts {town.ContractsDone}, project stages {town.StagesDone} and {town.SentInStage} flights, terms {town.Terms}%"));

        private void WriteTime()
        {
            if (++_ticks < TimedTicks) return;
            var microseconds = _timeSpent * 1e6 / Stopwatch.Frequency / _ticks;
            Log($"own code of {BusyDocks} busy docks: {microseconds.ToString("0.0", CultureInfo.InvariantCulture)} microseconds per tick, over {_ticks} ticks");
            _ticks = 0;
            _timeSpent = 0;
        }

        private void WriteDocks()
        {
            foreach (var dock in _registry.GetEnabled<TradeDock>()) Log($"day {_time.DayNumber} state: {dock.State()}");
        }

        private void Tell(string key, params object[] values) => _notifications.SendNotification(Text(key, values));

        private void Warn(string key, params object[] values) => _notifications.SendWarningNotification(Text(key, values));

        private string Text(string key, object[] values) => string.Format(CultureInfo.InvariantCulture, _loc.T(key), values);

        private static void Log(string text) => Debug.Log(Mark + text);
    }
}
