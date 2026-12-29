using System;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using Timberborn.BaseComponentSystem;
using Timberborn.BlockSystem;
using Timberborn.Common;
using Timberborn.EntitySystem;
using Timberborn.Goods;
using Timberborn.InventorySystem;
using Timberborn.Localization;
using Timberborn.Persistence;
using Timberborn.StatusSystem;
using Timberborn.TemplateSystem;
using Timberborn.TickSystem;
using Timberborn.TimeSystem;
using Timberborn.Workshops;
using Timberborn.WorldPersistence;
using UnityEngine;
using Debug = UnityEngine.Debug;

namespace BeaverCommerce
{
    /// <summary>
    /// Setting a trade as the workshop's recipe signs a contract for some flights; setting another one, or none, cancels it. Packing is the
    /// stock workshop's own work and goes on while a flight is out, but the next flight leaves only after the last payment was carried away.
    /// The payment is written down with the flight, so nothing chosen later changes it. It is unloaded as far as the dock has room;
    /// better terms can pay more than the recipe shows, and the rest stays aboard.
    /// </summary>
    public sealed class TradeDock : TickableComponent, IAwakableComponent, IInitializableEntity, IDeletableEntity, IFinishedStateListener,
        IPersistentEntity, IManufactoryLimiter, IRegisteredComponent
    {
        /// <summary>Packing stops just before the recipe would finish, so the stock workshop never hands out the payment itself.</summary>
        private const float FullyPacked = .999f;

        /// <summary>A payment that is still here after this many hours has nowhere to go, or nobody to carry it.</summary>
        private const float StuckAfterHours = 12;

        private static readonly ComponentKey DockKey = new ComponentKey("BeaverCommerce.TradeDock");
        private static readonly PropertyKey<int> FlightsLeftKey = new PropertyKey<int>("FlightsLeft");
        private static readonly PropertyKey<int> FlightsAgreedKey = new PropertyKey<int>("FlightsAgreed");
        private static readonly PropertyKey<int> TermsKey = new PropertyKey<int>("Terms");
        private static readonly PropertyKey<string> PayGoodKey = new PropertyKey<string>("PayGood");
        private static readonly PropertyKey<int> PayAmountKey = new PropertyKey<int>("PayAmount");
        private static readonly PropertyKey<float> LandsOnDayKey = new PropertyKey<float>("LandsOnDay");
        private static readonly PropertyKey<bool> LandedKey = new PropertyKey<bool>("Landed");
        private static readonly PropertyKey<bool> LastFlightKey = new PropertyKey<bool>("LastFlight");
        private static readonly PropertyKey<string> TownKey = new PropertyKey<string>("Town");
        private static readonly PropertyKey<int> StageKey = new PropertyKey<int>("Stage");
        private static readonly PropertyKey<int> LaunchesKey = new PropertyKey<int>("Launches");
        private static readonly PropertyKey<int> LandingsKey = new PropertyKey<int>("Landings");

        private readonly IDayNightCycle _time;
        private readonly Ledger _ledger;
        private readonly ILoc _loc;
        private Manufactory _workshop;
        private VehicleMover _vehicle;
        private GameObject _crates;
        private GameObject _payment;
        private StatusToggle _stuckStatus;
        private StatusToggle _idleStatus;
        private bool _refused; // a recipe box in the settlement's lists still shows the refused trade
        private RecipeSpec _packing; // the trade whose goods are in the crates now
        private int _stage; // of the project, when the contract was signed

        // The flight. A project flight has no payment.
        private bool _out;
        private bool _landed;
        private bool _lastFlight;
        private string _payGood;
        private int _payAmount;
        private string _town;
        private float _landsOnDay;

        public TradeDock(IDayNightCycle time, Ledger ledger, ILoc loc)
        {
            _time = time;
            _ledger = ledger;
            _loc = loc;
        }

        /// <summary>Counts for the limit of working docks: it has a contract, or a flight is out.</summary>
        public bool IsBusy => FlightsLeft > 0 || InFlight;

        /// <summary>What its contract sends, or null.</summary>
        public string Sends => Contract?.Sends;

        /// <summary>The town of its contract, or null.</summary>
        public string SendsTo => Contract?.Town;

        public bool InFlight => _out && !_landed;

        /// <summary>Part of the payment that is still aboard after landing.</summary>
        public int StillAboard => _landed ? _payAmount : 0;

        /// <summary>Some payment is still aboard or in the dock.</summary>
        public bool PaymentWaiting
        {
            get
            {
                if (_landed) return true;
                foreach (var good in _workshop.Inventory.OutputGoods)
                {
                    if (_workshop.Inventory.AmountInStock(good) > 0) return true;
                }

                return false;
            }
        }

        public string PayGood => _payGood;

        public int PayAmount => _payAmount;

        public float HoursToLanding => Mathf.Max(0, (_landsOnDay - _time.PartialDayNumber) * 24);

        public float Packed => _workshop.ProductionProgress / FullyPacked;

        /// <summary>What the player marked in this dock's panel. It stays after a contract, so the same one is signed again with one click.</summary>
        public TradeChoice Choice { get; } = new TradeChoice();

        public bool HasTrade => _workshop.HasCurrentRecipe;

        public RecipeSpec Trade => _workshop.CurrentRecipe;

        public int FlightsLeft { get; private set; }

        public int FlightsAgreed { get; private set; }

        /// <summary>The town for whose project the crates are being packed or stand ready, or null.</summary>
        public string PacksForProjectOf => _packing != null && Flight(_packing).IsProject ? Flight(_packing).Town : null;

        /// <summary>A project contract waits: the other docks already pack all that this stage still needs.</summary>
        public bool WaitsForOthers => FlightsLeft > 0 && !MayPack;

        /// <summary>Percent, fixed when the contract was signed.</summary>
        public int Terms { get; private set; }

        public int Launches { get; private set; }

        public int Landings { get; private set; }

        /// <summary>Null without a contract, also when a save names a trade that no installed mod brings any more.</summary>
        private CommerceFlightSpec Contract => FlightsLeft > 0 && HasTrade ? Flight(Trade) : null;

        private bool MayPack => _packing != null || Contract is { } flight && (!flight.IsProject || _ledger.WantsLoad(_ledger.TownOf(flight), this));

        private bool IsPacked => _workshop.ProductionProgress >= FullyPacked - 1e-5f;

        public void Awake()
        {
            _workshop = GetComponent<Manufactory>();
            _vehicle = GetComponent<VehicleMover>();
            _crates = GameObject.FindChild("#Crates");
            _payment = GameObject.FindChild("#Payment");
            _stuckStatus = StatusToggle.CreateNormalStatusWithAlertAndFloatingIcon("NoStorage", _loc.T("BeaverCommerce.Stuck"),
                _loc.T("BeaverCommerce.Stuck.Short"), StuckAfterHours);
            // The stock "no recipe" status goes with the stock recipe list, and docks have their own.
            _idleStatus = StatusToggle.CreateNormalStatusWithAlertAndFloatingIcon("UnspecifiedRecipe", _loc.T("BeaverCommerce.Idle"), _loc.T("BeaverCommerce.Idle.Short"));
            DisableComponent();
        }

        public void InitializeEntity()
        {
            var statuses = GetComponent<StatusSubject>();
            statuses.RegisterStatus(_stuckStatus);
            statuses.RegisterStatus(_idleStatus);
        }

        public void DeleteEntity()
        {
            if (_payGood != null) _ledger.AddStray(new GoodAmount(_payGood, _payAmount), _landsOnDay);
            _payGood = null;
        }

        public void OnEnterFinishedState()
        {
            EnableComponent();
            if (!HasTrade && FlightsLeft > 0)
            {
                // The stock workshop drops a saved recipe that it can't find, and says nothing.
                FlightsLeft = 0;
                _workshop.ResetProductionProgress();
                Log("the trade of this contract is gone with the mod that brought its good, the contract is over");
            }

            _workshop.ProductionProgressed += OnProgressed;
            _workshop.RecipeChanged += OnTradeChanged;
            _packing = _workshop.ProductionProgress > 0 ? Trade : null;
            _vehicle.Show(!InFlight);
            ShowPiles();
        }

        public void OnExitFinishedState()
        {
            _workshop.ProductionProgressed -= OnProgressed;
            _workshop.RecipeChanged -= OnTradeChanged;
            _stuckStatus.Deactivate();
            _idleStatus.Deactivate();
            DisableComponent();
        }

        public override void Tick()
        {
            var start = Stopwatch.GetTimestamp();
            Work();
            _ledger.CountTime(Stopwatch.GetTimestamp() - start);
        }

        private void Work()
        {
            RedrawRefusal();
            if (InFlight && _time.PartialDayNumber >= _landsOnDay) Land();
            if (!_out && _ledger.TryTakeStray(out var stray)) TakeIn(stray);
            if (_landed) Unload();
            var waiting = PaymentWaiting;
            _stuckStatus.Toggle(waiting);
            ShowPiles();
            // Chosen before the dock was finished.
            if (HasTrade && FlightsLeft == 0) Sign();
            _idleStatus.Toggle(!HasTrade && _ledger.Rules.Towns.Any(_ledger.Rules.IsFounded));
            if (!HasTrade) return;
            if (Flight(Trade).IsProject) FollowProject();
            if (!HasTrade) return;
            if (IsPacked && !_out && !waiting) Launch();
        }

        public float ProductionEfficiency() => FlightsLeft > 0 && !IsPacked && MayPack ? 1 : 0;

        public float MaxProductionProgressChange(float expectedProductionProgressChange) =>
            Mathf.Clamp(expectedProductionProgressChange, 0, FullyPacked - _workshop.ProductionProgress);

        public void Save(IEntitySaver entitySaver)
        {
            var saver = entitySaver.GetComponent(DockKey);
            saver.Set(LaunchesKey, Launches);
            saver.Set(LandingsKey, Landings);
            saver.Set(FlightsLeftKey, FlightsLeft);
            saver.Set(FlightsAgreedKey, FlightsAgreed);
            saver.Set(TermsKey, Terms);
            saver.Set(StageKey, _stage);
            if (!_out) return;
            saver.Set(LandedKey, _landed);
            saver.Set(LastFlightKey, _lastFlight);
            saver.Set(LandsOnDayKey, _landsOnDay);
            saver.Set(TownKey, _town);
            if (_payGood == null) return;
            saver.Set(PayGoodKey, _payGood);
            saver.Set(PayAmountKey, _payAmount);
        }

        public void Load(IEntityLoader entityLoader)
        {
            if (!entityLoader.TryGetComponent(DockKey, out var loader)) return;
            Launches = loader.Get(LaunchesKey);
            Landings = loader.Get(LandingsKey);
            if (loader.Has(FlightsLeftKey))
            {
                FlightsLeft = loader.Get(FlightsLeftKey);
                FlightsAgreed = loader.Get(FlightsAgreedKey);
                Terms = loader.Get(TermsKey);
            }

            if (loader.Has(StageKey)) _stage = loader.Get(StageKey);
            if (!loader.Has(LandsOnDayKey)) return;
            _out = true;
            _landsOnDay = loader.Get(LandsOnDayKey);
            _landed = loader.Has(LandedKey) && loader.Get(LandedKey);
            _lastFlight = loader.Has(LastFlightKey) && loader.Get(LastFlightKey);
            _town = loader.Get(TownKey);
            if (!loader.Has(PayGoodKey)) return;
            _payGood = loader.Get(PayGoodKey);
            _payAmount = loader.Get(PayAmountKey);
        }

        /// <summary>
        /// The settlement's list of workplaces still has a stock recipe box. It draws the chosen trade after the choice was handled, so it misses
        /// a refusal made meanwhile. Clearing the empty choice once more, a tick later, makes it draw again.
        /// </summary>
        private void RedrawRefusal()
        {
            if (!_refused) return;
            _refused = false;
            if (!HasTrade) _workshop.SetRecipe(null);
        }

        /// <summary>Signs this trade, or none to cancel the contract. A dock that is still being built signs when it is ready.</summary>
        public void Choose(RecipeSpec trade) => _workshop.SetRecipe(trade);

        public string State()
        {
            var stock = string.Join(", ", _workshop.Inventory.Stock.Where(good => good.Amount > 0).Select(good => $"{good.Amount} {good.GoodId}"));
            return $"{Who()}: trade {Trade?.Id ?? "none"}, flights left {FlightsLeft} of {FlightsAgreed} at {Terms}%, packed {N(Packed * 100)}%, "
                + (InFlight ? $"flight with {_payAmount} {_payGood ?? "nothing"} lands in {N(HoursToLanding)} h"
                    : PaymentWaiting ? $"payment waits, {StillAboard} still aboard" : "no flight out")
                + $", stock [{stock}], unwanted {_workshop.Inventory.UnwantedStockAmount()}, launches {Launches}, landings {Landings}";
        }

        private static CommerceFlightSpec Flight(RecipeSpec trade) => trade.Blueprint.GetSpec<CommerceFlightSpec>();

        private void Sign()
        {
            var flight = Flight(Trade);
            if (!_ledger.Sign(this, flight))
            {
                _workshop.SetRecipe(null);
                _refused = true;
                return;
            }

            var town = _ledger.TownOf(flight);
            _ledger.Rules.CountFavours();
            FlightsLeft = FlightsAgreed = town.FlightsIn(flight);
            Terms = town.Terms;
            _stage = town.StagesDone;
            Log($"signed {Trade.Id}: {FlightsAgreed} flights at {Terms}%");
        }

        private void OnTradeChanged(object sender, EventArgs e)
        {
            if (_packing != null)
            {
                foreach (var good in _packing.Ingredients) _workshop.Inventory.GiveExistingIgnoringCapacity(good.ToGoodAmount());
                Log("trade changed while packing: the crates are unpacked, haulers carry the goods back");
                _packing = null;
            }

            if (FlightsLeft > 0) Log($"contract cancelled with {FlightsLeft} flights left");
            FlightsLeft = 0;
            if (HasTrade) Sign();
        }

        /// <summary>Other docks send flights for the same stage. When it is done, or has enough of this good, the contract is over.</summary>
        private void FollowProject()
        {
            var flight = Flight(Trade);
            var town = _ledger.TownOf(flight);
            var wanted = town.StagesDone == _stage ? town.StillWants(flight.Sends) : 0;
            FlightsLeft = Mathf.Min(FlightsLeft, wanted);
            if (FlightsLeft > 0) return;
            Log("the stage has all it needs, the contract is over");
            EndContract();
        }

        private void EndContract()
        {
            FlightsLeft = 0;
            _workshop.SetRecipe(null);
        }

        private void OnProgressed(object sender, ProductionProgressedEventArgs e)
        {
            if (_packing != null || _workshop.ProductionProgress <= 0) return;
            _packing = Trade;
            Log("packing started: " + Trade.Id);
        }

        private void Launch()
        {
            var flight = Flight(Trade);
            var town = _ledger.TownOf(flight);
            _town = town.Id;
            _payGood = flight.IsProject ? null : Trade.Products[0].Id;
            _payAmount = flight.IsProject ? 0 : flight.PaymentAt(Terms);
            _landsOnDay = _time.DayNumberHoursFromNow(flight.FlightHours);
            _out = true;
            _landed = false;
            FlightsLeft--;
            _vehicle.Launch();
            Launches++;
            Log($"launched {Trade.Id}, back in {N(flight.FlightHours)} h with {_payAmount} {_payGood ?? "nothing"}, {FlightsLeft} flights left");
            _packing = null;
            _workshop.ResetProductionProgress(); // the crates were taken out of stock when packing started
            if (flight.IsProject)
            {
                _ledger.ProjectFlightSent(town, flight);
                if (town.StagesDone != _stage) FlightsLeft = 0;
            }

            _lastFlight = FlightsLeft == 0;
            if (_lastFlight) EndContract();
        }

        private void Land()
        {
            Landings++;
            _vehicle.Land();
            Log($"landed with {_payAmount} {_payGood ?? "nothing"}");
            if (_lastFlight) _ledger.ContractDone(_ledger.Rules[_town]);
            _landed = _out = _payGood != null;
        }

        /// <summary>The flight of a dock that was demolished lands here.</summary>
        private void TakeIn(GoodAmount payment)
        {
            _payGood = payment.GoodId;
            _payAmount = payment.Amount;
            _landsOnDay = _time.PartialDayNumber;
            _out = _landed = true;
            _lastFlight = false;
            _town = string.Empty; // only a last flight needs it
            Log($"took in {payment.Amount} {payment.GoodId} for a dock that is gone");
        }

        private void Unload()
        {
            var inventory = _workshop.Inventory;
            if (inventory.LimitedAmount(_payGood) == 0)
            {
                // The contract is over or another one was signed, so there is no room for this good. Haulers clear it as unwanted stock.
                inventory.GiveExistingIgnoringCapacity(new GoodAmount(_payGood, _payAmount));
                Log($"unloaded {_payAmount} {_payGood} of the contract before this one");
                _payAmount = 0;
            }
            else
            {
                var amount = Mathf.Min(_payAmount, inventory.UnreservedCapacity(_payGood));
                if (amount <= 0) return;
                inventory.GiveImported(new GoodAmount(_payGood, amount));
                _payAmount -= amount;
                Log($"unloaded {amount} {_payGood}, {_payAmount} still aboard");
            }

            if (_payAmount > 0) return;
            _payGood = null;
            _out = _landed = false;
        }

        /// <summary>Crates to send stand on one side while there are any, the payment on the other.</summary>
        private void ShowPiles()
        {
            var inventory = _workshop.Inventory;
            var crates = _workshop.ProductionProgress > 0;
            var payment = _landed;
            foreach (var good in inventory.Stock)
            {
                if (good.Amount <= 0) continue;
                if (inventory.OutputGoods.Contains(good.GoodId)) payment = true;
                else crates = true;
            }

            if (_crates.activeSelf != crates) _crates.SetActive(crates);
            if (_payment.activeSelf != payment) _payment.SetActive(payment);
        }

        private void Log(string text) => Debug.Log($"{Ledger.Mark}day {N(_time.PartialDayNumber)} {Who()}: {text}");

        private string Who()
        {
            var place = GetComponent<BlockObject>().Coordinates;
            return $"{GetComponent<TemplateSpec>().TemplateName} at {place.x},{place.y},{place.z}";
        }

        private static string N(float number) => number.ToString("0.##", CultureInfo.InvariantCulture);
    }
}
