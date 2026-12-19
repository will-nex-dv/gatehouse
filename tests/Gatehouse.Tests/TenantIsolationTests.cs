using Gatehouse.Api.Data;
using Gatehouse.Api.Domain;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace Gatehouse.Tests;

public sealed class TenantIsolationTests
{
    [Fact]
    public async Task Documents_QueryFilter_Isolates_Organizations()
    {
        var dbName = Guid.NewGuid().ToString();
        var orgA = Guid.NewGuid();
        var orgB = Guid.NewGuid();

        var options = new DbContextOptionsBuilder<GatehouseDbContext>()
            .UseInMemoryDatabase(dbName)
            .Options;

        await using (var seedContext = new GatehouseDbContext(options))
        {
            seedContext.Documents.AddRange(
                new Document
                {
                    Id = Guid.NewGuid(),
                    OrganizationId = orgA,
                    CreatedByUserId = Guid.NewGuid(),
                    Title = "Doc A",
                    Content = "Secret A",
                    CreatedAt = DateTime.UtcNow,
                    UpdatedAt = DateTime.UtcNow
                },
                new Document
                {
                    Id = Guid.NewGuid(),
                    OrganizationId = orgB,
                    CreatedByUserId = Guid.NewGuid(),
                    Title = "Doc B",
                    Content = "Secret B",
                    CreatedAt = DateTime.UtcNow,
                    UpdatedAt = DateTime.UtcNow
                });
            await seedContext.SaveChangesAsync();
        }

        await using var tenantAContext = new GatehouseDbContext(options, orgA);
        var visibleToA = await tenantAContext.Documents.ToListAsync();

        Assert.Single(visibleToA);
        Assert.Equal("Doc A", visibleToA[0].Title);
    }
}