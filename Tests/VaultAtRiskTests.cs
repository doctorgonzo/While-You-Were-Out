using NUnit.Framework;

namespace WhileYouWereOut.Tests;

/// <summary>How much of the vault a new player's insurance covers, which is what decides when he brings up the bank.</summary>
public sealed class VaultAtRiskTests
{
    [Test]
    public void TheGameHearsHowMuchOfTheVaultIsInsured()
    {
        using var server = new TestServer();
        var amy = server.Join("Amy");
        int AtRisk()
        {
            var money = amy.Need("GET", "/money");
            return money.GetProperty("vault").GetInt32() - money.GetProperty("covered").GetInt32();
        }
        Assert.That(AtRisk(), Is.Zero, "what they moved in with is all insured");
        server.Sql("UPDATE money SET vault = vault + 4000 WHERE account = $0", amy.Id);
        Assert.That(AtRisk(), Is.EqualTo(4000), "what they've made since isn't");
        server.Sql("UPDATE money SET insured_until = 0, vault = 3500 WHERE account = $0", amy.Id);
        Assert.That(AtRisk(), Is.EqualTo(3500), "none of it is, once the insurance runs out");
    }
}
