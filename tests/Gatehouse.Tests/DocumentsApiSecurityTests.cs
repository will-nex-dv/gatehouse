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

    [Fact]
    public async Task ApproveDocument_AsMemberRole_Returns403Forbidden_PreventingBfla()
    {
        await using var factory = new GatehouseApiFactory();
        var orgA = Guid.NewGuid();
        var creatorId = Guid.NewGuid();
        var otherMemberId = Guid.NewGuid();

        using var creatorClient = factory.CreateClient();
        SetBearerToken(creatorClient, GatehouseApiFactory.CreateToken(orgA, creatorId, role: "Member"));

        var createResponse = await creatorClient.PostAsJsonAsync(
            "/api/documents",
            new CreateDocumentRequest("Vendor Contract", "Terms for Q1"));
        var created = await createResponse.Content.ReadFromJsonAsync<DocumentResponse>();
        Assert.NotNull(created);

        // Simulated BFLA attack (OWASP API5:2023): standard Member attempts privileged approval
        using var memberClient = factory.CreateClient();
        SetBearerToken(memberClient, GatehouseApiFactory.CreateToken(orgA, otherMemberId, role: "Member"));

        var approveResponse = await memberClient.PostAsync($"/api/documents/{created.Id}/approve", null);

        Assert.Equal(HttpStatusCode.Forbidden, approveResponse.StatusCode);
    }

    [Fact]
    public async Task ApproveDocument_ByItsOwnCreator_Returns403Forbidden_EnforcingSeparationOfDuties()
    {
        await using var factory = new GatehouseApiFactory();
        var orgA = Guid.NewGuid();
        var creatorWithApproverRole = Guid.NewGuid();

        using var client = factory.CreateClient();
        SetBearerToken(client, GatehouseApiFactory.CreateToken(orgA, creatorWithApproverRole, role: "Approver"));

        var createResponse = await client.PostAsJsonAsync(
            "/api/documents",
            new CreateDocumentRequest("Wire Transfer Policy", "Self-created draft"));
        var created = await createResponse.Content.ReadFromJsonAsync<DocumentResponse>();
        Assert.NotNull(created);

        // Even with Approver role, the creator cannot approve their own document
        var selfApproveResponse = await client.PostAsync($"/api/documents/{created.Id}/approve", null);

        Assert.Equal(HttpStatusCode.Forbidden, selfApproveResponse.StatusCode);
    }

    [Fact]
    public async Task ApproveDocument_FromAnotherTenant_Returns404NotFound_PreventingCrossTenantApproval()
    {
        await using var factory = new GatehouseApiFactory();
        var orgA = Guid.NewGuid();
        var orgB = Guid.NewGuid();

        using var orgAClient = factory.CreateClient();
        SetBearerToken(orgAClient, GatehouseApiFactory.CreateToken(orgA, Guid.NewGuid(), role: "Member"));

        var createResponse = await orgAClient.PostAsJsonAsync(
            "/api/documents",
            new CreateDocumentRequest("Org A Roadmap", "Confidential roadmap"));
        var created = await createResponse.Content.ReadFromJsonAsync<DocumentResponse>();
        Assert.NotNull(created);

        // Admin in Org B attempts to approve Org A's document
        using var orgBAdminClient = factory.CreateClient();
        SetBearerToken(orgBAdminClient, GatehouseApiFactory.CreateToken(orgB, Guid.NewGuid(), role: "Admin"));

        var crossTenantApprove = await orgBAdminClient.PostAsync($"/api/documents/{created.Id}/approve", null);

        Assert.Equal(HttpStatusCode.NotFound, crossTenantApprove.StatusCode);
    }

    [Fact]
    public async Task ApproveDocument_AsDifferentApproverInSameTenant_ApprovesOnceAndRejectsDuplicate()
    {
        await using var factory = new GatehouseApiFactory();
        var orgA = Guid.NewGuid();
        var creatorId = Guid.NewGuid();
        var approverId = Guid.NewGuid();

        using var creatorClient = factory.CreateClient();
        SetBearerToken(creatorClient, GatehouseApiFactory.CreateToken(orgA, creatorId, role: "Member"));

        var createResponse = await creatorClient.PostAsJsonAsync(
            "/api/documents",
            new CreateDocumentRequest("SOC 2 Access Policy", "Quarterly review"));
        var created = await createResponse.Content.ReadFromJsonAsync<DocumentResponse>();
        Assert.NotNull(created);

        using var approverClient = factory.CreateClient();
        SetBearerToken(approverClient, GatehouseApiFactory.CreateToken(orgA, approverId, role: "Approver"));

        var approveResponse = await approverClient.PostAsync($"/api/documents/{created.Id}/approve", null);

        Assert.Equal(HttpStatusCode.OK, approveResponse.StatusCode);
        var approved = await approveResponse.Content.ReadFromJsonAsync<DocumentResponse>();
        Assert.NotNull(approved);
        Assert.Equal(DocumentStatus.Approved, approved.Status);
        Assert.Equal(approverId, approved.ApprovedByUserId);

        // Re-approving an already approved document must return 409 Conflict
        var duplicateApprove = await approverClient.PostAsync($"/api/documents/{created.Id}/approve", null);
        Assert.Equal(HttpStatusCode.Conflict, duplicateApprove.StatusCode);
    }
}
