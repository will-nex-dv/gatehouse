using System.Security.Claims;

namespace Gatehouse.Api.Tenancy;

public sealed class HttpContextTenantProvider : ITenantProvider
{
    public const string OrganizationIdClaimType = "org_id";
    private readonly IHttpContextAccessor _httpContextAccessor;

    public HttpContextTenantProvider(IHttpContextAccessor httpContextAccessor)
    {
        _httpContextAccessor = httpContextAccessor;
    }

    public Guid? CurrentOrganizationId
    {
        get
        {
            var claimValue = _httpContextAccessor.HttpContext?.User.FindFirstValue(OrganizationIdClaimType);
            return Guid.TryParse(claimValue, out var organizationId) ? organizationId : null;
        }
    }
}
