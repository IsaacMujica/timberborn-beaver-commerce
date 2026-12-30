// Copy this one file into your mod to put a live map on Better Maps without needing it to be installed.
// Every call does nothing when the player doesn't have it. No reference, no RequiredMods entry.
// Free to use and change (MIT). Change the namespace to your own.
//
//    public void Load()   // a game-context singleton of yours
//    {
//        BetterMapsLink.AddMap("MyMod.Growth", "My Mod", "Growth", icon,
//            value: tile => growth[tile.x + tile.y * width],   // 0 to 1, or -1 for nothing on this tile
//            version: () => growthVersion);                    // changes when the values do
//    }
//
// For a map of something else than the town, see AddGround. Marks on a map of the town and more settings need a direct reference: docs/MODDERS.md of Better Maps.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using UnityEngine;

namespace BeaverExpeditions
{
    internal static class BetterMapsLink
    {
        private static readonly Type Api = AppDomain.CurrentDomain.GetAssemblies()
            .FirstOrDefault(assembly => assembly.GetName().Name == "TimberbornBetterMaps")?.GetType("TimberbornBetterMaps.Maps");

        internal static bool Installed => Api != null;

        // 0 when it is not installed.
        internal static int Version => Api == null ? 0 : (int)Api.GetField("ApiVersion").GetValue(null);

        // colors: from the value 0 to the value 1, two or more; null = blue, yellow, red.
        internal static void AddMap(string id, string group, string name, Sprite icon, Func<Vector2Int, float> value, Func<int> version = null,
            float refreshSeconds = 1f, Color[] colors = null, string lowText = null, string highText = null, int order = 100) =>
            Call(nameof(AddMap), id, group, name, icon, value, version, refreshSeconds, colors, lowText, highText, order);

        // A map with its own ground, `width` by `height` in units of your choice, x to the right and y up. `draw` puts everything
        // on it and is asked again when `version` changes, or every quarter of a second without one. colors and colorNames make
        // the legend, one name per color. Better Maps 0.3 or newer; with an older one nothing happens.
        internal static void AddGround(string id, string group, string name, Sprite icon, int width, int height, Action<BetterMapsPen> draw, Func<int> version = null, Func<string> info = null,
            Color? ground = null, Color[] colors = null, string[] colorNames = null, int order = 100, Func<bool> available = null, Action<bool> onScreen = null)
        {
            if (Version < 3) return;
            BetterMapsPen pen = null;
            Action<object> drawn = marks =>
            {
                if (pen == null || !pen.Holds(marks)) pen = new BetterMapsPen(marks);
                draw(pen);
            };
            Call(nameof(AddGround), id, group, name, icon, width, height, drawn, version, info, ground ?? new Color(0.05f, 0.07f, 0.06f), colors, colorNames, order, available, onScreen);
        }

        // A button under the map. Add the map first.
        internal static void AddOption(string mapId, string text, string tooltip, Func<bool> isOn, Action click) =>
            Call(nameof(AddOption), mapId, text, tooltip, isOn, click);

        // An on/off switch of your mod under the gear of the map. Better Maps 0.2.2 or newer.
        internal static void AddSetting(string group, string text, string tooltip, Func<bool> isOn, Action click, Func<bool> enabled = null)
        {
            if (Version >= 2) Call(nameof(AddSetting), group, text, tooltip, isOn, click, enabled);
        }

        internal static void Remove(string id) => Call(nameof(Remove), id);

        internal static void Refresh(string id) => Call(nameof(Refresh), id);

        internal static void Show(string id, bool big = false) => Call(nameof(Show), id, big);

        private static void Call(string method, params object[] arguments)
        {
            if (Api == null) return;
            try { Api.GetMethod(method, BindingFlags.Public | BindingFlags.Static).Invoke(null, arguments); }
            catch (Exception e) { Debug.LogWarning("Better Maps: " + method + " failed. " + (e.InnerException ?? e)); }
        }
    }

    // What a map with its own ground is drawn with. Places are in units of the ground, sizes in pixels unless said otherwise.
    // From bottom to top: bands, lines, rings, arrows, spots, dots, texts. The numbers after the color are the usual sizes.
    internal sealed class BetterMapsPen
    {
        private readonly object _marks;
        private readonly Func<bool> _big;
        private readonly Action<IEnumerable<Vector2>, Color, float> _band;
        private readonly Action<Vector2, Vector2, Color, float> _line;
        private readonly Action<Vector2, Color, float> _ring, _dot;
        private readonly Action<Vector2, float, float, bool> _arrow;
        private readonly Action<Vector2, Color, float, string, Action> _spot;
        private readonly Action<Vector2, string, Color, float, float> _text;

        internal BetterMapsPen(object marks)
        {
            _marks = marks;
            _big = Get<Func<bool>>("get_Big");
            _band = Get<Action<IEnumerable<Vector2>, Color, float>>("Band");
            _line = Get<Action<Vector2, Vector2, Color, float>>("Line");
            _ring = Get<Action<Vector2, Color, float>>("Ring");
            _dot = Get<Action<Vector2, Color, float>>("Dot");
            _arrow = Get<Action<Vector2, float, float, bool>>("Arrow");
            _spot = Get<Action<Vector2, Color, float, string, Action>>("Spot");
            _text = Get<Action<Vector2, string, Color, float, float>>("Text");
        }

        private T Get<T>(string name) where T : Delegate => (T)Delegate.CreateDelegate(typeof(T), _marks, _marks.GetType().GetMethod(name));

        internal bool Holds(object marks) => ReferenceEquals(marks, _marks);

        // True on the big map, where names have room.
        internal bool Big => _big();
        // A bent band, such as a river; the width is in units of the ground.
        internal void Band(IEnumerable<Vector2> points, Color color, float width) => _band(points, color, width);
        internal void Line(Vector2 from, Vector2 to, Color color, float width = 2f) => _line(from, to, color, width);
        internal void Ring(Vector2 at, Color color, float size = 8f) => _ring(at, color, size);
        internal void Dot(Vector2 at, Color color, float size = 4f) => _dot(at, color, size);
        // Angle in radians, 0 = right, a quarter turn = up. Length from the middle to the tip, in units of the ground.
        internal void Arrow(Vector2 at, float angle, float length, bool twoWay = false) => _arrow(at, angle, length, twoWay);
        // A round place with its own tooltip and, if given, its own click.
        internal void Spot(Vector2 at, Color color, float size = 12f, string tooltip = null, Action click = null) => _spot(at, color, size, tooltip, click);
        // Words with their middle at the place, or `below` pixels under it.
        internal void Text(Vector2 at, string text, Color color, float size = 12f, float below = 0f) => _text(at, text, color, size, below);
    }
}
