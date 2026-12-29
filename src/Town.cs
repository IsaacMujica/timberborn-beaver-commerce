using System;
using System.Collections.Generic;
using System.Linq;

namespace BeaverCommerce
{
    /// <summary>One town and how well it knows us. Plain numbers and rules, no game objects, so it can be tested on its own.</summary>
    public sealed class Town
    {
        /// <summary>Contracts to finish before a town pays its better terms.</summary>
        public const int TrustNeeded = 4;

        public const int Stages = 3;

        /// <summary>Flights in one stage of a project. A full load is worth 1,200 beaver-hours, so a stage takes about 10,000.</summary>
        public const int StageFlights = 8;

        /// <summary>Flights of one good that a stage takes, so a town asks for at least three different goods.</summary>
        public const int MostOfOneGood = 3;

        /// <summary>The good of the only project before 0.4.0.0, which counted its flights without naming it.</summary>
        private const string FirstProjectGood = "Explosives";

        private const int FirstTerms = 80;
        private const int BetterTerms = 90;
        private const int BestTerms = 100;

        /// <summary>What a river city adds after some contracts, and what it keeps back while we owe it a favour.</summary>
        private const int CityTrust = 5;
        private const int Favour = 10;

        private readonly Dictionary<string, int> _sent = new Dictionary<string, int>();

        public Town(string id, int launchesNeeded)
        {
            Id = id;
            LaunchesNeeded = launchesNeeded;
        }

        /// <summary>A city on the river. Scouts find it; a Wonder doesn't found it, and it has no project.</summary>
        public static Town City(string id, int part, int firstTerms) => new Town(id, 0) { Part = part, CityTerms = firstTerms };

        public string Id { get; }

        /// <summary>The Wonder launch that founds it.</summary>
        public int LaunchesNeeded { get; }

        /// <summary>The part of the river where the city stands, or 0 for a town.</summary>
        public int Part { get; private set; }

        public bool IsCity => Part > 0;

        /// <summary>A city lent us part of a road, or a rescue. Until that is paid back it gets a better deal.</summary>
        public bool HasFavour { get; set; }

        public int ContractsDone { get; set; }

        public int StagesDone { get; set; }

        private int CityTerms { get; set; }

        /// <summary>The science of a stage is paid once, so a contract that was cancelled costs nothing when it is signed again.</summary>
        public bool StagePaid { get; set; }

        /// <summary>Flights sent for the stage that is open now, by good.</summary>
        public IReadOnlyDictionary<string, int> Sent => _sent;

        public int SentInStage => _sent.Values.Sum();

        public bool ProjectDone => StagesDone >= Stages;

        /// <summary>A finished stage earns the trust at once.</summary>
        public bool IsTrusted => ContractsDone >= TrustNeeded || StagesDone > 0;

        /// <summary>
        /// Percent of a load's value that the town pays. Fixed for a contract when it is signed. The last cities pay more than 100: that can't run in a
        /// circle, because no good that anybody pays with is needed to make a good that anybody buys. tests/ checks it.
        /// </summary>
        public int Terms => !IsCity ? ProjectDone ? BestTerms : IsTrusted ? BetterTerms : FirstTerms : CityTerms + (IsTrusted ? CityTrust : 0) - (HasFavour ? Favour : 0);

        /// <summary>What the city pays after enough contracts.</summary>
        public int TrustedTerms => CityTerms + CityTrust;

        public int ScienceDue(CommerceFlightSpec flight) => flight.IsProject && !StagePaid ? flight.Science : 0;

        public int FlightsIn(CommerceFlightSpec flight) => flight.IsProject ? StillWants(flight.Sends) : flight.Flights;

        public int SentOf(string good) => _sent.TryGetValue(good, out var flights) ? flights : 0;

        /// <summary>Flights of a good that the open stage still takes.</summary>
        public int StillWants(string good) => ProjectDone ? 0 : Math.Max(0, Math.Min(StageFlights - SentInStage, MostOfOneGood - SentOf(good)));

        /// <summary>True when this flight finished the stage. The next one starts empty and unpaid.</summary>
        public bool AddFlight(string good, int countsAs)
        {
            if (ProjectDone) return false;
            _sent[good] = SentOf(good) + countsAs;
            if (SentInStage < StageFlights) return false;
            StagesDone++;
            StagePaid = false;
            _sent.Clear();
            return true;
        }

        /// <summary>
        /// Before 0.4.0.0 a project was one stage of 3 flights, and it earned the trust. Those flights now open the first stage, and the trust stays.
        /// </summary>
        public void TakeOverFirstProject(int flights)
        {
            if (flights <= 0) return;
            AddFlight(FirstProjectGood, Math.Min(flights, MostOfOneGood));
            StagePaid = true;
            if (flights >= MostOfOneGood) ContractsDone = Math.Max(ContractsDone, TrustNeeded);
        }
    }
}
