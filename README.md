\# Gatehouse



\[!\[Gatehouse CI](https://github.com/will-nex-dv/gatehouse/actions/workflows/ci.yml/badge.svg)](https://github.com/will-nex-dv/gatehouse/actions/workflows/ci.yml)



\*\*Gatehouse\*\* is a multi-tenant \*\*.NET 8\*\* document approval backend engineered around \*\*Product Security\*\* and \*\*OWASP API Security Top 10\*\* defenses. Rather than treating authorization as an afterthought, tenant boundaries, claim validation, and separation of duties are enforced structurally and verified through automated negative security tests.



\---



\## Security Controls \& OWASP Mapping



| Risk | Control Implemented | Verification |

| :--- | :--- | :--- |

| \*\*API1:2023 — BOLA / IDOR\*\* | Fail-closed EF Core Global Query Filters bound to a `Scoped` `ITenantProvider` (`org\_id` claim parsed via `Guid.TryParse`). Cross-tenant lookups return `404 Not Found` to prevent GUID enumeration. | Automated EF Core \& HTTP integration tests (`TenantIsolationTests`, `DocumentsApiSecurityTests`) |

| \*\*API2:2023 — Broken Authentication\*\* | HS256 JWT Bearer validation with explicit algorithm pinning (`ValidAlgorithms = \[HmacSha256]`), strict issuer/audience/lifetime checks, 1-minute clock skew, `MapInboundClaims = false`, and fail-fast startup validation requiring a $\\ge$ 32-byte signing key. | Unauthenticated requests rejected with `401 Unauthorized`; missing `org\_id` fails closed |

| \*\*API3:2023 — Mass Assignment\*\* | Strict input/output DTO records (`CreateDocumentRequest`, `DocumentResponse`). Server-owned fields (`OrganizationId`, `CreatedByUserId`, `Status`, `ApprovedByUserId`) are never bound from client JSON. | Integration test sends spoofed `organizationId`, `status`, and `approvedByUserId` fields and asserts they are ignored |

| \*\*API5:2023 — BFLA \& Separation of Duties\*\* | Approval endpoint requires `Approver` or `Admin` role policy and rejects self-approval when `ApprovedByUserId == CreatedByUserId`. | Negative HTTP tests verify `403 Forbidden` for `Member` role and self-approval attempts |

| \*\*SDLC / Supply Chain Hygiene\*\* | GitHub Actions CI running on `ubuntu-latest` enforces `Release` builds with `TreatWarningsAsErrors=true`, paired with `main` branch protection requiring PRs and green status checks. | Live CI badge and protected `main` ruleset |



\---



\## Architecture Overview



```text

HTTP Request (Bearer JWT)

&#x20;       │

&#x20;       ▼

JWT Bearer Middleware (HS256 pinned, MapInboundClaims = false)

&#x20;       │

&#x20;       ▼

HttpContextTenantProvider (Scoped -> parses org\_id claim safely via Guid.TryParse)

&#x20;       │

&#x20;       ▼

Minimal API Endpoints (/api/documents) + RBAC Policies + Input DTO Allow-Listing

&#x20;       │

&#x20;       ▼

GatehouseDbContext (EF Core Fail-Closed Global Query Filters: CurrentOrganizationId != null \&\& ...)

&#x20;       │

&#x20;       ▼

PostgreSQL (Npgsql) / EF Core InMemory (Automated Integration Tests)

```



\---



\## API Endpoints



All endpoints require a valid `Authorization: Bearer <jwt>` header containing `sub`, `org\_id`, and `role` claims.



| Method | Route | Role Required | Description |

| :--- | :--- | :--- | :--- |

| `GET` | `/api/documents` | Authenticated | Lists documents scoped strictly to the caller's `org\_id`. |

| `GET` | `/api/documents/{id}` | Authenticated | Retrieves a document by ID; returns `404` if missing or owned by another tenant. |

| `POST` | `/api/documents` | Authenticated | Creates a `Draft` document using server-derived tenant and user identity. |

| `POST` | `/api/documents/{id}/approve` | `Approver`, `Admin` | Approves a draft document within the caller's tenant; blocks self-approval (`403`). |



\---



\## Running Locally \& Verifying Security Tests



\### Prerequisites

\* \[.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0)



\### Build \& Test (matches CI)

```bash

dotnet restore

dotnet build --configuration Release -p:TreatWarningsAsErrors=true

dotnet test --no-build --configuration Release --verbosity normal

```



\### Configuration Notes

\* Local development JWT configuration lives in `src/Gatehouse.Api/appsettings.Development.json` (for local use only).

\* Production deployments should inject `ConnectionStrings\_\_DefaultConnection`, `Jwt\_\_Key` ($\\ge$ 32 bytes), `Jwt\_\_Issuer`, and `Jwt\_\_Audience` via environment variables or a secret manager.



\---



\## Project Structure



```text

gatehouse/

├── .github/workflows/ci.yml        # Strict Release build + xUnit test pipeline

├── Directory.Build.props           # Deterministic MSBuild config for SHA-256 Git repos

├── src/Gatehouse.Api/

│   ├── Contracts/                  # DTO records preventing Mass Assignment

│   ├── Data/                       # GatehouseDbContext with fail-closed query filters

│   ├── Domain/                     # Organization, User, Document, DocumentStatus

│   ├── Endpoints/                  # Minimal API route handlers

│   └── Tenancy/                    # ITenantProvider \& HttpContextTenantProvider

└── tests/Gatehouse.Tests/

&#x20;   ├── DocumentsApiSecurityTests.cs # HTTP 401/403/404, BOLA, BFLA, Mass Assignment tests

&#x20;   ├── GatehouseApiFactory.cs       # In-memory WebApplicationFactory<Program> harness

&#x20;   └── TenantIsolationTests.cs      # EF Core query filter \& fail-closed unit tests

```

