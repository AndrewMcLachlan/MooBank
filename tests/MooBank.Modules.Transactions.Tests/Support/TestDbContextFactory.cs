using Asm.Domain.Infrastructure;
using Asm.MooBank.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace Asm.MooBank.Modules.Transactions.Tests.Support;

public static class TestDbContextFactory
{
    public static MooBankContext Create(Asm.MooBank.Models.User user, string? databaseName = null)
    {
        databaseName ??= Guid.NewGuid().ToString();

        var options = new DbContextOptionsBuilder<MooBankContext>()
            .UseInMemoryDatabase(databaseName)
            .Options;

        var publisher = new Mock<IPublisher>();
        var userDataProvider = new Mock<Security.IUserDataProvider>();
        userDataProvider.Setup(p => p.GetCurrentUser()).Returns(user);
        userDataProvider.Setup(p => p.CurrentUserId).Returns(user.Id);

        var context = new MooBankContext(options, publisher.Object, userDataProvider.Object);

        context.Database.EnsureCreated();

        return context;
    }

    public static Asm.MooBank.Models.User CreateTestUser(Guid? familyId = null) =>
        new()
        {
            Id = Guid.NewGuid(),
            EmailAddress = "test@test.com",
            FamilyId = familyId ?? Guid.NewGuid(),
            Currency = "AUD",
        };
}
