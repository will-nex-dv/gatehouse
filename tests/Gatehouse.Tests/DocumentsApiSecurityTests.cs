using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using Gatehouse.Api.Contracts;
using Gatehouse.Api.Domain;

namespace Gatehouse.Tests;

public sealed class DocumentsApiSecurityTests
{
    private static void SetBearerToken(HttpClient client, string token)
    {
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
    }

    [Fact]
    public async Task GetDocuments_WithoutToken_Returns401Unauthorized()
    {
        await using var factory = new GatehouseApiFactory();
        using var client = factory.CreateClient();

        var response = await client.GetAsync("/api/documents");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task GetDocumentById_FromAnotherTenant_Returns404NotFound_PreventingHttpBola()
    {
        await using var factory = new GatehouseApiFactory();
        var orgA = Guid.NewGuid();
        var orgB = Guid.NewGuid();
        var userA = Guid.NewGuid();
        var userB = Guid.NewGuid();

        using var clientA = factory.CreateClient();
        SetBearerToken(clientA, GatehouseApiFactory.CreateToken(orgA, userA));

        var createResponse = await clientA.PostAsJsonAsync(
            "/api/documents",
            new CreateDocumentRequest("Q4 Security Review", "Internal findings for Org A"));

        Assert.Equal(HttpStatusCode.Created, createResponse.StatusCode);
        var created = await createResponse.Content.ReadFromJsonAsync<DocumentResponse>();
        Assert.NotNull(created);

        // Tenant A can retrieve its own document
        var ownerGetResponse = await clientA.GetAsync($"/api/documents/{created.Id}");
        Assert.Equal(HttpStatusCode.OK, ownerGetResponse.StatusCode);

        // Simulated HTTP BOLA attack: Tenant B requests Tenant A's document by exact GUID
        using var clientB = factory.CreateClient();
        SetBearerToken(clientB, GatehouseApiFactory.CreateToken(orgB, userB));

        var bolaResponse = await clientB.GetAsync($"/api/documents/{created.Id}");
        Assert.Equal(HttpStatusCode.NotFound, bolaResponse.StatusCode);

        var tenantBList = await clientB.GetFromJsonAsync<List<DocumentResponse>>("/api/documents");
        Assert.NotNull(tenantBList);
        Assert.Empty(tenantBList);
    }

    [Fact]
    public async Task CreateDocument_WithMassAssignmentPayload_IgnoresClientControlledFields()
    {
        await using var factory = new GatehouseApiFactory();
        var orgA = Guid.NewGuid();
        var orgB = Guid.NewGuid();
        var userA = Guid.NewGuid();
        var fakeApproverId = Guid.NewGuid();

        using var clientA = factory.CreateClient();
        SetBearerToken(clientA, GatehouseApiFactory.CreateToken(orgA, userA));

        var maliciousJson = $$"""
        {
          "title": "Legitimate Title",
          "content": "Body text",
          "organizationId": "{{orgB}}",
          "approvedByUserId": "{{fakeApproverId}}",
          "status": 1
        }
        """;

        using var payload = new StringContent(maliciousJson, Encoding.UTF8, "application/json");
        var createResponse = await clientA.PostAsync("/api/documents", payload);

        Assert.Equal(HttpStatusCode.Created, createResponse.StatusCode);
        var created = await createResponse.Content.ReadFromJsonAsync<DocumentResponse>();
        Assert.NotNull(created);
        Assert.Equal(DocumentStatus.Draft, created.Status);
        Assert.Null(created.ApprovedByUserId);
        Assert.Equal(userA, created.CreatedByUserId);

        // Confirm the document was bound to orgA (from JWT), not orgB (from JSON)
        using var clientB = factory.CreateClient();
        SetBearerToken(clientB, GatehouseApiFactory.CreateToken(orgB, Guid.NewGuid()));

        var crossTenantLookup = await clientB.GetAsync($"/api/documents/{created.Id}");
        Assert.Equal(HttpStatusCode.NotFound, crossTenantLookup.StatusCode);
    }

    [Fact]
    public async Task Requests_WithValidJwtButMissingOrgIdClaim_FailClosed()
    {
        await using var factory = new GatehouseApiFactory();
        using var client = factory.CreateClient();
        SetBearerToken(client, GatehouseApiFactory.CreateToken(organizationId: null, userId: Guid.NewGuid()));

        var createResponse = await client.PostAsJsonAsync(
            "/api/documents",
            new CreateDocumentRequest("Orphan Document", "Should be rejected"));

        Assert.Equal(HttpStatusCode.Forbidden, createResponse.StatusCode);

        var listResponse = await client.GetAsync("/api/documents");
        Assert.Equal(HttpStatusCode.OK, listResponse.StatusCode);
        var documents = await listResponse.Content.ReadFromJsonAsync<List<DocumentResponse>>();
        Assert.NotNull(documents);
        Assert.Empty(documents);
    }
}
