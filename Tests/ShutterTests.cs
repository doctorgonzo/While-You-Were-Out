using NUnit.Framework;
using WhileYouWereOut.Rules;

namespace WhileYouWereOut.Tests;

/// <summary>A shut shop's sign can still be read. (Issue 91)</summary>
public sealed class ShutterTests
{
    [Test]
    public void ShuttersFitUnderEverySignAndAwning()
    {
        const float signsHalf = 0.54f, boxOut = 0.40f, awningOut = 0.83f, awningDrops = 0.6f; // as they're modeled
        int awnings = 0;
        foreach (var shop in Business.TheBanks)
        {
            var sign = shop.Outside.Single(o => o.model.StartsWith("sign_"));
            Assert.That(shop.ShutterTop, Is.LessThan(sign.at.Y - signsHalf), shop.Name);
            Assert.That(shop.ShutterTop, Is.GreaterThan(2.12f), $"{shop.Name}: and the door's glass is still covered");
            foreach (var awning in shop.Outside.Where(o => o.model.StartsWith("awning_")))
            {
                awnings++;
                float from = shop.Front - awning.at.Z;
                Assert.That(shop.ShutterTop, Is.LessThan(awning.at.Y - awningDrops * (boxOut - from) / awningOut), $"{shop.Name}: under the awning");
            }
        }
        Assert.That(awnings, Is.GreaterThan(0));
    }
}
