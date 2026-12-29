using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;

namespace BeaverExpeditions
{
    /// <summary>One of the two answers to an event. The first of the two is always the careful one, and the player is never told.</summary>
    public sealed class RiverChoice
    {
        /// <summary>The title that helps here.</summary>
        public int HelpingTitle { get; set; }

        /// <summary>From very good to very bad: what changes, by letter.</summary>
        public List<List<KeyValuePair<char, double>>> Results { get; } = new List<List<KeyValuePair<char, double>>>();
    }

    public sealed class RiverEvent
    {
        public int Part { get; set; }

        /// <summary>The text id, such as 2.14.</summary>
        public string Id { get; set; }

        public RiverChoice[] Choices { get; } = new RiverChoice[2];
    }

    public enum PlaceKind { Place, Camp, City, Goal }

    public sealed class RiverPlace
    {
        public int Part { get; set; }
        public PlaceKind Kind { get; set; }
        public string Id { get; set; }

        /// <summary>A camp with a view: it knows the next drought or badtide from the first day of a cycle.</summary>
        public bool IsLookout { get; set; }
    }

    /// <summary>Something that happens in an open camp.</summary>
    public sealed class CampEvent
    {
        /// <summary>-1 bad, 0 neither, 1 good.</summary>
        public int Mood { get; set; }

        public List<KeyValuePair<char, double>> Effects { get; set; }
    }

    /// <summary>All events, places and people, read from the list that the build writes. New ones need no new code. The order must stay: saves count on it.</summary>
    public sealed class RiverBook
    {
        public List<RiverEvent> Events { get; } = new List<RiverEvent>();
        public List<RiverPlace> Places { get; } = new List<RiverPlace>();

        /// <summary>The part of the river of each person.</summary>
        public List<int> People { get; } = new List<int>();

        public List<CampEvent> CampNews { get; } = new List<CampEvent>();

        /// <summary>Text ids that Iron Teeth have their own words for.</summary>
        public HashSet<string> IronTeethTexts { get; } = new HashSet<string>();

        public static RiverBook Read(TextReader reader)
        {
            var book = new RiverBook();
            string line;
            while ((line = reader.ReadLine()) != null)
            {
                var parts = line.Split('|');
                switch (parts[0])
                {
                    case "event":
                        book.Events.Add(new RiverEvent { Part = Number(parts[1]), Id = parts[1] + "." + parts[2] });
                        break;
                    case "choice":
                        var choice = new RiverChoice { HelpingTitle = Number(parts[2]) };
                        for (var index = 3; index < parts.Length; index++) choice.Results.Add(Effects(parts[index]));
                        book.Events[book.Events.Count - 1].Choices[Number(parts[1])] = choice;
                        break;
                    case "place":
                        var kind = (PlaceKind)Enum.Parse(typeof(PlaceKind), parts[2]);
                        book.Places.Add(new RiverPlace { Part = Number(parts[1]), Kind = kind, Id = (book.Places.Count + 1).ToString(CultureInfo.InvariantCulture), IsLookout = parts.Length > 3 });
                        break;
                    case "person":
                        book.People.Add(Number(parts[1]));
                        break;
                    case "camp":
                        book.CampNews.Add(new CampEvent { Mood = "-=+".IndexOf(parts[1][0]) - 1, Effects = Effects(parts[2]) });
                        break;
                    case "irontext":
                        book.IronTeethTexts.Add(parts[1]);
                        break;
                    default:
                        throw new FormatException("Unknown line in the river's list: " + line);
                }
            }

            return book;
        }

        private static List<KeyValuePair<char, double>> Effects(string text)
        {
            var effects = new List<KeyValuePair<char, double>>();
            if (text.Length == 0) return effects;
            foreach (var part in text.Split(',')) effects.Add(new KeyValuePair<char, double>(part[0], double.Parse(part.Substring(1), CultureInfo.InvariantCulture)));
            return effects;
        }

        private static int Number(string text) => int.Parse(text, CultureInfo.InvariantCulture);
    }
}
