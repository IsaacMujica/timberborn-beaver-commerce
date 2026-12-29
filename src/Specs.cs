using System;
using Timberborn.BlueprintSystem;

namespace BeaverCommerce
{
    /// <summary>A workshop that sends its packed goods away and gets another good back some days later.</summary>
    public sealed record CommerceTradeDockSpec : ComponentSpec
    {
        /// <summary>Planes leave along a rail; lanterns drift up.</summary>
        [Serialize] public bool UsesCatapult { get; init; }
    }

    /// <summary>A monument that a town sends when its project is done. Until then its button in the toolbar is locked.</summary>
    public sealed record CommerceTownGiftSpec : ComponentSpec
    {
        [Serialize] public string Town { get; init; }
    }

    /// <summary>
    /// Sits beside a RecipeSpec and makes it a contract. The recipe's ingredients are what one flight carries, its products the payment at the
    /// town's first terms. A project flight has no products: the town keeps the goods.
    /// </summary>
    public sealed record CommerceFlightSpec : ComponentSpec
    {
        private const float WorkingHours = 16;
        private const float UnloadingDays = .2f;

        [Serialize] public string Town { get; init; }

        /// <summary>The good the town wants, among the ingredients. The logs that lift a lantern are not it.</summary>
        [Serialize] public string Sends { get; init; }

        /// <summary>From launch to landing.</summary>
        [Serialize] public float FlightHours { get; init; }

        /// <summary>Flights in one contract. A project takes as many as its stage still needs.</summary>
        [Serialize] public int Flights { get; init; }

        /// <summary>What one flight would bring at 100% terms.</summary>
        [Serialize] public int FullPayment { get; init; }

        [Serialize] public bool IsProject { get; init; }

        /// <summary>What a stage of the project costs, paid with its first contract.</summary>
        [Serialize] public int Science { get; init; }

        /// <summary>Flights of a stage that this one counts for: 1, and more only in the test add-on.</summary>
        [Serialize] public int CountsAs { get; init; }

        /// <summary>
        /// What the offer promises: packing the first load, then a flight and its unloading each time. Later loads are packed during a flight.
        /// Measured in the game on 24 December 2026, version 0.1.0.0: with 16 working hours a flight left every 3.2 days.
        /// </summary>
        public float DaysFor(int flights, float packingHours) => packingHours / WorkingHours + flights * (FlightHours / 24 + UnloadingDays);

        public int PaymentAt(int terms) => (int)Math.Round(FullPayment * terms / 100.0, MidpointRounding.AwayFromZero);
    }
}
