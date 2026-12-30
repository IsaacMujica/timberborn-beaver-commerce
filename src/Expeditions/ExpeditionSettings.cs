using System;

namespace BeaverExpeditions
{
    /// <summary>Set by the settings page, which only exists when eMka's Mod Settings is installed.</summary>
    public static class ExpeditionSettings
    {
        /// <summary>Off: no team leaves, and a team that is away walks home.</summary>
        public static bool Enabled { get; private set; } = true;

        /// <summary>The science price in percent of the plan's.</summary>
        public static int PricePercent { get; private set; } = 100;

        /// <summary>Wounds, hunger and lost ways cost time, but no lives.</summary>
        public static bool NobodyDies { get; private set; }

        /// <summary>More than three teams may travel at the same time.</summary>
        public static bool ManyTeams { get; private set; }

        /// <summary>Teams may take a book, and far trips are harder without one.</summary>
        public static bool Books { get; private set; } = true;

        public static void Set(bool enabled, int pricePercent, bool nobodyDies, bool manyTeams, bool books)
        {
            Enabled = enabled;
            PricePercent = pricePercent;
            NobodyDies = nobodyDies;
            ManyTeams = manyTeams;
            Books = books;
        }

        internal static int Price(int price) => (int)Math.Round(price * PricePercent / 100.0);
    }
}
