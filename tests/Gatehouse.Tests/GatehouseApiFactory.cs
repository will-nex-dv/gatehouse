using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text;
using Gatehouse.Api.Data;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.Tokens;

namespace Gatehouse.Tests;

internal sealed class GatehouseApiFactory : WebApplicationFactory<Program>
{
    private const string TestIssuer = "gatehouse-tests";
    private const string TestAudience = "gatehouse-api";
    private const string TestSigningKey = "INTEGRATION-TEST-SIGNING-KEY-AT-LEAST-32-BYTES!";
    private readonly string _databaseName = $"gatehouse-http-tests-{Guid.NewGuid()}";

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");

        builder.ConfigureAppConfiguration((_, config) =>
        {
            config.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Jwt:Issuer"] = TestIssuer,
                ["Jwt:Audience"] = TestAudience,
                ["Jwt:Key"] = TestSigningKey
            });
        });

        builder.ConfigureServices(services =>
        {
            var dbContextDescriptors = services
                .Where(d => d.ServiceType == typeof(DbContextOptions<GatehouseDbContext>) ||
                            d.ServiceType == typeof(DbContextOptions))
                .ToList();

            foreach (var descriptor in dbContextDescriptors)
            {
                services.Remove(descriptor);
            }

            services.AddDbContext<GatehouseDbContext>(options =>
                options.UseInMemoryDatabase(_databaseName));
        });
    }

    public static string CreateToken(Guid? organizationId, Guid? userId = null, string role = "Member")
    {
        var claims = new List<Claim>
        {
            new("role", role)
        };

        if (userId is not null)
        {
            claims.Add(new("sub", userId.Value.ToString()));
        }

        if (organizationId is not null)
        {
            claims.Add(new("org_id", organizationId.Value.ToString()));
        }

        var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(TestSigningKey));
        var credentials = new SigningCredentials(key, SecurityAlgorithms.HmacSha256);

        var token = new JwtSecurityToken(
            issuer: TestIssuer,
            audience: TestAudience,
            claims: claims,
            expires: DateTime.UtcNow.AddMinutes(15),
            signingCredentials: credentials);

        return new JwtSecurityTokenHandler().WriteToken(token);
    }
}
