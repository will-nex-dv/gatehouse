using System.Security.Claims;
using Gatehouse.Api.Contracts;
using Gatehouse.Api.Data;
using Gatehouse.Api.Domain;
using Gatehouse.Api.Tenancy;
using Microsoft.EntityFrameworkCore;

namespace Gatehouse.Api.Endpoints;

public static class DocumentEndpoints
{
    public static void MapDocumentEndpoints(this WebApplication app)
    {
        var group = app.MapGroup("/api/documents")
            .RequireAuthorization();

        group.MapGet("/", async (GatehouseDbContext db) =>
        {
            var documents = await db.Documents
                .AsNoTracking()
                .OrderByDescending(d => d.CreatedAt)
                .Select(d => new DocumentResponse(
                    d.Id,
                    d.Title,
                    d.Content,
                    d.Status,
                    d.CreatedByUserId,
                    d.ApprovedByUserId,
                    d.CreatedAt,
                    d.UpdatedAt))
                .ToListAsync();

            return Results.Ok(documents);
        });

        group.MapGet("/{id:guid}", async (Guid id, GatehouseDbContext db) =>
        {
            var document = await db.Documents
                .AsNoTracking()
                .Where(d => d.Id == id)
                .Select(d => new DocumentResponse(
                    d.Id,
                    d.Title,
                    d.Content,
                    d.Status,
                    d.CreatedByUserId,
                    d.ApprovedByUserId,
                    d.CreatedAt,
                    d.UpdatedAt))
                .SingleOrDefaultAsync();

            // Return 404 rather than 403 so callers cannot enumerate valid GUIDs across tenants.
            return document is null ? Results.NotFound() : Results.Ok(document);
        });

        group.MapPost("/", async (
            CreateDocumentRequest request,
            ClaimsPrincipal user,
            GatehouseDbContext db,
            ITenantProvider tenantProvider) =>
        {
            var userIdClaim = user.FindFirstValue("sub");
            if (tenantProvider.CurrentOrganizationId is not { } organizationId ||
                !Guid.TryParse(userIdClaim, out var userId))
            {
                return Results.Forbid();
            }

            var errors = new Dictionary<string, string[]>();
            if (string.IsNullOrWhiteSpace(request.Title) || request.Title.Trim().Length is < 3 or > 250)
            {
                errors["title"] = ["Title must be between 3 and 250 characters."];
            }

            if (string.IsNullOrWhiteSpace(request.Content))
            {
                errors["content"] = ["Content is required."];
            }

            if (errors.Count > 0)
            {
                return Results.ValidationProblem(errors);
            }

            var now = DateTime.UtcNow;
            var document = new Document
            {
                Id = Guid.NewGuid(),
                OrganizationId = organizationId,
                CreatedByUserId = userId,
                Title = request.Title.Trim(),
                Content = request.Content.Trim(),
                Status = DocumentStatus.Draft,
                CreatedAt = now,
                UpdatedAt = now
            };

            db.Documents.Add(document);
            await db.SaveChangesAsync();

            var response = new DocumentResponse(
                document.Id,
                document.Title,
                document.Content,
                document.Status,
                document.CreatedByUserId,
                document.ApprovedByUserId,
                document.CreatedAt,
                document.UpdatedAt);

            return Results.Created($"/api/documents/{document.Id}", response);
        });
    }
}
