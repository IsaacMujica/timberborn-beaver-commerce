using System;
using System.Collections.Generic;
using System.Linq;
using Timberborn.AssetSystem;
using Timberborn.SelectionSystem;
using Timberborn.SingletonSystem;
using UnityEngine;

namespace BeaverExpeditions
{
    /// <summary>
    /// The river as a map of its own in Better Maps, when the player has that mod in a version that can show a map which isn't the town. Without it
    /// nothing happens, and the river window stays the only map.
    /// </summary>
    public sealed class RiverOnMaps : ILoadableSingleton
    {
        public const string Id = "BeaverCommerce.River";
        private const string Group = "Beaver Commerce";
        private const int OldestVersion = 3; // of Better Maps: a map that isn't the town
        private const string IconPath = "Sprites/BeaverExpeditions/RiverMapIcon";

        private static readonly Color Ground = new Color(.13f, .19f, .13f);
        private static readonly ChartInk[] Legend = { ChartInk.Camp, ChartInk.City, ChartInk.Goal, ChartInk.Place, ChartInk.Unknown, ChartInk.Team, ChartInk.Missing, ChartInk.Road, ChartInk.RoadToCome };

        private readonly RiverLog _log;
        private readonly RiverTexts _texts;
        private readonly MapWindow _window;
        private readonly EntitySelectionService _selection;
        private readonly IAssetLoader _assets;

        public RiverOnMaps(RiverLog log, RiverTexts texts, MapWindow window, EntitySelectionService selection, IAssetLoader assets)
        {
            _log = log;
            _texts = texts;
            _window = window;
            _selection = selection;
            _assets = assets;
            Chart = new RiverChart(log)
            {
                PlaceName = texts.PlaceName, PlaceText = PlaceText, NameOfPart = part => texts.T($"Part.{part}.Name"), UnknownText = () => texts.T("Map.Unknown"), HomeText = () => texts.T("Map.Home"),
                RoadIsBuilt = part => log.Stations.Any(station => station.Part == part), Teams = Teams, ClickPart = OpenWindow
            };
        }

        public RiverChart Chart { get; }

        public bool IsShown { get; private set; }

        public void Load()
        {
            if (BetterMapsLink.Version < OldestVersion)
            {
                if (BetterMapsLink.Installed) Debug.Log(ScoutPost.Mark + "this Better Maps can't show the river yet, a newer version can");
                return;
            }

            BetterMapsLink.AddGround(Id, Group, _texts.T("Map.Name"), _assets.Load<Sprite>(IconPath), RiverChart.Width, RiverChart.Height, pen => Chart.Draw(new MapPen(pen)), Chart.Version, Info, Ground,
                Legend.Select(ink => MapPen.Color(ink, 1)).ToArray(), Legend.Select(ink => _texts.T("Map.Legend." + ink)).ToArray(), 1, () => _log.Posts.Count > 0);
            IsShown = true;
            _window.OnMaps = () => BetterMapsLink.Show(Id, true);
            Debug.Log(ScoutPost.Mark + "the river is on Better Maps");
        }

        public string Info() => _texts.T("Map.Info", _log.Posts.Count(post => post.Trip.HasLeft), _log.Found.Count, _log.Book.Places.Count);

        private IReadOnlyList<ChartTeam> Teams() => _log.Posts.Where(post => post.Trip.HasLeft || post.Trip.State == TripState.Searching).Select(post => new ChartTeam
        {
            Number = post.Number, IsAway = post.Trip.HasLeft, Position = post.Trip.ReckonedPosition(post.Now), MissingAt = MissingAt(post), Tooltip = () => TeamText(post), Click = () => Open(post)
        }).ToList();

        /// <summary>As far as the player was told.</summary>
        private static double MissingAt(ScoutPost post)
        {
            if (post.Trip.State == TripState.Searching) return Math.Max(1, post.Trip.LostPart) - .5;
            return post.Trip.LastReport is { Missing: > 0 } report ? report.Position : -1;
        }

        private string PlaceText(int place)
        {
            var text = $"<b>{_texts.PlaceName(place)}</b>\n{_texts.T("Place." + _log.PlaceId(place) + ".About")}";
            return _log.Book.Places[place].Kind == PlaceKind.Camp ? text + "\n" + _window.Camp(_log.Book.Places[place].Part) : text;
        }

        private string TeamText(ScoutPost post)
        {
            var trip = post.Trip;
            var names = string.Join(", ", trip.Scouts.Where(scout => scout.Beaver).Select(scout => scout.Beaver.FirstName));
            var lines = new List<string> { $"<b>{_texts.T("Team", post.Number)}</b>" };
            if (trip.State == TripState.Searching)
            {
                lines.Add(_texts.T("State.Searching", names, trip.Missing));
                return string.Join("\n", lines);
            }

            lines.Add(trip.State == TripState.WayHome ? _texts.T("Map.Homeward", names) : trip.IsRescue ? _texts.T("State.Rescue", post.Helps, names) : _texts.T("State.Away", _texts.T($"Part.{trip.Level}.Name"), names));
            lines.Add(_texts.T("Map.Reckoned"));
            var report = trip.LastReport;
            if (!trip.IsRescue) lines.Add(report != null && report.DaysHome > 0 ? _texts.T("Report", post.Now - report.Day, report.Scouts, report.DaysHome, report.SupplyDays) : _texts.T("Report.None"));
            return string.Join("\n", lines);
        }

        private void OpenWindow(int part)
        {
            var post = _log.Posts.FirstOrDefault();
            if (post) _window.Show(post.Way, part);
        }

        private void Open(ScoutPost post)
        {
            if (post) _selection.Select(post);
        }

        /// <summary>Puts the chart's marks on Better Maps.</summary>
        private sealed class MapPen : IChartPen
        {
            private readonly BetterMapsPen _pen;

            internal MapPen(BetterMapsPen pen) => _pen = pen;

            public bool Big => _pen.Big;

            public void Band(IReadOnlyList<ChartPoint> points, ChartInk ink, double width, double strength) => _pen.Band(points.Select(At).ToArray(), Color(ink, strength), (float)width);

            public void Spot(ChartPoint at, ChartInk ink, double size, Func<string> tooltip, Action click) => _pen.Spot(At(at), Color(ink, 1), (float)size, tooltip(), click);

            public void Words(ChartPoint at, string text, double size) => _pen.Text(At(at), text, Color(ChartInk.Words, 1), (float)size);

            internal static Color Color(ChartInk ink, double strength)
            {
                var color = ink switch
                {
                    ChartInk.Camp => new Color(.42f, .68f, .32f),
                    ChartInk.City => new Color(.90f, .66f, .22f),
                    ChartInk.Goal => new Color(.36f, .72f, .80f),
                    ChartInk.Place => new Color(.66f, .52f, .34f),
                    ChartInk.Unknown => new Color(.42f, .45f, .40f),
                    ChartInk.Team => new Color(.78f, .30f, .16f),
                    ChartInk.Missing => new Color(.62f, .16f, .30f),
                    ChartInk.Road => new Color(.86f, .78f, .58f),
                    ChartInk.RoadToCome => new Color(.55f, .48f, .36f),
                    ChartInk.River => new Color(.35f, .60f, .66f),
                    ChartInk.Home => new Color(.95f, .90f, .76f),
                    _ => Look.Text
                };
                return UnityEngine.Color.Lerp(Ground, color, (float)strength);
            }

            private static Vector2 At(ChartPoint point) => new Vector2((float)point.X, (float)point.Y);
        }
    }
}
