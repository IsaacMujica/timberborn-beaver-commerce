using System.Collections.Generic;

namespace BeaverExpeditions
{
    /// <summary>In Searching the team is home, and somebody is still missing out there.</summary>
    public enum TripState { None, Gathering, Out, WayHome, Searching }

    public enum ScoutPlace { WithTeam, CarryingLetter, Home, CarryingAnswer, Missing }

    public enum LetterState { None, OnItsWay, Unread, Answered }

    public enum TripEvent
    {
        GaveUp, LetterSent, LetterArrived, AnswerArrived, DecidedAlone, Resolved, ReachedPart, TurnedBack, BadDay, CameHome, NobodyLeft,
        Supplied, Stranded, SavedThemselves, HelpCame, FoundTeam, SearchOver
    }

    /// <summary>Why a scout dies on the river. What the game itself does, such as old age, is not in here.</summary>
    public enum Fate { None, Wound, SecondWound, Hunger, NeverFound }

    /// <summary>What the player should think about, from the letters alone.</summary>
    public enum Advice { None, NoPaper, SupplyOrCallHome, Rescue }

    /// <summary>The book of a team. Trips that left before version 0.9, rescues, and trips without that setting know neither books nor drawn maps.</summary>
    public enum TripBook { OldRules, None, Whole, Worn }

    /// <summary>One beaver of the team.</summary>
    public sealed class Scout<T>
    {
        public Scout(T beaver, double points)
        {
            Beaver = beaver;
            Points = PointsBefore = points;
        }

        public T Beaver { get; }

        /// <summary>Points towards titles, with those of this trip.</summary>
        public double Points { get; set; }

        public double PointsBefore { get; set; }

        /// <summary>What it learned on this trip while the book was whole.</summary>
        public double PointsWithBook { get; set; }

        public int Title => RiverRules.Title(Points);
        public ScoutPlace Place { get; set; }

        /// <summary>The day on which a beaver on its way arrives, or on which a missing one is given up.</summary>
        public double Until { get; set; }

        /// <summary>Hurt on the way. At home this becomes the game's own injury.</summary>
        public bool Hurt { get; set; }

        public double HurtSince { get; set; }

        /// <summary>Inside the scout building, while the team gathers.</summary>
        public bool Ready { get; set; }

        /// <summary>The caller lets this beaver die, then calls Lose.</summary>
        public Fate Fate { get; set; }
    }

    /// <summary>An event that the team met, and what came of it.</summary>
    public sealed class News
    {
        public int Event { get; set; }

        /// <summary>0 for the first choice, 1 for the second, -1 while nothing is decided.</summary>
        public int Choice { get; set; } = -1;

        public int Result { get; set; }

        /// <summary>Who travelled with the team, and the weather: only for the story.</summary>
        public int Person { get; set; }

        public int Weather { get; set; }

        /// <summary>From 0 to 1, made when the event began.</summary>
        public double Roll { get; set; }

        /// <summary>It would have been worse without the book, which is worn out now.</summary>
        public bool BookHelped { get; set; }
    }

    /// <summary>How the team was when the last letter was written. The player never knows more than this.</summary>
    public sealed class Report
    {
        public double Day { get; set; }
        public double DaysHome { get; set; }
        public double SupplyDays { get; set; }
        public double Position { get; set; }
        public int Letters { get; set; }
        public int Hurt { get; set; }
        public int Scouts { get; set; }
        public int Missing { get; set; }
        public bool BookIsWhole { get; set; }
    }

    /// <summary>What the team takes along.</summary>
    public sealed class Packs
    {
        public int Food { get; set; }

        /// <summary>How much of the food is travel food.</summary>
        public int TravelFood { get; set; }

        public int Water { get; set; }
        public int Letters { get; set; }
        public int Medicine { get; set; }
        public List<int> Bundles { get; set; } = new List<int>();

        /// <summary>Most days of food that fit.</summary>
        public double MostDays { get; set; } = 99;

        public int Price { get; set; }
        public TripBook Book { get; set; }
        public TeamGifts Gifts { get; set; }
    }

    public readonly struct CampHelp
    {
        public CampHelp(double days, int healed, double shortCut = 0) => (Days, Healed, ShortCut) = (days, healed, shortCut);

        public double Days { get; }
        public int Healed { get; }

        /// <summary>Days of walking that a new path saves.</summary>
        public double ShortCut { get; }
    }

    /// <summary>What the river has in store. The game's lists stand behind it, or a test.</summary>
    public interface IRiver
    {
        RiverEvent Event(int index);

        /// <summary>The next event of this part. An event returns only when all others of the part were met.</summary>
        int DrawEvent(int part);

        int DrawPerson(int part);

        /// <summary>A place of this part that is not on the map yet and not in the list, or -1.</summary>
        int DrawPlace(int part, bool atTheEnd, IReadOnlyList<int> alreadySeen);

        /// <summary>The share of this part that is on the map.</summary>
        double Known(int part);

        double Nature(int theEvent);

        bool CampIsOpen(int part);

        bool HasRoad(int part);

        /// <summary>What an open camp gives to those who pass: days of supplies, and how many of the hurt it treats. Wakes a quiet camp.</summary>
        CampHelp VisitCamp(int part);

        /// <summary>From 0 up to, but not including, 1.</summary>
        double Random();
    }
}
