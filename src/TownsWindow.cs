using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using Timberborn.CoreUI;
using Timberborn.Goods;
using Timberborn.Localization;
using Timberborn.Workshops;
using UnityEngine;
using UnityEngine.UIElements;

namespace BeaverCommerce
{
    /// <summary>Every town with its trust, project and offers, in the game's own message window. Opened from a dock.</summary>
    public sealed class TownsWindow
    {
        private const int Width = 760;
        private static readonly Color TextColor = new Color(.93f, .89f, .78f);

        private readonly DialogBoxShower _dialogs;
        private readonly ILoc _loc;
        private readonly IGoodService _goods;
        private readonly Ledger _ledger;

        public TownsWindow(DialogBoxShower dialogs, ILoc loc, IGoodService goods, Ledger ledger)
        {
            _dialogs = dialogs;
            _loc = loc;
            _goods = goods;
            _ledger = ledger;
        }

        public void Show(Manufactory workshop)
        {
            var page = new ScrollView { style = { maxHeight = 560 } };
            var limit = _ledger.Rules.LimitDocks ? "BeaverCommerce.DocksBusy" : "BeaverCommerce.DocksBusyNoLimit";
            page.Add(Line(Text(limit, _ledger.BusyDocks, TradeRules.MaxDocks), 14));
            _ledger.Rules.CountFavours();
            foreach (var town in _ledger.Rules.Towns.Where(town => !town.IsCity)) AddTown(page, town, workshop);
            foreach (var city in _ledger.Rules.Towns.Where(town => town.IsCity && _ledger.Rules.IsFounded(town))) AddTown(page, city, workshop);
            var unknown = _ledger.Rules.Towns.Count(town => town.IsCity && !_ledger.Rules.IsFounded(town));
            var hint = Line(Text("BeaverCommerce.CitiesUnknown", unknown), 14);
            hint.style.marginTop = 12;
            if (unknown > 0) page.Add(hint);
            _dialogs.Create().SetMessage(_loc.T("BeaverCommerce.Towns")).AddContent(page).SetMaxWidth(Width).Show();
        }

        public string Good(string id, int amount) => amount.ToString(CultureInfo.InvariantCulture) + " " + _goods.GetGood(id).PluralDisplayName.Value;

        private void AddTown(VisualElement page, Town town, Manufactory workshop)
        {
            var title = Line(_ledger.NameOf(town), 18);
            title.style.unityFontStyleAndWeight = FontStyle.Bold;
            title.style.marginTop = 12;
            page.Add(title);
            if (!_ledger.Rules.IsFounded(town))
            {
                page.Add(Line(Text("BeaverCommerce.NotFounded", town.LaunchesNeeded, _ledger.Rules.WonderLaunches), 14));
                return;
            }

            var text = new StringBuilder(_loc.T($"BeaverCommerce.{town.Id}.About"));
            if (town.IsCity)
            {
                text.Append('\n').Append(Text(town.IsTrusted ? "BeaverCommerce.CityTrusted" : "BeaverCommerce.CityTrust", town.Terms, town.ContractsDone, Town.TrustNeeded, town.TrustedTerms));
                if (town.HasFavour) text.Append(' ').Append(_loc.T("BeaverCommerce.CityFavour"));
            }

            var trust = town.ProjectDone ? "BeaverCommerce.BestTerms" : town.IsTrusted ? "BeaverCommerce.Trusted" : "BeaverCommerce.Trust";
            if (!town.IsCity) text.Append('\n').Append(Text(trust, town.Terms, town.ContractsDone, Town.TrustNeeded));
            var trades = workshop.ProductionRecipes.Select(trade => (Trade: trade, Flight: trade.Blueprint.GetSpec<CommerceFlightSpec>())).Where(offer => offer.Flight.Town == town.Id).ToList();
            foreach (var (trade, flight) in trades.Where(offer => !offer.Flight.IsProject)) text.Append('\n').Append(Offer(town, trade, flight));
            page.Add(Line(text.ToString(), 14));
            if (!town.IsCity) page.Add(Line(Project(town, trades.Where(offer => offer.Flight.IsProject).ToList()), 14));
        }

        /// <summary>The town's project: which stage is open, what it still takes, and what it brings.</summary>
        private string Project(Town town, IReadOnlyList<(RecipeSpec Trade, CommerceFlightSpec Flight)> trades)
        {
            var name = _loc.T($"BeaverCommerce.{town.Id}.Project");
            var gift = _ledger.GiftName(town);
            if (town.ProjectDone) return Text("BeaverCommerce.ProjectDone", name, gift);
            var text = new StringBuilder(Text("BeaverCommerce.Project", name, town.StagesDone + 1, Town.Stages, _ledger.StageName(town, town.StagesDone)));
            text.Append('\n').Append(Text("BeaverCommerce.ProjectStage", town.SentInStage, Town.StageFlights, Town.MostOfOneGood));
            foreach (var (trade, flight) in trades) text.Append('\n').Append(Text("BeaverCommerce.ProjectGood", Load(trade), town.StillWants(flight.Sends)));
            var science = town.ScienceDue(trades[0].Flight);
            if (science > 0) text.Append('\n').Append(Text("BeaverCommerce.ProjectScience", science));
            return text.Append('\n').Append(Text("BeaverCommerce.ProjectReward", gift)).ToString();
        }

        public string Offer(Town town, RecipeSpec trade, CommerceFlightSpec flight)
        {
            var days = Mathf.Max(1, Mathf.RoundToInt(flight.DaysFor(flight.Flights, trade.CycleDurationInHours)));
            return Text("BeaverCommerce.Offer", flight.Flights, Load(trade), Good(trade.Products[0].Id, flight.PaymentAt(town.Terms)), days);
        }

        public string Load(RecipeSpec trade) => string.Join(" + ", trade.Ingredients.Select(good => Good(good.Id, good.Amount)));

        private string Text(string key, params object[] values) => string.Format(CultureInfo.InvariantCulture, _loc.T(key), values);

        private static Label Line(string text, int size)
        {
            var label = new Label(text);
            label.style.color = TextColor;
            label.style.fontSize = size;
            label.style.whiteSpace = WhiteSpace.Normal;
            label.style.unityTextAlign = TextAnchor.UpperLeft;
            return label;
        }
    }
}
