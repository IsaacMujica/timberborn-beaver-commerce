using BeaverExpeditions;

namespace BeaverCommerce
{
    /// <summary>What the expeditions tell the traders.</summary>
    public sealed class RiverNews : IRiverNews
    {
        private readonly RiverLog _log;

        public RiverNews(RiverLog log) => _log = log;

        public bool KnowsCity(int part) => CityOf(part) >= 0;

        public bool OwesFavour(int part) => CityOf(part) is var city && city >= 0 && _log.HasFavour(city, _log.Today);

        private int CityOf(int part) => _log.FoundIn(part, PlaceKind.City);
    }
}
