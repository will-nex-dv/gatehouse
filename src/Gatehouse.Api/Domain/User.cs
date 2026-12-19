namespace Gatehouse.Api.Domain;

public sealed class User
{
    public Guid Id { get; set; }
    public Guid OrganizationId { get; set; }
    public string Email { get; set; } = string.Empty;
    public string Role { get; set; } = "Member";
    public Organization? Organization { get; set; }
}