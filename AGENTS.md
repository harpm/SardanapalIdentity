# Sardanapal Identity — Agent Guide

## Solution Overview

Sardanapal Identity is a .NET 8 identity management framework distributed as NuGet packages. It extends SardanapalCore to provide reusable authentication, authorization, user management, role management, claims management, and one-time password (OTP) capabilities for consuming applications.

### Architecture

The solution is organized into packages with distinct responsibilities:

- **Share and Localization** — Shared configuration, constants, password utilities, and localized messages.
- **ViewModel and Contract** — Data transfer models, validation, and interfaces for entities, repositories, and services.
- **Domain** — Generic identity entities, relationships, unit of work, and identity seeding.
- **Repository** — Repository abstractions and implementations supporting Entity Framework and in-memory storage.
- **Services** — Account, user, role, token, and OTP-based authentication services.
- **Authorization.Data and Authorization** — Request-scoped identity information, authentication middleware, and authorization filters.
- **OTP and OTP.Service** — OTP entities, generation, validation, and storage services, including Redis support.

Consuming solutions extend the generic base classes with their own entity and key types. Service operations use SardanapalCore's `IResponse` and `IResponse<T>` contracts to communicate outcomes and return data. Repository and service implementations support Entity Framework and in-memory variants where applicable.

### Main Flows

- **Authentication** — Account services validate credentials or OTP codes, apply login attempt limits, and issue JWTs containing identity, roles, claims, and applicable account restrictions.
- **Request authorization** — Authorization middleware reads the JWT from the `AUTH` header and validates it through the token service. The identity provider exposes the authenticated user's claims to the current request. Authorization filters enforce authentication, role, and access-right requirements.
- **Token refresh** — Optional refresh middleware renews tokens near expiration, preserves their claims and account restrictions, and returns the renewed token in the response `AUTH` header.
- **Identity management** — User and role managers coordinate identity operations through repositories and expose the results using the shared response contracts.
- **OTP** — OTP services generate and store time-limited codes, enforce request cooldowns, and consume codes upon successful validation.

### Authentication Implementation

1. Clients send the raw JWT in the `AUTH` header without a `Bearer ` prefix. The header key is defined in `ConstantKeys.AUTH_HEADER_KEY`.
2. `SdAuthorizationMiddleware` reads the header and calls `IIdentityProvider.SetAuthorize(token)`. `ITokenService.ValidateToken` validates the token and supplies the claims.
3. `SdAuthorizationMiddlewareWithRefreshToken` renews tokens within `TokenRefreshThresholdMinutes` of expiration and returns them in the response `AUTH` header. Values of zero or less disable refresh. Claims and account restrictions are reconstructed from the validated token.
4. Authorization filters run in order: `[Anonymous]` (0), `[Authorize]` (1), `[HasRole]` (3), and `[HasAccessRight]` (4). `[Authorize]` returns HTTP 403 for tokens carrying `must_change_pw=true`.

JWT claim types are defined in `Sardanapal.Identity.Share.Static.SdClaimTypes`.

| Claim | Purpose |
|---|---|
| `id` | User identifier |
| `sd_roles` | Role identifiers as strings |
| `AccessRight` | Access-right claim identifier |
| `sd_controller_action` | Controller identifier and action byte in the format `{ControllerId-Guid}:{ActionType-byte}` |
| `must_change_pw` | Forces a password change when set to `true` |

`SdClaimType` distinguishes `AccessRight = 1` from `ControllerAction = 2`. `ClaimActionTypes` defines the action types Get, Add, Update, and Delete. `TokenService.GenerateToken` and `ValidateTokenRoles` accept a non-generic `IClaim[]`. `TokenService.MapTokenClaims` and `HasClaims` use `ClaimType` to distinguish `IClaim<byte>` and `IControllerActionClaim<byte>` payloads. The refresh middleware reconstructs claims using its local `RefreshClaim : IControllerActionClaim<byte>` implementation.

## Security Invariants

Preserve the following security behavior when modifying the framework.

- **Password hashing** — Use salted PBKDF2-HMAC-SHA256 with 100,000 iterations via `Utilities.HashPassword` and `VerifyPassword`, with `CryptographicOperations.FixedTimeEquals` for verification. `EncryptToMd5` is obsolete.
- **Account enumeration protection** — `Login` and `ChangePassword` verify against `DummyPasswordHash` when the user does not exist and return a generic `WrongPassword` message.
- **OTP validation** — Reject codes with `ExpireTime <= UtcNow`. Delete a code after successful validation to prevent replay. Enforce a request cooldown per user and role when adding a code.
- **Admin seeding** — `IdentitySeeds.AddAdminUser` reads `SDConfigs.SeedAdminUsername` and `SDConfigs.SeedAdminPassword`, generates a strong random password when unset (logged as a warning), and sets `MustChangePassword = true`.
- **Rate limiting** — `ILoginAttemptTracker` protects login and all OTP flows. The default in-memory implementation uses `MaxLoginAttempts = 5` and `LockoutMinutes = 15`. Register it with `services.AddSardanapalAccountLockout()`.
- **Token refresh** — Use the validated token's `Data`, refresh only near expiration, and preserve the `must_change_pw` claim.

## Localization

User-facing messages belong in `Sardanapal.Identity.Localization`.

- Add each message key to both `Identity.Messages.resx` and `Identity.Messages.fa-IR.resx`.
- Regenerate `Identity.Messages.Designer.cs` using `PublicResXFileCodeGenerator` and preserve the public accessibility of `Identity_Messages`.
- Reference localized messages through `Identity_Messages.<Key>`. Use `string.Format` for parameterized messages.

## Packages and Releases

- The Identity package version is `0.9.9`, defined in `Build.json`.
- The framework targets .NET 8. The SardanapalCore dependency version is `1.0.0`, defined as `CoreVersion` in `Directory.Build.props`. External package versions are managed centrally in `Directory.Packages.props`.
- Packages are distributed through GitHub Packages at `https://nuget.pkg.github.com/harpm/index.json`.
- `SDBuild.go` (Go 1.21) reads the version and ordered project list from `Build.json`. It prepends `Src\` to each project name, cleans and restores the project, builds versioned release and debug packages, and publishes both versions to the NuGet feed.
- Debug package versions use the `-debug` suffix. When the Identity version has this suffix, `Directory.Build.props` appends `-debug` to `CoreVersion` so the corresponding SardanapalCore debug packages are used.
- The CI workflow at `.github/workflows/dotnet.yml` runs on pushes to `master` and requires .NET 8, Go 1.21, and the `GITHUBTOKEN` secret.

## Build and Test Validation

After modifying the framework, build the solution and run the affected test projects, or run the entire solution's tests. Before creating an authorized commit, ensure the build and applicable tests pass. Resolve any failures before committing.

Run the following commands from the repository root in PowerShell. Access to the configured GitHub Packages NuGet source is required to restore the SardanapalCore dependencies.

```powershell
# Build the solution
dotnet build "Sardanapal Identity.sln"

# Build an individual project
dotnet build Src\Sardanapal.Identity.Services

# Run all solution tests
dotnet test "Sardanapal Identity.sln"

# Run an affected test project, for example
dotnet test Tests\Sardanapal.Identity.Services.Tests
```

The solution compiler provides the build and type validation.

## Working Rules

1. Before modifying this solution, read the SardanapalCore solution's `AGENTS.md` and `README.md` to understand the underlying architecture and abstractions.
2. Never create a commit without explicit permission.
3. If a commit message has not been provided, read the last four commit messages and write a message that follows their style.
4. Never reinvent the wheel. Before implementing any functionality, check whether the required logic already exists and reuse it where appropriate.
5. All services implemented in this solution or in solutions consuming the SardanapalIdentity NuGet packages must return `IResponse` or `IResponse<T>` from their exposed public methods, except in exceptional cases.
6. When working on a solution that consumes the SardanapalIdentity NuGet packages, check the SardanapalIdentity `README.md` for existing built-in tools and features. If the required functionality is not available, you may implement it from scratch in the consuming solution.
7. When working on a bug or feature in SardanapalIdentity, record any unrelated issue or bug you discover in `issues.csv`. Use the following columns, with an incrementing numeric `ID`:

   ```csv
   ID,Title,Description,Location
   ```

8. When working on a solution that consumes the SardanapalIdentity NuGet packages, record any required tool or feature that is missing from the framework in `requests.csv`. Use the following columns, with an incrementing numeric `ID`:

   ```csv
   ID,Title,Description
   ```

9. When creating a new Git branch, use the following naming format, with the Git username rather than the Git email address and either `feature` or `hotfix` according to the work being performed:

   ```text
   <git-username>/<feature-or-hotfix>/<title>
   ```
