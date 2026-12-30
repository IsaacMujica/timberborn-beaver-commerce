using System.Collections.Immutable;
using Timberborn.BlueprintSystem;

namespace BeaverExpeditions
{
    /// <summary>What makes a building a home for scouts, and what they take along.</summary>
    public sealed record ExpeditionsScoutPostSpec : ComponentSpec
    {
        [Serialize] public string Food { get; init; }

        /// <summary>Food that takes less room, of another mod. Empty while that mod isn't there.</summary>
        [Serialize] public string TravelFood { get; init; }

        [Serialize] public string Water { get; init; }

        /// <summary>The good a letter is written on.</summary>
        [Serialize] public string Letter { get; init; }

        [Serialize] public string Medicine { get; init; }

        [Serialize] public string Book { get; init; }

        /// <summary>One for each title, from the first to the seventh.</summary>
        [Serialize] public ImmutableArray<string> Bundles { get; init; }

        [Serialize] public int FoodCapacity { get; init; }

        [Serialize] public int TravelFoodCapacity { get; init; }

        [Serialize] public int WaterCapacity { get; init; }

        [Serialize] public int LetterCapacity { get; init; }

        [Serialize] public int MedicineCapacity { get; init; }

        [Serialize] public int BookCapacity { get; init; }

        /// <summary>Of each kind of bundle.</summary>
        [Serialize] public int BundleCapacity { get; init; }

        /// <summary>Folktails find some of their food on the banks, Iron Teeth dig a tunnel that stays open.</summary>
        [Serialize] public bool IronTeeth { get; init; }

        /// <summary>Shows the buttons for tests. Only the separate test mod sets it.</summary>
        [Serialize] public bool TestButtons { get; init; }
    }
}
