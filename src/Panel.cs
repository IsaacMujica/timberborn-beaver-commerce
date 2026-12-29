using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Globalization;
using System.Linq;
using Timberborn.BaseComponentSystem;
using Timberborn.CoreUI;
using Timberborn.DropdownSystem;
using Timberborn.EntityPanelSystem;
using Timberborn.Goods;
using Timberborn.Localization;
using Timberborn.Workshops;
using UnityEngine;
using UnityEngine.UIElements;

namespace BeaverCommerce
{
    /// <summary>
    /// The dock's own choice of a trade, in place of the stock recipe list: what to send, what to receive, and the town when several fit.
    /// Below it the contract, the packing and the flight.
    /// </summary>
    public sealed class DockFragment : IEntityPanelFragment
    {
        /// <summary>Seconds between two looks at what may be signed. Other docks, scouts and Wonders change it.</summary>
        private const float LookEvery = .5f;

        private static readonly Color ButtonColor = new Color(.30f, .42f, .24f);
        private static readonly Color ButtonBorder = new Color(.80f, .68f, .40f, .45f);
        private static readonly Color ButtonText = new Color(.93f, .89f, .78f);

        private readonly ILoc _loc;
        private readonly Ledger _ledger;
        private readonly TownsWindow _window;
        private readonly IGoodService _goods;
        private readonly GiftLocker _gifts;
        private readonly VisualElementInitializer _initializer;
        private readonly DropdownItemsSetter _items;
        private readonly List<string> _lines = new List<string>();
        private readonly List<string> _sentByOthers = new List<string>();
        private ChoiceList _send;
        private ChoiceList _receive;
        private ChoiceList _town;
        private VisualElement _root;
        private VisualElement _lists;
        private Label _text;
        private Button _sign;
        private Button _cancel;
        private TradeDock _dock;
        private Manufactory _workshop;
        private Refusal _refusal;
        private string _shown;
        private float _lookAt;

        public DockFragment(ILoc loc, Ledger ledger, TownsWindow window, IGoodService goods, GiftLocker gifts, VisualElementInitializer initializer, DropdownItemsSetter items)
        {
            _loc = loc;
            _ledger = ledger;
            _window = window;
            _goods = goods;
            _gifts = gifts;
            _initializer = initializer;
            _items = items;
        }

        private TradeChoice Choice => _dock.Choice;

        public VisualElement InitializeFragment()
        {
            _root = new NineSliceVisualElement();
            _root.AddToClassList("entity-sub-panel");
            _root.AddToClassList("bg-sub-box--green");
            _lists = new VisualElement { style = { flexDirection = FlexDirection.Row, justifyContent = Justify.SpaceBetween } };
            _send = AddList(_lists, "BeaverCommerce.Send", "BeaverCommerce.Any", () => Choice.Sendable, () => Choice.Sends, good => Choice.Send(good), (good, _) => GoodName(good), GoodIcon);
            _receive = AddList(_lists, "BeaverCommerce.Receive", "BeaverCommerce.Any", () => Choice.Receivable, () => Choice.Gets, gets => Choice.Receive(gets), GetsName, GetsIcon);
            _send.Box.style.width = _receive.Box.style.width = Length.Percent(49);
            _root.Add(_lists);
            _town = AddList(_root, "BeaverCommerce.With", null, () => Choice.Fitting.Select(offer => offer.Id), () => Choice.Picked?.Id, id => Choice.Take(id), TownName, _ => GetsIcon(Choice.Gets));
            _text = new Label();
            _text.AddToClassList("entity-panel__text");
            _text.style.whiteSpace = WhiteSpace.Normal;
            _text.style.marginTop = 4;
            _root.Add(_text);
            _root.Add(_sign = MakeButton("BeaverCommerce.Sign", Sign));
            _root.Add(_cancel = MakeButton("BeaverCommerce.Cancel", Cancel));
            _root.Add(MakeButton("BeaverCommerce.Towns", () => _window.Show(_workshop)));
            _root.ToggleDisplayStyle(false);
            return _root;
        }

        public void ShowFragment(BaseComponent entity)
        {
            _dock = entity.GetComponent<TradeDock>();
            if (!_dock) return;
            _workshop = entity.GetComponent<Manufactory>();
            _shown = null;
            _lookAt = 0;
            UpdateFragment();
        }

        public void ClearFragment()
        {
            foreach (var list in new[] { _send, _receive, _town }) list.Clear();
            _dock = null;
            _workshop = null;
            _root.ToggleDisplayStyle(false);
        }

        public void UpdateFragment()
        {
            _root.ToggleDisplayStyle(_dock);
            if (!_dock) return;
            if (Time.unscaledTime >= _lookAt) Look();
            _lines.Clear();
            if (_dock.HasTrade) AddContract();
            else AddOffer();
            AddFlight();
            var text = string.Join("\n", _lines);
            if (text == _shown) return;
            _shown = text;
            _text.text = text;
        }

        /// <summary>Finds out what may be signed now, and brings the lists and buttons in step with it.</summary>
        private void Look()
        {
            _lookAt = Time.unscaledTime + LookEvery;
            _sentByOthers.Clear();
            _refusal = Refusal.None;
            if (_dock.HasTrade)
            {
                var flight = _dock.Trade.Blueprint.GetSpec<CommerceFlightSpec>();
                Choice.Show(MakeOffer(_dock.Trade, flight));
            }
            else
            {
                var offers = new List<TradeOffer>();
                foreach (var (trade, flight, refusal) in _ledger.Look(_dock, _workshop.ProductionRecipes))
                {
                    // What only lacks science stays in the lists: the player sees the price and why the button is off.
                    if (refusal == Refusal.None || refusal == Refusal.NotEnoughScience) offers.Add(MakeOffer(trade, flight));
                    if (refusal == Refusal.SameGood && !_sentByOthers.Contains(flight.Sends)) _sentByOthers.Add(flight.Sends);
                    if (refusal == Refusal.TooManyDocks) _refusal = refusal;
                }

                Choice.SetOffers(offers);
            }

            Redraw();
        }

        private void Redraw()
        {
            var free = !_dock.HasTrade;
            _lists.ToggleDisplayStyle(!free || Choice.Offers.Count > 0);
            _send.Draw(free);
            _receive.Draw(free);
            var severalTowns = free && Choice.Fitting.Skip(1).Any();
            _town.Box.ToggleDisplayStyle(severalTowns);
            if (severalTowns) _town.Draw(true);
            _sign.ToggleDisplayStyle(free && Choice.Offers.Count > 0);
            _sign.SetEnabled(Choice.Picked != null && MissingScience() == 0);
            _sign.style.opacity = _sign.enabledSelf ? 1 : .45f;
            _cancel.ToggleDisplayStyle(!free);
        }

        private void Sign()
        {
            if (Choice.Picked == null) return;
            _dock.Choose(TradeOf(Choice.Picked.Id));
            Look();
        }

        private void Cancel()
        {
            _dock.Choose(null);
            Look();
        }

        private TradeOffer MakeOffer(RecipeSpec trade, CommerceFlightSpec flight) => flight.IsProject
            ? new TradeOffer(trade.Id, flight.Sends, TradeChoice.ForProject(flight.Town), 0)
            : new TradeOffer(trade.Id, flight.Sends, trade.Products[0].Id, flight.PaymentAt(_ledger.TownOf(flight).Terms));

        private RecipeSpec TradeOf(string id) => _workshop.ProductionRecipes.First(trade => trade.Id == id);

        private int MissingScience()
        {
            var flight = TradeOf(Choice.Picked.Id).Blueprint.GetSpec<CommerceFlightSpec>();
            return _ledger.MissingScience(flight);
        }

        private string GoodName(string id) => _goods.GetGood(id).PluralDisplayName.Value;

        private Sprite GoodIcon(string id) => _goods.GetGood(id).IconSmall.Value;

        private string GetsName(string gets, bool selected)
        {
            var town = TradeChoice.ProjectOf(gets);
            if (town == null) return GoodName(gets);
            var name = _ledger.NameOf(_ledger.Rules[town]);
            return selected ? name : Text("BeaverCommerce.ForProject", name); // the closed list has no room for more, and the text below it says the rest
        }

        private Sprite GetsIcon(string gets)
        {
            var town = TradeChoice.ProjectOf(gets);
            return town == null ? GoodIcon(gets) : _gifts.IconOf(town);
        }

        private string TownName(string id, bool selected)
        {
            var flight = TradeOf(id).Blueprint.GetSpec<CommerceFlightSpec>();
            var town = _ledger.TownOf(flight);
            return flight.IsProject ? _ledger.NameOf(town) : Text("BeaverCommerce.TownPays", _ledger.NameOf(town), flight.PaymentAt(town.Terms));
        }

        /// <summary>What the chosen trade would bring, or what is still to choose, or why there is nothing to choose.</summary>
        private void AddOffer()
        {
            if (Choice.Offers.Count == 0)
            {
                if (_refusal != Refusal.None) Add("BeaverCommerce.Refused." + _refusal, string.Empty, TradeRules.MaxDocks);
                else Add(_ledger.Rules.Towns.Any(_ledger.Rules.IsFounded) ? "BeaverCommerce.NothingLeft" : "BeaverCommerce.NoTown");
            }
            else if (Choice.Picked == null) Add("BeaverCommerce.Choose");
            else
            {
                var trade = TradeOf(Choice.Picked.Id);
                var flight = trade.Blueprint.GetSpec<CommerceFlightSpec>();
                var town = _ledger.TownOf(flight);
                if (flight.IsProject)
                {
                    Add("BeaverCommerce.ProjectOffer", _ledger.NameOf(town), _ledger.StageName(town, town.StagesDone), _window.Load(trade), town.FlightsIn(flight));
                    if (town.ScienceDue(flight) > 0) Add("BeaverCommerce.ProjectScience", town.ScienceDue(flight));
                    if (MissingScience() > 0) Add("BeaverCommerce.MissingScience", MissingScience());
                }
                else
                {
                    Add("BeaverCommerce.OfferFrom", _ledger.NameOf(town));
                    _lines.Add(_window.Offer(town, trade, flight));
                }
            }

            if (_sentByOthers.Count > 0) Add("BeaverCommerce.SentByOthers", string.Join(", ", _sentByOthers.Select(GoodName)));
        }

        private void AddContract()
        {
            if (!_dock.Enabled)
            {
                Add("BeaverCommerce.WhenBuilt");
                return;
            }

            var flight = _dock.Trade.Blueprint.GetSpec<CommerceFlightSpec>();
            var town = _ledger.NameOf(_ledger.TownOf(flight));
            var number = _dock.FlightsAgreed - _dock.FlightsLeft + 1;
            if (flight.IsProject)
            {
                var project = _ledger.TownOf(flight);
                Add("BeaverCommerce.ProjectContract", town, _ledger.StageName(project, project.StagesDone), project.SentInStage, Town.StageFlights, _dock.FlightsLeft);
            }
            else Add("BeaverCommerce.Contract", town, number, _dock.FlightsAgreed, _window.Good(_dock.Trade.Products[0].Id, flight.PaymentAt(_dock.Terms)), _dock.Terms);
            if (_dock.WaitsForOthers) Add("BeaverCommerce.ProjectWaits");
            else Add("BeaverCommerce.Packing", Mathf.Min(100, _dock.Packed * 100));
        }

        private void AddFlight()
        {
            if (_dock.InFlight)
            {
                if (_dock.PayGood == null) Add("BeaverCommerce.FlightHome", _dock.HoursToLanding);
                else Add("BeaverCommerce.InFlight", _window.Good(_dock.PayGood, _dock.PayAmount), _dock.HoursToLanding);
            }
            else if (_dock.StillAboard > 0) Add("BeaverCommerce.StillAboard", _dock.StillAboard);
            else if (_dock.PaymentWaiting) Add("BeaverCommerce.PaymentWaiting");
        }

        private void Add(string key, params object[] values) => _lines.Add(Text(key, values));

        private string Text(string key, params object[] values) => string.Format(CultureInfo.InvariantCulture, _loc.T(key), values);

        private ChoiceList AddList(VisualElement parent, string title, string none, Func<IEnumerable<string>> values, Func<string> get, Action<string> set, Func<string, bool, string> name, Func<string, Sprite> icon)
        {
            var list = new ChoiceList(_loc.T(title), none == null ? null : _loc.T(none), _items, values, get, value =>
            {
                set(value);
                _lookAt = 0; // the other list follows in the next frame, when the game has closed this one
            }, name, icon);
            _initializer.InitializeVisualElement(list.Box);
            parent.Add(list.Box);
            return list;
        }

        private Button MakeButton(string text, Action onClick)
        {
            var button = new Button(onClick) { text = _loc.T(text) };
            var style = button.style;
            style.height = 26;
            style.marginTop = 6;
            style.unityTextAlign = TextAnchor.MiddleCenter;
            style.backgroundColor = ButtonColor;
            style.color = ButtonText;
            style.borderTopWidth = style.borderBottomWidth = style.borderLeftWidth = style.borderRightWidth = 1;
            style.borderTopColor = style.borderBottomColor = style.borderLeftColor = style.borderRightColor = ButtonBorder;
            return button;
        }

        /// <summary>One of the game's own drop-down lists with a title above it. The first entry takes the choice back, where there is one.</summary>
        private sealed class ChoiceList : IExtendedDropdownProvider
        {
            private const string Nothing = "";

            private readonly Dropdown _dropdown = new Dropdown();
            private readonly DropdownItemsSetter _setter;
            private readonly string _none;
            private readonly Func<IEnumerable<string>> _values;
            private readonly Func<string> _get;
            private readonly Action<string> _set;
            private readonly Func<string, bool, string> _name;
            private readonly Func<string, Sprite> _icon;
            private readonly List<string> _shown = new List<string>();
            private string _selected;

            public ChoiceList(string title, string none, DropdownItemsSetter setter, Func<IEnumerable<string>> values, Func<string> get, Action<string> set,
                Func<string, bool, string> name, Func<string, Sprite> icon)
            {
                _none = none;
                _setter = setter;
                _values = values;
                _get = get;
                _set = set;
                _name = name;
                _icon = icon;
                var label = new Label(title);
                label.AddToClassList("entity-panel__text");
                Box.Add(label);
                Box.Add(_dropdown);
            }

            public VisualElement Box { get; } = new VisualElement();

            public IReadOnlyList<string> Items => _shown;

            public string GetValue() => _get() ?? Nothing;

            public void SetValue(string value) => _set(value == Nothing ? null : value);

            public string FormatDisplayText(string value, bool selected) => value == Nothing ? _none : _name(value, selected);

            public Sprite GetIcon(string value) => value == Nothing ? null : _icon(value);

            public ImmutableArray<string> GetItemClasses(string value) => ImmutableArray<string>.Empty;

            /// <summary>Hands the entries to the game's list, only when they changed: that closes the list if it is open.</summary>
            public void Draw(bool free)
            {
                _dropdown.SetEnabled(free);
                var values = (_none == null ? _values() : _values().Prepend(Nothing)).ToList();
                if (_selected == GetValue() && values.SequenceEqual(_shown)) return;
                _shown.Clear();
                _shown.AddRange(values);
                _selected = GetValue();
                _setter.SetItems(_dropdown, this);
            }

            public void Clear()
            {
                if (_selected == null) return;
                _dropdown.ClearItems();
                _shown.Clear();
                _selected = null;
            }
        }
    }
}
