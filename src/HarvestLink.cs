using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Timberborn.BlueprintSystem;
using Timberborn.Modding;

namespace BeaverCommerce
{
    /// <summary>
    /// With Hearth &amp; Harvest installed, the third town also wants its feast dish. The offer itself is an optional addition to that mod's own
    /// good file, so without the mod there is no offer. Here the dock learns of it, only when the good is really there.
    /// </summary>
    public sealed class HarvestLink : IBlueprintModifierProvider
    {
        private const string ModId = "Isaac.HearthAndHarvest";

        private static readonly (string Dock, string Dish, string Offer)[] Links =
        {
            ("lanterndock.folktails", "HH_HarvestFeastPlatter", "BeaverCommerce.Lanternreach.Feast.Folktails"),
            ("planedock.ironteeth", "HH_ShiftMealTray", "BeaverCommerce.Greasewick.Feast.IronTeeth")
        };

        private readonly Dictionary<string, string> _modifiers = new Dictionary<string, string>();

        public HarvestLink(ModRepository mods)
        {
            var folder = mods.EnabledMods.FirstOrDefault(mod => mod.Manifest.Id == ModId)?.ModDirectory.Path;
            if (folder == null) return;
            foreach (var (dock, dish, offer) in Links)
            {
                if (File.Exists(Path.Combine(folder, "Goods", $"Good.{dish}.blueprint.json")))
                    _modifiers[dock + ".blueprint"] = $"{{\"ManufactorySpec\":{{\"ProductionRecipeIds#append\":[\"{offer}\"]}}}}";
            }
        }

        public string ModifierName => "Beaver Commerce: dishes of Hearth & Harvest";

        public IEnumerable<string> GetModifiers(string blueprintPath)
        {
            foreach (var (file, modifier) in _modifiers)
            {
                if (blueprintPath.Contains(file, StringComparison.OrdinalIgnoreCase)) yield return modifier;
            }
        }
    }
}
