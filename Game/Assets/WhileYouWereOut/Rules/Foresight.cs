using System.Linq;

namespace WhileYouWereOut.Rules
{
    /// <summary>
    /// What the inside of one of our own houses or shops will be, before anybody's asked. Every game has the same ones, so it can be put
    /// up while you're walking to the door. It's only a guess: if the server says anything different, that's the one that goes up, and
    /// nothing's ever guessed about a player's house. (docs/plan-one-body.md, step 3d)
    /// </summary>
    public static class Foresight
    {
        /// <summary>A house the way a burglar's told about it. How much is in the vault isn't known, only how it looks.</summary>
        public static HouseLayout AsTold(string text, int stacks)
        {
            var house = HouseFile.Read(text);
            (house.VaultCash, house.VaultShown) = (0, stacks);
            house.Settle();
            house.FillSafes(Catalog.UnknownSlot);
            return house;
        }

        /// <summary>What's put away is never told, so it isn't guessed either.</summary>
        public static HouseLayout Guess(int lot) =>
            AsTold(string.Join("\n", HouseFile.Write(StandIns.For(lot)).Split('\n').Where(l => !l.StartsWith("stored "))), HouseLayout.StacksFor(Shop.StandInCash));

        /// <summary>Whether they'd look and work just the same, wherever anybody starts in them.</summary>
        public static bool WasRight(HouseLayout guess, HouseLayout told) =>
            guess.VaultStacks == told.VaultStacks && !told.Loot.Any(l => l.Yours) && HouseFile.Write(guess) == HouseFile.Write(told);
    }
}
