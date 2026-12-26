using Asm.MooBank.Models;

namespace Asm.MooBank.Core.Tests.Models;

public class AccountTagPurposesTests
{
    [Fact]
    [Trait("Category", "Unit")]
    public void For_Superannuation_ReturnsContributionAndDeductionPurposes()
    {
        var result = AccountTagPurposes.For(AccountType.Superannuation);

        Assert.Equal([TagPurpose.EmployerContribution, TagPurpose.PersonalContribution, TagPurpose.ContributionsTax, TagPurpose.Insurance], result);
    }

    [Fact]
    [Trait("Category", "Unit")]
    public void For_Savings_ReturnsInterestOnly()
    {
        Assert.Equal([TagPurpose.Interest], AccountTagPurposes.For(AccountType.Savings));
    }
}
