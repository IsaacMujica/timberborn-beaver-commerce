using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Timberborn.BlueprintSystem;
using Timberborn.Modding;

namespace BeaverCommerce
{
    /// <summary>
    /// Goods of other mods. The third town buys the feast dish and the travel food of Hearth &amp; Harvest and the pictures of House Paint, and scouts can
    /// pack the travel food. Each offer is an optional addition to the other mod's own good file, so without that mod there is none. Here the docks and
    /// the scout buildings learn of it, only when the good is really there: an older version of the other mod may not have it yet.
    /// </summary>
    public sealed class PartnerLinks : IBlueprintModifierProvider
    {
        private const string HearthAndHarvest = "Isaac.HearthAndHarvest";
        private const string HousePaint = "LocalAI.HousePaint";
        private const string LanternDock = "lanterndock.folktails.blueprint";
        private const string PlaneDock = "planedock.ironteeth.blueprint";

        /// <summary>The same list as PARTNER_GOODS in tools/catalog.py.</summary>
        private static readonly (string Mod, string Good, string Dock, string Offer)[] Offers =
        {
            (HearthAndHarvest, "HH_HarvestFeastPlatter", LanternDock, "BeaverCommerce.Lanternreach.Feast.Folktails"),
            (HearthAndHarvest, "HH_TrailLoaf", LanternDock, "BeaverCommerce.Lanternreach.HH_TrailLoaf.Folktails"),
            (HousePaint, "PaintingWarm", LanternDock, "BeaverCommerce.Lanternreach.PaintingWarm.Folktails"),
            (HousePaint, "PaintingSunny", LanternDock, "BeaverCommerce.Lanternreach.PaintingSunny.Folktails"),
            (HousePaint, "PaintingRiver", LanternDock, "BeaverCommerce.Lanternreach.PaintingRiver.Folktails"),
            (HearthAndHarvest, "HH_ShiftMealTray", PlaneDock, "BeaverCommerce.Greasewick.Feast.IronTeeth"),
            (HearthAndHarvest, "HH_TravelTin", PlaneDock, "BeaverCommerce.Greasewick.HH_TravelTin.IronTeeth"),
            (HousePaint, "PanelRusty", PlaneDock, "BeaverCommerce.Greasewick.PanelRusty.IronTeeth"),
            (HousePaint, "PanelCorn", PlaneDock, "BeaverCommerce.Greasewick.PanelCorn.IronTeeth"),
            (HousePaint, "PanelNight", PlaneDock, "BeaverCommerce.Greasewick.PanelNight.IronTeeth")
        };

        private static readonly (string Good, string ScoutBuilding)[] TravelFood =
        {
            ("HH_TrailLoaf", "scoutburrow.folktails.blueprint"),
            ("HH_TravelTin", "surveytube.ironteeth.blueprint")
        };

        private readonly Dictionary<string, string> _modifiers;

        public PartnerLinks(ModRepository mods)
        {
            var folders = new Dictionary<string, string>();
            foreach (var mod in mods.EnabledMods) folders[mod.Manifest.Id] = mod.ModDirectory.Path;
            _modifiers = Modifiers((mod, good) => folders.TryGetValue(mod, out var folder) && File.Exists(Path.Combine(folder, "Goods", $"Good.{good}.blueprint.json")));
        }

        public string ModifierName => "Beaver Commerce: goods of other mods";

        public IEnumerable<string> GetModifiers(string blueprintPath)
        {
            foreach (var (file, modifier) in _modifiers)
            {
                if (blueprintPath.Contains(file, StringComparison.OrdinalIgnoreCase)) yield return modifier;
            }
        }

        /// <summary>What is added to which building, by the end of its file's name.</summary>
        internal static Dictionary<string, string> Modifiers(Func<string, string, bool> isThere)
        {
            var modifiers = Offers.Where(offer => isThere(offer.Mod, offer.Good)).GroupBy(offer => offer.Dock)
                .ToDictionary(dock => dock.Key, dock => $"{{\"ManufactorySpec\":{{\"ProductionRecipeIds#append\":[{string.Join(",", dock.Select(offer => $"\"{offer.Offer}\""))}]}}}}");
            foreach (var (good, building) in TravelFood.Where(food => isThere(HearthAndHarvest, food.Good))) modifiers[building] = $"{{\"ExpeditionsScoutPostSpec\":{{\"TravelFood\":\"{good}\"}}}}";
            return modifiers;
        }
    }
}
