using Asm.MooBank.Domain.Entities.Account;
using Asm.MooBank.Domain.Entities.Instrument;
using Asm.MooBank.Domain.Entities.Instrument.Specifications;
using Asm.MooBank.Domain.Tests.Support;

namespace Asm.MooBank.Domain.Tests.Specifications;

/// <summary>
/// Unit tests for the <see cref="AccessibleSpecification{T}"/> specification.
/// </summary>
public class AccessibleSpecificationTests
{
    private static readonly DateOnly _closed = new(2020, 1, 31);

    private readonly TestEntities _entities = new();

    /// <summary>
    /// Given open and closed instruments belonging to the user, a family member and another family
    /// When AccessibleSpecification.Apply is called
    /// Then the user's own and those the family member shares are returned, open or closed
    /// </summary>
    [Fact]
    [Trait("Category", "Unit")]
    public void Apply_WithOpenAndClosedInstruments_ReturnsOwnedAndFamilyShared()
    {
        // Arrange
        var familyMemberId = Guid.NewGuid();
        List<LogicalAccount> accessible =
        [
            CreateInstrument(TestModels.UserId, TestModels.FamilyId, false, null),
            CreateInstrument(TestModels.UserId, TestModels.FamilyId, false, _closed),
            CreateInstrument(familyMemberId, TestModels.FamilyId, true, null),
            CreateInstrument(familyMemberId, TestModels.FamilyId, true, _closed),
        ];
        List<LogicalAccount> inaccessible =
        [
            CreateInstrument(familyMemberId, TestModels.FamilyId, false, null),
            CreateInstrument(Guid.NewGuid(), TestModels.OtherFamilyId, true, null),
            CreateInstrument(Guid.NewGuid(), TestModels.OtherFamilyId, true, _closed),
        ];
        var spec = new AccessibleSpecification<LogicalAccount>(TestModels.UserId, TestModels.FamilyId);

        // Act
        var result = spec.Apply(accessible.Concat(inaccessible).AsQueryable());

        // Assert
        Assert.Equal(accessible, result);
    }

    private LogicalAccount CreateInstrument(Guid ownerId, Guid familyId, bool shareWithFamily, DateOnly? closedDate)
    {
        var owner = _entities.CreateUser(ownerId, familyId);

        return new LogicalAccount(Guid.NewGuid(), [])
        {
            Name = _entities.Faker.Company.CompanyName(),
            Currency = "AUD",
            ShareWithFamily = shareWithFamily,
            ClosedDate = closedDate,
            Owners = [new InstrumentOwner { UserId = ownerId, User = owner }],
        };
    }
}
