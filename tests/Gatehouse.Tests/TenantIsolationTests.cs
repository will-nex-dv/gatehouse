using Gatehouse.Api.Data;
using Gatehouse.Api.Domain;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace Gatehouse.Tests;

public sealed class TenantIsolationTests
{
    private static Document CreateDocument(
        Guid organizationId,
        string title,
        string content,
        Guid? id = null) =>
        new()
        {
            Id = id ?? Guid.NewGuid(),
            OrganizationId = organizationId,
            CreatedByUserId = Guid.NewGuid(),
            Title = title,
            Content = content,
            Status = DocumentStatus.Draft,
            CreatedAt = DateTime.UtcNow,
            UpdatedAt = DateTime.UtcNow
        };

    [Fact]
    public async Task Documents_QueryFilter_Isolates_Organizations()
    {
        var dbName = Guid.NewGuid().ToString();
        var orgA = Guid.NewGuid();
        var orgB = Guid.NewGuid();

        var options = new DbContextOptionsBuilder<GatehouseDbContext>()
            .UseInMemoryDatabase(dbName)
            .Options;

        await using (var seedContext = new GatehouseDbContext(options, new FakeTenantProvider(null)))
        {
            seedContext.Documents.AddRange(
                CreateDocument(orgA, "Doc A", "Secret A"),
                CreateDocument(orgB, "Doc B", "Secret B"));
            await seedContext.SaveChangesAsync();
        }

        await using var tenantAContext = new GatehouseDbContext(options, new FakeTenantProvider(orgA));
        var visibleToA = await tenantAContext.Documents.ToListAsync();

        Assert.Single(visibleToA);
        Assert.Equal("Doc A", visibleToA[0].Title);
    }

    [Fact]
    public async Task DirectLookupById_FromAnotherTenant_ReturnsNull_PreventingIdorBola()
    {
        var dbName = Guid.NewGuid().ToString();
        var orgA = Guid.NewGuid();
        var orgB = Guid.NewGuid();
        var secretDocId = Guid.NewGuid();

        var options = new DbContextOptionsBuilder<GatehouseDbContext>()
            .UseInMemoryDatabase(dbName)
            .Options;

        await using (var seedContext = new GatehouseDbContext(options, new FakeTenantProvider(orgB)))
        {
            seedContext.Documents.Add(
                CreateDocument(orgB, "Board Minutes", "Confidential Q4 data", secretDocId));
            await seedContext.SaveChangesAsync();
        }

        // Simulated IDOR / BOLA attack: Tenant A queries Tenant B's document using its exact GUID
        await using var attackerContext = new GatehouseDbContext(options, new FakeTenantProvider(orgA));
        var stolenDocument = await attackerContext.Documents
            .SingleOrDefaultAsync(d => d.Id == secretDocId);

        Assert.Null(stolenDocument);
    }

    [Fact]
    public async Task Query_WithoutTenantContext_FailsClosed_ReturningEmpty()
    {
        var dbName = Guid.NewGuid().ToString();
        var orgA = Guid.NewGuid();

        var options = new DbContextOptionsBuilder<GatehouseDbContext>()
            .UseInMemoryDatabase(dbName)
            .Options;

        await using (var seedContext = new GatehouseDbContext(options, new FakeTenantProvider(orgA)))
        {
            seedContext.Documents.Add(CreateDocument(orgA, "Doc A", "Secret A"));
            await seedContext.SaveChangesAsync();
        }

        // Missing or unauthenticated tenant context must return zero rows (fail-closed)
        await using var unauthenticatedContext = new GatehouseDbContext(options, new FakeTenantProvider(null));
        var leakedDocuments = await unauthenticatedContext.Documents.ToListAsync();

        Assert.Empty(leakedDocuments);
    }
}
