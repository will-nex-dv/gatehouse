using Gatehouse.Api.Tenancy;

namespace Gatehouse.Tests;

internal sealed class FakeTenantProvider : ITenantProvider
{
    public FakeTenantProvider(Guid? organizationId)
    {
        CurrentOrganizationId = organizationId;
    }

    public Guid? CurrentOrganizationId { get; }
}
