using System;
using System.Collections.Generic;
using System.Linq;
using Timberborn.BaseComponentSystem;
using Timberborn.CoreUI;
using Timberborn.EntityPanelSystem;
using Timberborn.Goods;
using UnityEngine.UIElements;

namespace BeaverExpeditions
{
    /// <summary>A line about who trains in the yard.</summary>
    public sealed class GymFragment : IEntityPanelFragment
    {
        private readonly RiverTexts _texts;
        private Label _text;
        private ScoutGym _gym;

        public GymFragment(RiverTexts texts) => _texts = texts;

        public VisualElement InitializeFragment()
        {
            _text = new Label();
            _text.AddToClassList("entity-panel__text");
            _text.style.whiteSpace = WhiteSpace.Normal;
            _text.ToggleDisplayStyle(false);
            return _text;
        }

        public void ShowFragment(BaseComponent entity) => _gym = entity.GetComponent<ScoutGym>();

        public void ClearFragment()
        {
            _gym = null;
            _text.ToggleDisplayStyle(false);
        }

        public void UpdateFragment()
        {
            var visible = _gym && _gym.Enterable.Enabled;
            _text.ToggleDisplayStyle(visible);
            if (visible) _text.text = _texts.T(_gym.HasTeacher ? "Gym.Teacher" : "Gym", _gym.Training, _gym.Places, _texts.Title(_gym.TeachesUpTo));
        }
    }

    /// <summary>The next part of the road, what it takes, and the loan.</summary>
    public sealed class RoadFragment : IEntityPanelFragment
    {
        private readonly RiverTexts _texts;
        private readonly RiverLog _log;
        private readonly IGoodService _goods;
        private VisualElement _root;
        private Label _text;
        private Button _build;
        private Button _loan;
        private Button _cancel;
        private RoadStation _station;

        public RoadFragment(RiverTexts texts, RiverLog log, IGoodService goods)
        {
            _texts = texts;
            _log = log;
            _goods = goods;
        }

        public VisualElement InitializeFragment()
        {
            _root = new NineSliceVisualElement();
            _root.AddToClassList("entity-sub-panel");
            _root.AddToClassList("bg-sub-box--green");
            _text = new Label();
            _text.AddToClassList("entity-panel__text");
            _text.style.whiteSpace = WhiteSpace.Normal;
            _root.Add(_text);
            _build = Add(() => _station.Begin(false));
            _loan = Add(() => _station.Begin(true));
            _cancel = Add(() => _station.Cancel());
            _cancel.text = _texts.T("Road.Cancel");
            _root.ToggleDisplayStyle(false);
            return _root;
        }

        public void ShowFragment(BaseComponent entity) => _station = entity.GetComponent<RoadStation>();

        public void ClearFragment()
        {
            _station = null;
            _root.ToggleDisplayStyle(false);
        }

        public void UpdateFragment()
        {
            var visible = _station && _station.Enabled;
            _root.ToggleDisplayStyle(visible);
            if (!visible) return;
            var next = _station.NextPart;
            var isBuilding = _station.Part > 0;
            var lender = isBuilding || next == 0 ? -1 : _station.LenderFor(next);
            _cancel.ToggleDisplayStyle(isBuilding);
            _build.ToggleDisplayStyle(!isBuilding && next > 0);
            _loan.ToggleDisplayStyle(lender >= 0);
            var lines = new List<string> { _texts.T("Road.Speed", _station.Way.RoadSpeed) };
            if (_log.Roads.Count > 0) lines.Add(_texts.T("Road.Parts", string.Join(", ", _log.Roads.Keys.OrderBy(part => part))));
            if (isBuilding)
            {
                lines.Add(_texts.T("Road.Building", _station.Part, _texts.T($"Part.{_station.Part}.Name")));
                lines.AddRange(_station.Cost(_station.Part, _station.Lender >= 0).Select(good => $"{Name(good.Key)} {_station.Inventory.AmountInStock(good.Key)}/{good.Value}"));
            }
            else if (next == 0) lines.Add(_texts.T(_log.Roads.Count == RiverRules.Levels ? "Road.Done" : "Road.NeedsCamp"));
            else
            {
                _build.text = _texts.T("Road.Build", next, Goods(next, false));
                if (lender >= 0) _loan.text = _texts.T("Road.Loan", _texts.PlaceName(lender), Goods(next, true), RiverRules.LoanDays(_station.Way, next));
            }

            _text.text = string.Join("\n", lines);
        }

        private string Goods(int part, bool withLoan) => string.Join(", ", _station.Cost(part, withLoan).Select(good => $"{good.Value} {Name(good.Key)}"));

        private string Name(string good) => _goods.GetGood(good).PluralDisplayName.Value;

        private Button Add(Action onClick)
        {
            var button = Look.Button(string.Empty, () =>
            {
                if (!_station) return;
                onClick();
                UpdateFragment();
            });
            _root.Add(button);
            return button;
        }
    }
}
