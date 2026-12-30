using System;
using System.Linq;
using Timberborn.CoreUI;
using Timberborn.GameCycleSystem;
using Timberborn.HazardousWeatherSystem;
using Timberborn.Localization;
using Timberborn.WeatherSystem;
using UnityEngine;
using UnityEngine.UIElements;

namespace BeaverExpeditions
{
    /// <summary>The river as far as the town knows it, the camps, the lookout and the journal, in the game's own message window.</summary>
    public sealed class MapWindow
    {
        private const int Width = 860;
        private const int JournalShown = 20;
        private static readonly Color River = new Color(.35f, .60f, .66f);
        private static readonly Color Edge = new Color(.80f, .68f, .40f, .6f);
        private static readonly Color PlaceFill = new Color(.42f, .33f, .20f);
        private static readonly Color CampFill = new Color(.25f, .42f, .22f);
        private static readonly Color CityFill = new Color(.62f, .45f, .14f);
        private static readonly Color GoalFill = new Color(.20f, .40f, .46f);
        private static readonly Color UnknownFill = new Color(0, 0, 0, .25f);

        private readonly DialogBoxShower _dialogs;
        private readonly ILoc _loc;
        private readonly RiverLog _log;
        private readonly RiverTexts _texts;
        private readonly WeatherService _weather;
        private readonly HazardousWeatherService _hazard;
        private readonly GameCycleService _cycle;
        private DialogBox _open;

        public MapWindow(DialogBoxShower dialogs, ILoc loc, RiverLog log, RiverTexts texts, WeatherService weather, HazardousWeatherService hazard, GameCycleService cycle)
        {
            _dialogs = dialogs;
            _loc = loc;
            _log = log;
            _texts = texts;
            _weather = weather;
            _hazard = hazard;
            _cycle = cycle;
        }

        /// <summary>Opens the river in Better Maps. Set only when that mod can show it.</summary>
        public Action OnMaps { get; set; }

        /// <summary>With a part, the page starts at it.</summary>
        public void Show(FactionWay way, int part = 0)
        {
            var page = new ScrollView { style = { maxHeight = 600 } };
            Fill(page, way);
            _open = _dialogs.Create().SetMessage(_texts.T("Map")).AddContent(page).SetMaxWidth(Width).Show();
            var title = page.Q(PartName(part));
            if (title != null) page.schedule.Execute(() => page.scrollOffset = new Vector2(0, title.layout.y)).StartingIn(50); // it has no place yet
        }

        private void ShowOnMaps()
        {
            _open.Close();
            OnMaps();
        }

        private static string PartName(int part) => "RiverPart" + part;

        private void Fill(VisualElement page, FactionWay way)
        {
            page.Clear();
            if (OnMaps != null) page.Add(Look.Button(_texts.T("Map.Show"), ShowOnMaps));
            page.Add(Look.Line(_texts.T("Map.Totals", _log.Trips, _log.Found.Count, _log.Book.Places.Count, _log.Lost, _log.Keepsakes, _log.Trust)));
            if (_log.Rivers > 0) page.Add(Look.Line(_texts.T("Map.Rivers", _log.Rivers)));
            page.Add(Look.Line(Forecast()));
            AddChoice(page, way);
            for (var part = 1; part <= RiverRules.Levels; part++) AddPart(page, part, way);
            AddLists(page);
            AddJournal(page);
        }

        /// <summary>At the source the town decides once for this river, and can look for a new one later.</summary>
        private void AddChoice(VisualElement page, FactionWay way)
        {
            if (_log.CanChoose)
            {
                AddTitle(page, _texts.T("Source"));
                page.Add(Look.Line(_texts.T("Source.About")));
                foreach (var ending in new[] { Ending.GateOpened, Ending.SpringPlanted }) page.Add(Look.Button(_texts.T("Source." + ending), () => Change(() => _log.Choose(ending))));
            }
            else if (_log.HasChosen)
            {
                AddTitle(page, _texts.T("Source"));
                page.Add(Look.Line(_texts.T("Source.Done")));
                if (_log.CanStartAgain)
                {
                    page.Add(Look.Button(_texts.T("NewRiver"), () => _dialogs.Create().SetMessage(_texts.T("NewRiver.Sure")).SetConfirmButton(() => Change(_log.StartAgain)).SetDefaultCancelButton().Show()));
                }
            }

            void Change(Action what)
            {
                what();
                Fill(page, way);
            }
        }

        private void AddLists(VisualElement page)
        {
            if (_log.Scouts.Count == 0) return;
            AddTitle(page, _texts.T("Best.Scouts"));
            for (var index = 0; index < _log.Scouts.Count; index++)
            {
                var scout = _log.Scouts[index];
                page.Add(Look.Line(_texts.T("Best.Scout", index + 1, scout.Name, _texts.Title(RiverRules.Title(scout.Points)), scout.Trips, scout.Farthest)));
            }

            AddTitle(page, _texts.T("Best.Teams"));
            foreach (var team in _log.Teams.OrderByDescending(team => team.Value.Places)) page.Add(Look.Line(_texts.T("Best.Team", team.Key, team.Value.Trips, team.Value.Places, team.Value.Lost)));
        }

        private static void AddTitle(VisualElement page, string text, string name = null)
        {
            var title = Look.Line(text, 18, true);
            title.name = name;
            title.style.marginTop = 12;
            page.Add(title);
        }

        private void AddPart(VisualElement page, int part, FactionWay way)
        {
            AddTitle(page, _texts.T("Part", part, _texts.T($"Part.{part}.Name")), PartName(part));
            var known = _log.Known(part);
            var road = _log.HasRoad(part);
            page.Add(Look.Line(_texts.T(road ? "Map.PartRoad" : "Map.Part", _texts.T($"Part.{part}.About"), RiverRules.Stretch(way, part, known, road), road ? way.RoadSpeed : 1 + way.KnownBoost * known)));
            if (known <= 0) return;
            page.Add(Look.Line(Camp(part)));

            var band = new VisualElement();
            band.style.flexDirection = FlexDirection.Row;
            band.style.flexWrap = Wrap.Wrap;
            band.style.marginTop = 4;
            band.style.borderLeftWidth = 6;
            band.style.borderLeftColor = River;
            band.style.paddingLeft = 6;
            foreach (var place in _log.InPart(part)) band.Add(Tile(place));
            page.Add(band);
        }

        private VisualElement Tile(int place)
        {
            var kind = _log.Book.Places[place].Kind;
            var isKnown = _log.Found.Contains(place);
            var tile = new VisualElement();
            var style = tile.style;
            style.width = 196;
            style.minHeight = 54;
            style.marginRight = style.marginBottom = 4;
            style.paddingLeft = style.paddingRight = 5;
            style.paddingTop = style.paddingBottom = 3;
            style.backgroundColor = !isKnown ? UnknownFill : kind switch { PlaceKind.Camp => CampFill, PlaceKind.City => CityFill, PlaceKind.Goal => GoalFill, _ => PlaceFill };
            Look.Edge(tile, Edge, isKnown ? 1 : 0);
            tile.Add(Look.Line(isKnown ? _texts.PlaceName(place) : "?", 14, true));
            if (isKnown) tile.Add(Look.Line(_texts.T("Place." + _log.PlaceId(place) + ".About"), 12));
            return tile;
        }

        public string Camp(int part)
        {
            if (!_log.Camps.TryGetValue(part, out var visited)) return _texts.T("Map.NoCamp");
            var left = (_log.HasRoad(part) ? RiverRules.CampDaysWithRoad : RiverRules.CampDays) - (_log.Today - visited);
            return left > 0 ? _texts.T("Map.CampOpen", left) : _texts.T("Map.CampQuiet");
        }

        /// <summary>The kind and length are drawn on the first day of each cycle. The game itself tells them only shortly before.</summary>
        private string Forecast()
        {
            if (!_log.LookoutIsOpen) return _texts.T("Lookout.None");
            if (_weather.HazardousWeatherDuration <= 0) return _texts.T("Lookout.Quiet");
            var name = _loc.T(_hazard.CurrentCycleHazardousWeather is DroughtWeather ? "Weather.Drought" : "Weather.Badtide");
            return _weather.IsHazardousWeather
                ? _texts.T("Lookout.Now", name, _weather.CycleLengthInDays - _cycle.CycleDay + 1)
                : _texts.T("Lookout.Soon", name, _weather.HazardousWeatherStartCycleDay - _cycle.CycleDay, _weather.HazardousWeatherDuration);
        }

        private void AddJournal(VisualElement page)
        {
            AddTitle(page, _texts.T("Journal"));
            if (_log.Journal.Count == 0) page.Add(Look.Line(_texts.T("Journal.Empty")));
            foreach (var entry in Enumerable.Reverse(_log.Journal).Take(JournalShown)) page.Add(Look.Line(_texts.Entry(entry)));
        }
    }
}
