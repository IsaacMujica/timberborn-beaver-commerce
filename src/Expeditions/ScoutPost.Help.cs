using System;
using System.Linq;
using Timberborn.Characters;

namespace BeaverExpeditions
{
    /// <summary>Supplies by contract, and rescue by another team or a camp.</summary>
    public sealed partial class ScoutPost
    {
        private const int FewestHelpers = 3;
        private const double CampFavourDays = 20;

        /// <summary>The number of the team that this one goes to help, or 0.</summary>
        public int Helps { get; private set; }

        /// <summary>From letters and the calendar only, as an old scout at home would say it.</summary>
        public Advice Advice => HelpIsOnItsWay ? Advice.None : Trip.AdviceAt(Now);

        public bool HelpIsOnItsWay => Trip.HelpArrives > 0 && !Trip.IsRescue || _log.Posts.Any(post => post.Trip.IsRescue && post.Helps == Number && post.Trip.State == TripState.Gathering);

        private ScoutPost Helped => _log.Posts.FirstOrDefault(post => post.Number == Helps);

        private int HelpPrice => RiverRules.RescuePrice(Helped?.Trip.Price ?? 0);

        /// <summary>The camp or city that would give supplies, or -1. Only while the player knows where they are.</summary>
        public int Supplier(bool toGoOn)
        {
            if (!Trip.HasLeft || Trip.IsRescue || Trip.SupplyPart > 0 || Trip.LastReport == null || Trip.LastReport.DaysHome <= 0) return -1;
            return toGoOn && Trip.State != TripState.Out ? -1 : _log.Supplier(Trip.KnownPart, toGoOn);
        }

        public int SupplyPrice(int supplier, bool toGoOn) => _log.WithFavour(supplier, ExpeditionSettings.Price(RiverRules.SupplyPrice(Trip.Level, toGoOn)), Now);

        public void OrderSupplies(bool toGoOn)
        {
            var supplier = Supplier(toGoOn);
            if (supplier < 0 || !Pay(SupplyPrice(supplier, toGoOn))) return;
            Trip.OrderSupplies(_log.Book.Places[supplier].Part, toGoOn);
            Log($"supplies ordered in part {Trip.SupplyPart}, to go on: {toGoOn}");
        }

        /// <summary>Another team that is at home and has enough scouts and supplies to help this one.</summary>
        public ScoutPost Rescuers() => _log.Posts.Where(post => post != this && post.CanHelp(Trip.KnownPart)).OrderByDescending(post => post.BestCrew(1).Select(beaver => Record(beaver).Points).DefaultIfEmpty().Max())
            .FirstOrDefault();

        /// <summary>The camp that would go when no team can, or -1.</summary>
        public int RescueCamp() => _log.NearestCamp(Trip.KnownPart);

        public int RescuePrice => RiverRules.RescuePrice(Trip.Price);

        public void AskForRescue()
        {
            if (Advice != Advice.Rescue) return;
            var team = Rescuers();
            if (team)
            {
                team.GoAndHelp(this);
                return;
            }

            var camp = RescueCamp();
            if (camp < 0 || !Pay(RescuePrice)) return;
            Trip.ExpectHelp(Now + 1 + Math.Abs(_log.Book.Places[camp].Part - Trip.KnownPart));
            _log.Favours[camp] = Now + CampFavourDays;
            Log("a camp of part " + _log.Book.Places[camp].Part + " goes to help, back on day " + N(Trip.HelpArrives));
        }

        private bool CanHelp(int part)
        {
            var crew = Math.Min(Expedition<Character>.RescueTeam, BestCrew(Expedition<Character>.RescueTeam).Count);
            if (Trip.IsRunning || crew < FewestHelpers || !ExpeditionSettings.Enabled) return false;
            var days = HelpDays(part);
            return Stock(Spec.Food) + (HasTravelFood ? Stock(Spec.TravelFood) : 0) >= Math.Floor(crew * days * Way.FoodPerDay) && Stock(Spec.Water) >= Math.Floor(crew * days * RiverRules.WaterPerDay);
        }

        private double HelpDays(int part) => RiverRules.DaysBetween(Way, 0, part, _log.Known, _log.HasRoad);

        private void GoAndHelp(ScoutPost other)
        {
            Trip.GatherToHelp(other.Trip.KnownPart, Plan.Bold, Now);
            Helps = other.Number;
            AddCrew(Expedition<Character>.RescueTeam);
            Log("gathers to help team " + Helps);
        }

        /// <summary>As much as there is, up to what the way there takes. The team they find gives them more to do than to eat.</summary>
        private Packs HelpPacks(int crew)
        {
            var days = HelpDays(Trip.Level) + 1;
            var food = (int)Math.Ceiling(crew * days * Way.FoodPerDay);
            var usual = Pack(Spec.Food, food);
            var travelFood = HasTravelFood ? Pack(Spec.TravelFood, food - usual) : 0;
            return new Packs
            {
                Food = usual + travelFood, TravelFood = travelFood, Water = Pack(Spec.Water, (int)Math.Ceiling(crew * days * RiverRules.WaterPerDay)),
                Medicine = Pack(Spec.Medicine, 2)
            };
        }

        private void HelpLeaves()
        {
            var helped = Helped;
            if (helped && helped.Trip.IsRunning) helped.Trip.ExpectHelp(Trip.HelpArrives);
        }

        private bool Pay(int price)
        {
            if (_science.SciencePoints < price) return false;
            _science.SubtractPoints(price);
            return true;
        }
    }
}
