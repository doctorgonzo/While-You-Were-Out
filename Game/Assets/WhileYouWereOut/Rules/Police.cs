namespace WhileYouWereOut.Rules
{
    /// <summary>How long the police take. It depends on which part of the street it is, and it's never quite the same twice.</summary>
    public static class Police
    {
        /// <summary>The alarm panel beeps for this long before it calls anyone. Cutting the power in that time stops it.</summary>
        public const float CallDelay = 10;

        /// <summary>How long before they arrive the sirens can be heard, and how fast they come.</summary>
        public const float SirensFor = 30, Speed = 11;

        const int LotsPerPart = 4;
        static readonly int[] Averages = { 150, 120, 135, 105 };

        /// <summary>Shops have more windows to look in by, and more friends at the station.</summary>
        const int ToShops = 85;

        /// <summary>A bank's alarm goes straight to the station.</summary>
        const int ToBanks = 55;

        /// <summary>Seconds from the alarm going off until they're there, on average.</summary>
        public static int Average(int lot, bool shop = false) =>
            Business.On(lot) is { Id: Business.BankId } ? ToBanks : shop || Business.On(lot) != null ? ToShops : Averages[lot / LotsPerPart % Averages.Length];

        /// <summary>For one break-in. Chance is from 0 to 1.</summary>
        public static float Response(int lot, double chance, bool shop = false) => Average(lot, shop) * (0.9f + 0.2f * (float)chance);
    }
}
