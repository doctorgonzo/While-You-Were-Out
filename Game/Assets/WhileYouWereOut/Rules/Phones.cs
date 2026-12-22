#nullable enable
using System.Collections.Generic;
using System.Linq;
using System.Numerics;

namespace WhileYouWereOut.Rules
{
#pragma warning disable UAL0010, UAL0013 // the lines never change, so there's nothing to clean up
    /// <summary>
    /// The phone book, and what can be said on a call (docs/plan-phones.md). A phone goes by the lot it's on. One number rings one place.
    /// </summary>
    public static class Phones
    {
        /// <summary>The booth by the storage lot, and the phone inside the unit, which calls out but isn't in the book.</summary>
        public const int Booth = -1, Storage = -2;

        /// <summary>These only have one end. The game does the talking for the man, the bank, and work.</summary>
        public const int TheMan = -10, Bank = -11, Work = -12, Police = -911;

        /// <summary>How long it rings before it gives up, and how long the same caller has to leave that number alone after.</summary>
        public const float RingsFor = 20, LeaveAlone = 60;

        /// <summary>From the start of one ring to the start of the next.</summary>
        public const float RingEvery = 4;

        /// <summary>Seconds before somebody at work looks up and heads for it.</summary>
        public const float Notices = 1.5f;

        /// <summary>After somebody's dropped the phone, the line stays open this long, and then it's dead.</summary>
        public const float LeftHanging = 5;

        /// <summary>What a payphone takes, in cents, once somebody's picked up.</summary>
        public const int Coin = 25;

        /// <summary>How much of the usual time the police take for 911. It doesn't wait for the panel to finish beeping either.</summary>
        public const float EmergencyTakes = 0.6f;

        /// <summary>For calling 911 when nobody's robbing the place: the fine, and how many minutes until they'll take another call from there.</summary>
        public const int FalseAlarm = 600, NoMoreCallsFor = 30;

        /// <summary>Somebody who got out this many seconds ago was still a real burglar.</summary>
        public const int JustGone = 180;

        /// <summary>What a player can say, in the order it's offered. The user approved these.</summary>
        public static readonly IReadOnlyList<(string id, string line)> Lines = new[]
        {
            ("call_hello", "Hello?"), ("call_yeah", "Yeah?"),
            ("call_job", "Wanna do a job?"), ("call_in", "I'm in."), ("call_not_tonight", "Not tonight."), ("call_van", "I've got a van."),
            ("call_nobody_home", "Nobody's home. I checked."), ("call_not_this_line", "Not on this line."),
            ("call_fridge", "Is your refrigerator running?"), ("call_i_know", "I know what you did."), ("call_gas", "Gas company. Anybody home tonight?"), ("call_breathing", "(heavy breathing)"),
            ("call_who", "Who is this?"), ("call_wrong", "Wrong number."), ("call_stop", "Stop calling here."), ("call_bye", "Bye."),
        };

        /// <summary>What everybody who isn't a player says on one.</summary>
        static readonly IReadOnlyList<(string id, string line)> Others = new[]
        {
            ("resident_hello", "Hello?"), ("resident_who", "Who is this?"), ("resident_night", "It's the middle of the night!"),
            ("resident_not_interested", "Not interested."), ("resident_cops", "I'm calling the cops."),
            ("clerk_open", "Thanks for calling, we're open."), ("clerk_buy", "You gonna buy something?"),
            ("911_what", "911, what's your emergency?"), ("911_coming", "Stay on the line. They're on their way."),
            ("dropped", "(the phone hits the floor)"),
        };

        /// <summary>What's heard for anything that's said, whoever says it. Null if there's no such line.</summary>
        public static string? Words(string? id) => Lines.Concat(Others).FirstOrDefault(l => l.id == id).line;

        public static bool IsLine(string? id) => Lines.Any(l => l.id == id);

        /// <summary>
        /// The last seven digits. Every lot has its own, and they don't go up in order, so nobody can tell from the number where it is.
        /// </summary>
        public static string NumberOf(int place) => place switch
        {
            Police => "911",
            Booth => "555-0142",
            TheMan => "555-0187",
            Bank => "555-0110",
            Work => "555-0123",
            _ => $"555-{1000 + (int)((place * 7919L + 1234) % 9000):0000}",
        };

        public static string AddressOf(int lot, int given = 0) => $"{(given > 0 ? given : 100 + lot / 2 * 4 + (lot % 2 == 0 ? 1 : 2))} {Road.NameOf(Road.StreetOfHouse(lot / 2))}";

        /// <summary>Where the booth is on the street: how far along, and how far to the left.</summary>
        public static readonly Vector2 BoothAt = new Vector2(-2.5f, -Road.Edge - 0.7f);
    }
}
