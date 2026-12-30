using System;
using System.Collections.Generic;
using System.Linq;
using Timberborn.BaseComponentSystem;
using Timberborn.Characters;
using Timberborn.CoreUI;
using Timberborn.EntityPanelSystem;
using Timberborn.Goods;
using Timberborn.ScienceSystem;
using UnityEngine;
using UnityEngine.UIElements;

namespace BeaverExpeditions
{
    /// <summary>Packing at home, and the team's last letter while it is away. It shows only what a letter told, never what happens right now.</summary>
    public sealed class ScoutPostFragment : IEntityPanelFragment
    {
        private readonly IGoodService _goods;
        private readonly ScienceService _science;
        private readonly RiverTexts _texts;
        private readonly RiverLog _log;
        private readonly MapWindow _map;
        private readonly List<string> _lines = new List<string>();
        private readonly List<(VisualElement Element, Func<bool> Visible)> _parts = new List<(VisualElement, Func<bool>)>();
        private readonly List<(TextElement Label, Func<string> Text)> _values = new List<(TextElement, Func<string>)>();
        private VisualElement _root;
        private Label _text;
        private Button _choice1;
        private Button _choice2;
        private News _choicesOf;
        private string _shown;
        private List<int> _titles = new List<int>();
        private ScoutPost _post;

        public ScoutPostFragment(IGoodService goods, ScienceService science, RiverTexts texts, RiverLog log, MapWindow map)
        {
            _goods = goods;
            _science = science;
            _texts = texts;
            _log = log;
            _map = map;
        }

        private Expedition<Character> Trip => _post.Trip;

        private TripPlan Plan => _post.Plan;

        private bool LetterIsOpen => Trip.Letter == LetterState.Unread && Trip.Open != null;

        public VisualElement InitializeFragment()
        {
            _root = new NineSliceVisualElement();
            _root.AddToClassList("entity-sub-panel");
            _root.AddToClassList("bg-sub-box--green");
            AddRow("Pack.Level", () => _texts.T("Part", Plan.Level, _texts.T($"Part.{Plan.Level}.Name")), (plan, by) => plan.ChangeLevel(by));
            AddRow("Pack.Food", () => _texts.T("Pack.Days", Plan.FoodDays, Plan.MostFoodDays(_titles)), (plan, by) => plan.ChangeFood(by));
            AddRow("Pack.FoodKind", () => Name(Plan.TakesTravelFood ? _post.Spec.TravelFood : _post.Spec.Food), (plan, _) => plan.ChangeFoodKind(), () => _post.HasTravelFood);
            AddRow("Pack.Letters", () => Plan.Letters.ToString(), (plan, by) => plan.ChangeLetters(by));
            AddRow("Pack.Book", () => Plan.TakesBook ? OneOf(_post.Spec.Book) : _texts.T("Pack.NoBook"), (plan, _) => plan.ChangeBook(), () => ExpeditionSettings.Books);
            AddRow("Pack.Medicine", () => Plan.Medicine.ToString(), (plan, by) => plan.ChangeMedicine(by));
            AddRow("Pack.Bundles", () => Plan.Bundles.ToString(), (plan, by) => plan.ChangeBundles(by));
            AddRow("Pack.BestBundle", () => Name(_post.Spec.Bundles[Plan.BestBundle - 1]), (plan, by) => plan.ChangeBestBundle(by));
            AddRow("Pack.Order", () => _texts.T(Plan.Bold ? "Pack.Bold" : "Pack.Careful"), (plan, _) => plan.ChangeOrder());
            _text = new Label();
            _text.AddToClassList("entity-panel__text");
            _text.style.whiteSpace = WhiteSpace.Normal;
            _text.style.marginTop = 4;
            _root.Add(_text);
            AddButton("Send", () => _post.Send(), () => !Trip.IsRunning && _post.WhatIsMissing() == Obstacle.None);
            _choice1 = AddButton("Send", () => _post.Reply(1), () => LetterIsOpen);
            _choice2 = AddButton("Send", () => _post.Reply(2), () => LetterIsOpen);
            AddButton("CallHome", () => _post.CallHome(), () => !Trip.IsRescue && Trip.State == TripState.Out || Trip.State == TripState.Gathering);
            AddSupplies("Supply.Home", false);
            AddSupplies("Supply.GoOn", true);
            var rescue = AddButton("Rescue.Team", () => _post.AskForRescue(), () => _post.Advice == Advice.Rescue && (_post.Rescuers() || _post.RescueCamp() >= 0));
            _values.Add((rescue, RescueText));
            AddButton("Map", () => _map.Show(_post.Way), () => true);
            foreach (var (key, action, away) in TestTools.All)
            {
                // Their words are in the test mod, so they are read only when it is there.
                var button = AddButton(null, () => action(_post, _log), () => _post.Spec.TestButtons && Trip.HasLeft == away);
                _values.Add((button, () => _texts.T(key)));
            }

            _root.ToggleDisplayStyle(false);
            return _root;
        }

        public void ShowFragment(BaseComponent entity)
        {
            _post = entity.GetComponent<ScoutPost>();
            _shown = null;
            _choicesOf = null;
            UpdateFragment();
        }

        public void ClearFragment()
        {
            _post = null;
            _root.ToggleDisplayStyle(false);
        }

        public void UpdateFragment()
        {
            var visible = _post && _post.Enabled;
            _root.ToggleDisplayStyle(visible);
            if (!visible) return;
            _lines.Clear();
            _titles = _post.BestTitles();
            if (Trip.IsRunning) AddTrip();
            else AddHome();
            var text = string.Join("\n", _lines);
            if (text != _shown) _text.text = _shown = text;
            if (LetterIsOpen && _choicesOf != Trip.Open)
            {
                _choicesOf = Trip.Open;
                _choice1.text = "1. " + _texts.Choice(Trip.Open.Event, 0);
                _choice2.text = "2. " + _texts.Choice(Trip.Open.Event, 1);
            }

            foreach (var (element, isVisible) in _parts) element.ToggleDisplayStyle(isVisible());
            foreach (var (label, value) in _values)
            {
                if (label.style.display != DisplayStyle.None) label.text = value();
            }
        }

        private void AddHome()
        {
            Add("Team", _post.Number);
            var crew = _post.BestCrew(Plan.Crew);
            if (crew.Count > 0) Add("Crew", string.Join(", ", crew.Select(beaver => $"{beaver.FirstName} ({_texts.Title(beaver.GetComponent<ScoutRecord>().Title)})")));
            var advised = RiverRules.AdvisedTitles(Plan.Level);
            Add("Advised", Plan.Crew, advised.Count == 0 ? _texts.T("Advised.Anybody") : string.Join(", ", advised.Select(_texts.Title)));
            var way = _post.DaysOfWay;
            Add("Way", way);
            if (Plan.FoodDays <= Plan.TooFewDays(way)) Add("Way.TooFar", Plan.FoodDays);
            if (Plan.TakesTravelFood) Add("Pack.TravelFood");
            if (ExpeditionSettings.Books) AddBookAdvice();
            _lines.Add(string.Join("   ", _post.Supplies(_titles).Where(supply => supply.Value > 0).Select(supply => $"{Name(supply.Key)} {_post.Stock(supply.Key)}/{supply.Value}")));
            if (Plan.Bundles > _titles.Count(title => title >= 1)) Add("BundlesNeedTitle", _texts.Title(1));
            Add("Price", _post.Price(_titles), _science.SciencePoints);
            var missing = _post.WhatIsMissing();
            if (missing != Obstacle.None) Add("Missing." + missing, Plan.Crew, _texts.Title(RiverRules.LeaderTitle(Plan.Level)));
            if (_log.Journal.Count > 0) _lines.Add("\n" + _texts.Entry(_log.Journal[_log.Journal.Count - 1]));
        }

        /// <summary>What the team will miss, before it leaves. Never shown for a trip that a team can do as well without.</summary>
        private void AddBookAdvice()
        {
            if (Plan.Bold && Plan.Letters == 0) Add("Pack.NoPaper");
            if (Plan.TakesBook || RiverRules.Harder(Plan.Level) <= 0) return;
            Add("NoBook." + Plan.Level, OneOf(_post.Spec.Book));
            var isLast = Plan.Level == RiverRules.Levels;
            if (isLast && _log.InPart(Plan.Level).Any(place => _log.Book.Places[place].Kind == PlaceKind.City && !_log.Found.Contains(place))) Add("NoBook.City");
        }

        private void AddTrip()
        {
            if (Trip.State == TripState.Gathering)
            {
                Add("State.Gathering", Trip.Scouts.Count(scout => scout.Ready), Trip.Scouts.Count);
                return;
            }

            var names = string.Join(", ", Trip.Scouts.Where(scout => scout.Beaver).Select(scout => scout.Beaver.FirstName));
            if (Trip.State == TripState.Searching)
            {
                Add("State.Searching", names, Trip.Missing);
                AddAdvice();
                return;
            }

            if (Trip.IsRescue)
            {
                Add("State.Rescue", _post.Helps, names);
                return;
            }

            Add("State.Away", _texts.T($"Part.{Trip.Level}.Name"), names);
            var report = Trip.LastReport;
            if (report != null && report.DaysHome > 0)
            {
                Add("Report", _post.Now - report.Day, report.Scouts, report.DaysHome, report.SupplyDays);
                if (report.Hurt > 0) Add("Report.Hurt", report.Hurt);
                Add(report.Letters > 0 ? "Report.Letters" : "Report.NoLetters", report.Letters);
                if (Trip.Book >= TripBook.Whole) Add(report.BookIsWhole ? "Report.Book" : "Report.WornBook", OneOf(_post.Spec.Book));
            }
            else Add("Report.None");

            if (LetterIsOpen) _lines.Add("\n" + _texts.Letter(Trip));
            else if (Trip.WaitsForCarrier) Add("WaitsForCarrier");
            else if (Trip.Scouts.Any(scout => scout.Place == ScoutPlace.CarryingAnswer)) Add("AnswerOnItsWay");
            if (Trip.SupplyPart > 0) Add("SuppliesWait", _texts.T($"Part.{Trip.SupplyPart}.Name"));
            AddAdvice();
        }

        private void AddAdvice()
        {
            if (_post.HelpIsOnItsWay) Add("HelpIsComing");
            else if (_post.Advice != Advice.None) _lines.Add("\n<b>" + _texts.T("Advice." + _post.Advice) + "</b>");
        }

        private string RescueText()
        {
            var team = _post.Rescuers();
            return team ? _texts.T("Rescue.Team", team.Number, _post.RescuePrice) : _texts.T("Rescue.Camp", _texts.PlaceName(_post.RescueCamp()), _post.RescuePrice);
        }

        private void AddSupplies(string key, bool toGoOn)
        {
            var button = AddButton(key, () => _post.OrderSupplies(toGoOn), () => _post.Supplier(toGoOn) >= 0);
            _values.Add((button, () => _texts.T(key, _texts.PlaceName(_post.Supplier(toGoOn)), _post.SupplyPrice(_post.Supplier(toGoOn), toGoOn))));
        }

        private string Name(string good) => _goods.GetGood(good).PluralDisplayName.Value;

        private string OneOf(string good) => _goods.GetGood(good).DisplayName.Value;

        private void Add(string key, params object[] values) => _lines.Add(_texts.T(key, values));

        /// <summary>A name, the value, and a button on each side of it.</summary>
        private void AddRow(string key, Func<string> value, Action<TripPlan, int> change, Func<bool> visible = null)
        {
            var row = new VisualElement();
            row.style.flexDirection = FlexDirection.Row;
            row.style.alignItems = Align.Center;
            var name = Look.Line(_texts.T(key));
            name.style.width = 92;
            var label = Look.Line(string.Empty);
            label.style.flexGrow = 1;
            label.style.flexShrink = 1;
            label.style.unityTextAlign = TextAnchor.MiddleCenter;
            row.Add(name);
            row.Add(Step("-", () => _post.ChangePlan(plan => change(plan, -1))));
            row.Add(label);
            row.Add(Step("+", () => _post.ChangePlan(plan => change(plan, 1))));
            _values.Add((label, value));
            _parts.Add((row, () => !Trip.IsRunning && (visible == null || visible())));
            _root.Add(row);
        }

        private Button Step(string sign, Action onClick)
        {
            var button = Look.Button(sign, () => Press(onClick));
            button.style.width = 26;
            button.style.marginTop = 2;
            return button;
        }

        private Button AddButton(string key, Action onClick, Func<bool> visible)
        {
            var button = Look.Button(key == null ? string.Empty : _texts.T(key), () => Press(onClick));
            _parts.Add((button, visible));
            _root.Add(button);
            return button;
        }

        private void Press(Action onClick)
        {
            if (!_post) return;
            onClick();
            UpdateFragment();
        }
    }
}
