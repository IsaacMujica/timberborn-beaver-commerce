using System.Globalization;
using System.Text;
using Timberborn.GameFactionSystem;
using Timberborn.Localization;

namespace BeaverExpeditions
{
    /// <summary>The words of events, places and titles. Iron Teeth have their own where paper or bread is meant.</summary>
    public sealed class RiverTexts
    {
        public const string Prefix = "BeaverExpeditions.";

        private readonly ILoc _loc;
        private readonly RiverLog _log;
        private readonly FactionService _faction;

        public RiverTexts(ILoc loc, RiverLog log, FactionService faction)
        {
            _loc = loc;
            _log = log;
            _faction = faction;
        }

        private bool IsIronTeeth => _faction.Current.Id == "IronTeeth";

        public string T(string key, params object[] values) =>
            values.Length == 0 ? _loc.T(Prefix + key) : string.Format(CultureInfo.InvariantCulture, _loc.T(Prefix + key), values);

        public string Title(int title) => T(title == 0 ? "Title.0" : $"Title.{title}.{(IsIronTeeth ? "IronTeeth" : "Folktails")}");

        public string EventTitle(int theEvent) => Event(theEvent, "T");

        public string Choice(int theEvent, int choice) => Event(theEvent, choice == 0 ? "A" : "B");

        public string Result(int theEvent, int choice, int result) => Event(theEvent, (choice == 0 ? "A" : "B") + (result + 1).ToString(CultureInfo.InvariantCulture));

        /// <summary>The whole letter: how they are, who is with them, and what they ask. It never says which answer is the bold one.</summary>
        public string Letter(Expedition<Timberborn.Characters.Character> trip)
        {
            var open = trip.Open;
            var text = new StringBuilder();
            text.Append(T("Weather." + open.Weather));
            if (open.Person >= 0) text.Append(' ').Append(T("With", T("Person." + (open.Person + 1))));
            text.Append("\n\n<b>").Append(EventTitle(open.Event)).Append("</b>\n").Append(Event(open.Event, "S"));
            return text.ToString();
        }

        public string Entry(JournalEntry entry) => entry.CampNews >= 0
            ? T("Journal.Camp", entry.Day, PlaceName(entry.Place), T($"Camp.{entry.CampNews + 1}.T"), T($"Camp.{entry.CampNews + 1}.S"))
            : entry.Event < 0
            ? T("Journal.Place", entry.Day, PlaceName(entry.Place), T("Place." + _log.PlaceId(entry.Place) + ".About"))
            : T("Journal.Event", entry.Day, EventTitle(entry.Event), Choice(entry.Event, entry.Choice), Result(entry.Event, entry.Choice, entry.Result)) + (entry.BookHelped ? " " + T("Journal.Book") : string.Empty);

        public string PlaceName(int place) => T("Place." + _log.PlaceId(place) + ".Name");

        private string Event(int theEvent, string part)
        {
            var id = _log.EventId(theEvent) + "." + part;
            return T("Event." + id + (IsIronTeeth && _log.Book.IronTeethTexts.Contains(id) ? ".IronTeeth" : string.Empty));
        }
    }
}
