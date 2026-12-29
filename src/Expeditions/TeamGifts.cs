using System;
using System.Collections.Generic;

namespace BeaverExpeditions
{
    /// <summary>
    /// What a team was born with: 1%, 4% or 9% for one, two or three points, on average over the team. Strength is room in the packs and fewer wounds,
    /// stamina is walking and holding out when stranded, intelligence is learning and seeing more of the land.
    /// </summary>
    public readonly struct TeamGifts
    {
        private const int MostPoints = 3;

        public TeamGifts(double strength, double stamina, double intelligence) => (Strength, Stamina, Intelligence) = (strength, stamina, intelligence);

        public double Strength { get; }
        public double Stamina { get; }
        public double Intelligence { get; }

        public static TeamGifts Of(IReadOnlyCollection<(int Strength, int Stamina, int Intelligence)> team)
        {
            double strength = 0, stamina = 0, intelligence = 0;
            foreach (var beaver in team)
            {
                strength += Share(beaver.Strength);
                stamina += Share(beaver.Stamina);
                intelligence += Share(beaver.Intelligence);
            }

            var count = Math.Max(1, team.Count);
            return new TeamGifts(strength / count, stamina / count, intelligence / count);
        }

        private static double Share(int points)
        {
            points = Math.Max(0, Math.Min(MostPoints, points));
            return points * points / 100.0;
        }
    }
}
