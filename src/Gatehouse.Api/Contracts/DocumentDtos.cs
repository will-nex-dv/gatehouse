using Gatehouse.Api.Domain;

namespace Gatehouse.Api.Contracts;

public sealed record CreateDocumentRequest(string Title, string Content);

public sealed record DocumentResponse(
    Guid Id,
    string Title,
    string Content,
    DocumentStatus Status,
    Guid CreatedByUserId,
    Guid? ApprovedByUserId,
    DateTime CreatedAt,
    DateTime UpdatedAt);
