namespace Gatehouse.Api.Tenancy;

public interface ITenantProvider
{
    Guid? CurrentOrganizationId { get; }
}
