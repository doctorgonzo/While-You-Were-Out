using NUnit.Framework;
using WhileYouWereOut.Rules;

namespace WhileYouWereOut.Tests;

/// <summary>Who's still there when the server goes quiet.</summary>
public class NewsClockTests
{
    const float Frame = 1 / 60f, GoneAfter = 3; // the second is what the game gives one person

    static void Run(NewsClock clock, float seconds, bool answers)
    {
        for (int i = 0; i < seconds / Frame; i++)
        {
            if (answers && i % 6 == 0) clock.Hear();
            clock.Run(Frame);
        }
    }

    [Test]
    public void SomebodyTheServerStopsMentioningIsGone()
    {
        var clock = new NewsClock();
        Run(clock, 5, true);
        float heard = clock.Now;
        Run(clock, GoneAfter + 0.1f, true);
        Assert.That(clock.Now - heard, Is.GreaterThan(GoneAfter));
    }

    [TestCase(3)]
    [TestCase(10)]
    [TestCase(14)]
    public void NobodyVanishesInAHiccup(float seconds)
    {
        var clock = new NewsClock();
        Run(clock, 5, true);
        float heard = clock.Now;
        Run(clock, seconds, false);
        Assert.That(clock.IsQuiet);
        Assert.That(clock.Now - heard, Is.LessThan(GoneAfter));

        // Everybody's had the same hiccup, so they aren't all in the first answer after it.
        Run(clock, 1.5f, true);
        Assert.That(clock.Now - heard, Is.LessThan(GoneAfter));
    }

    [Test]
    public void TheyDontStandThereForever()
    {
        var clock = new NewsClock();
        Run(clock, 5, true);
        float heard = clock.Now;
        Run(clock, NewsClock.Waits + GoneAfter, false);
        Assert.That(clock.Now - heard, Is.GreaterThan(GoneAfter));
    }
}
