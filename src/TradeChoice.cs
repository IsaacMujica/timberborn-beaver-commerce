using System.Collections.Generic;
using System.Linq;

namespace BeaverCommerce
{
    /// <summary>One trade that this dock could sign now.</summary>
    public sealed class TradeOffer
    {
        public TradeOffer(string id, string sends, string gets, int payment)
        {
            Id = id;
            Sends = sends;
            Gets = gets;
            Payment = payment;
        }

        public string Id { get; }

        public string Sends { get; }

        /// <summary>The good that comes back, or the town whose project keeps the load, written with <see cref="TradeChoice.ForProject"/>.</summary>
        public string Gets { get; }

        public int Payment { get; }
    }

    /// <summary>
    /// What the player marked in the dock's lists: a good to send and a good to receive. Each list only offers what goes with the other one.
    /// Several towns can fit both; then the one that pays the most is taken until the player picks another. No game objects, like Town.
    /// </summary>
    public sealed class TradeChoice
    {
        private const string ProjectMark = "project:";

        public string Sends { get; private set; }

        public string Gets { get; private set; }

        /// <summary>The trade that both choices lead to, or null.</summary>
        public TradeOffer Picked { get; private set; }

        public IReadOnlyList<TradeOffer> Offers { get; private set; } = new List<TradeOffer>();

        public IEnumerable<string> Sendable => Offers.Where(offer => Gets == null || offer.Gets == Gets).Select(offer => offer.Sends).Distinct();

        public IEnumerable<string> Receivable => Offers.Where(offer => Sends == null || offer.Sends == Sends).Select(offer => offer.Gets).Distinct();

        /// <summary>The trades that fit both choices, the best payment first. Empty until both are made.</summary>
        public IEnumerable<TradeOffer> Fitting => Sends == null || Gets == null
            ? Enumerable.Empty<TradeOffer>()
            : Offers.Where(offer => offer.Sends == Sends && offer.Gets == Gets).OrderByDescending(offer => offer.Payment);

        public static string ForProject(string town) => ProjectMark + town;

        /// <summary>The town when this is a project, or null when it is a good.</summary>
        public static string ProjectOf(string gets) => gets != null && gets.StartsWith(ProjectMark) ? gets.Substring(ProjectMark.Length) : null;

        /// <summary>Takes over what can be signed now. A choice that is no longer possible is taken back.</summary>
        public void SetOffers(IReadOnlyList<TradeOffer> offers)
        {
            Offers = offers;
            if (Sends != null && Offers.All(offer => offer.Sends != Sends)) Sends = null;
            if (Gets != null && !Receivable.Contains(Gets)) Gets = null;
            Take(Picked?.Id);
        }

        /// <summary>Null takes the choice back.</summary>
        public void Send(string good)
        {
            Sends = good;
            Take(Picked?.Id);
        }

        /// <summary>Null takes the choice back.</summary>
        public void Receive(string gets)
        {
            Gets = gets;
            Take(Picked?.Id);
        }

        public void Take(string id) => Picked = Fitting.FirstOrDefault(offer => offer.Id == id) ?? Fitting.FirstOrDefault();

        /// <summary>Shows a contract that runs already.</summary>
        public void Show(TradeOffer offer)
        {
            Sends = offer.Sends;
            Gets = offer.Gets;
            Picked = offer;
        }
    }
}
