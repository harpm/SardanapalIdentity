# Sardanapal Identity

## Overview

Sardanapal Identity is a reusable .NET 8 framework for authentication, authorization, user and role management, access rights, and one-time passwords (OTP). It builds on Sardanapal Core's domain models, repositories, service contracts, response protocol, and Entity Framework infrastructure. Consuming applications define their own identity entities, persistence, view models, and endpoints while reusing the framework's services and middleware.

```mermaid
flowchart LR
    A[Client] --> B[Account service]
    B --> C[User manager]
    B --> D[OTP service]
    C --> E[User repository]
    D --> F[OTP repository]
    D --> G[Email or SMS]
    C --> H[Token service]
    H --> A
    A -->|AUTH header| I[Authentication middleware]
    I --> J[Identity provider]
    J --> K[Authorization filters]
    K --> L[Application endpoint]
```

Business services use `IResponse` and `IResponse<T>` from `Sardanapal.ViewModel.Response`. Check `IsSuccess` or `StatusCode` before consuming `Data`. `UserMessage` carries user-facing messages and `DeveloperMessages` carries diagnostic information. Consult the SardanapalCore README for the underlying service, persistence, grid and response abstractions.

## Installation

The release configuration specifies version `1.5.0`, targeting .NET 8 and Sardanapal Core `1.5.0`. Configure access to the GitHub Packages feed at `https://nuget.pkg.github.com/harpm/index.json`. Contact `arsalan.hadidi1379@gmail.com` for package access.

```bash
dotnet add package Sardanapal.Identity.Services --version 1.5.0
dotnet add package Sardanapal.Identity.Repository --version 1.5.0
dotnet add package Sardanapal.Identity.Authorization --version 1.5.0
```

For OTP storage and delivery, also install `Sardanapal.Identity.OTP.Service`. Packages also have a `-debug` version suffix. Keep related Core and Identity versions and variants compatible.

| Package (prefix `Sardanapal.Identity.`) | Responsibility |
| --- | --- |
| `Localization` | Localized messages and exceptions |
| `Share` | Configuration, password utilities and claim constants |
| `ViewModel` | Account and OTP models, validation extensions |
| `Contract` | Identity entities, repositories and service interfaces |
| `Domain` | Domain models, unit of work and seeding |
| `Repository` | EF and memory repository bases |
| `OTP` | OTP entity base |
| `OTP.Service` | OTP generation, storage and delivery |
| `Services` | Token, user, role, lockout and account services |
| `Authorization.Data` | Current request identity provider |
| `Authorization` | Authentication middleware and authorization filters |

## Usage and implementation reference

The examples progress from basic tools to composed application flows. They use `long` user IDs and `byte` role and claim IDs. Types beginning with `App` are application implementations. Examples assume the relevant namespaces, typed loggers, AutoMapper and Core infrastructure are available.

### 1. Localization and `StringResourceHelper`

**Packages** `Localization`, `Share` · **Namespaces** `Sardanapal.Identity.Localization`, `Sardanapal.Identity.Share.Static`

`Identity_Messages` and `Identity_Exception` provide localized English and Persian resources. Use `StringResourceHelper.CreateNullReferenceEmailOrPhoneNumber(emailVar, phoneVar)` to format the missing-recipient exception message.

```csharp
string message = Identity_Messages.WrongPassword;
string cooldown = string.Format(Identity_Messages.OtpCooldown, 5);
```

### 2. Password utilities (`Utilities`)

**Package** `Share` · **Namespace** `Sardanapal.Identity.Share.Static`

| Method | Behavior |
| --- | --- |
| `HashPassword(password)` | Salted PBKDF2-HMAC-SHA256 with 100,000 iterations. |
| `VerifyPassword(password, storedHash)` | Validates using fixed-time comparison. |
| `GenerateRandomPassword(length = 16)` | Generates alphanumeric passwords with upper-case, lower-case and numeric characters. |
| `EncryptToMd5(input)` | Obsolete legacy MD5 helper. Use the password hashing API for credentials. |

```csharp
string password = Utilities.GenerateRandomPassword();
string storedHash = Utilities.HashPassword(password);
bool valid = Utilities.VerifyPassword(password, storedHash);
```

Store the entire `iterations.base64Salt.base64Hash` value in `HashedPassword`.

### 3. Account and OTP view models

**Package** `ViewModel` · **Namespaces** `Sardanapal.Identity.ViewModel.Models.Account`, `Sardanapal.Identity.ViewModel.Otp`

| Model | Purpose |
| --- | --- |
| `UserSearchVM` | Search by username, email or phone. |
| `UserVM<TKey>` | Basic projection with ID and username. |
| `NewUserVM` / `RegisterVM<TRoleKey>` | Username, password and role IDs. |
| `UserEditableVM` | Editable user data including role and claim IDs. |
| `LoginVM` / `LoginDto` | Credentials and returned token. |
| `ChangePasswordVM` | Username, old and new password. |
| `ChangePasswordVM<TKey>` | User ID and new password for an authorized reset. |
| `ResetPasswordRequestVM` / `ResetPasswordVM<TKey>` | Recipient lookup and OTP reset confirmation. |
| `OtpRequestVM` | Email or phone number and requested role. |
| `OTPResponseVM<TUserKey>` | User ID, role ID and submitted code. |
| `OtpVM<TUserKey>` | Code, user ID, expiration, role ID and recipient. |
| `NewOtpVM<TUserKey>` / `OtpEditableVM<TUserKey>` | OTP creation/edit data. |
| `OtpListItemVM<TKey>` / `OtpSearchVM` | OTP listing and search models. |
| `CacheOtpVM`, `CacheNewOtpVM`, `CacheOtpEditableVM`, `CacheOtpListItemVM` | Cache-compatible variants parameterized by user and OTP key. |

Extend the records for application-specific fields and provide AutoMapper profiles. Keep credential hashes and one-time codes out of public user projections.

### 4. FluentValidation extensions (`ValidationExtensions`)

**Package** `ViewModel` · **Namespace** `Sardanapal.Identity.ViewModel.Extensions`

| Extension | Current rule |
| --- | --- |
| `Username()` | 4–20 ASCII letters, numbers, dots or underscores, with no punctuation at either end or consecutive dot/underscore characters. |
| `Password()` | At least four alphanumeric characters including a letter. |
| `PasswordPlusCapitalLetter()` | At least eight alphanumeric characters including upper-case, lower-case and numeric characters. |
| `PhoneNumber()` on `long` | Greater than 9,000,000,000. |
| `PhoneNumber()` on `string` | Nine digits with an optional Iranian mobile prefix matching the built-in pattern. |

```csharp
public class RegistrationValidator : AbstractValidator<RegisterVM<byte>>
{
    public RegistrationValidator()
    {
        RuleFor(x => x.Username).NotEmpty().Username();
        RuleFor(x => x.Password).NotEmpty().PasswordPlusCapitalLetter();
        RuleFor(x => x.Roles).NotNull();
    }
}
```

Register and invoke validators at the application boundary and compose application-specific credential policies.

### 5. Roles, claims and protocol constants

**Packages** `Share`, `Contract` · **Namespaces** `Sardanapal.Identity.Share.Types`, `Sardanapal.Identity.Share.Static`, `Sardanapal.Identity.Contract.IModel`

Define stable role IDs in your application.

```csharp
public enum AppRoleId : byte
{
    Administrator = 1,
    Operator = 2
}
```

`SdClaimType` distinguishes `AccessRight = 1` from `ControllerAction = 2`. `ClaimActionTypes` defines `Get = 0`, `Add = 1`, `Update = 2`, `Delete = 3`.

| `SdClaimTypes` member | JWT claim | Value |
| --- | --- | --- |
| `NameIdentifier` | `id` | User ID as a string |
| `Roles` | `sd_roles` | One byte role ID per claim |
| `AccessRights` | `AccessRight` | Byte access-right ID |
| `ControllerAction` | `sd_controller_action` | `controller-guid:action-byte` |
| `MustChangePassword` | `must_change_pw` | `true` when required |

`ConstantKeys.AUTH_HEADER_KEY` defines the HTTP request/response header `AUTH`. `IClaim` defines `ClaimType`, `IClaim<TKey>` adds an ID, and `IControllerActionClaim<TKey>` adds `ControllerId` and `ActionType`. Use byte IDs for compatibility with the token and user manager implementations.

### 6. Identity configuration (`SDConfigs`)

**Package** `Share` · **Namespaces** `Sardanapal.Identity.Share`, `Sardanapal.Identity.Share.Static`

Configure database and optional Redis connection strings, JWT validation parameters, expiration in minutes, OTP length, optional bootstrap admin credentials and token refresh threshold.

```csharp
TokenValidationParameters tokenParameters = new()
{
    ValidateIssuerSigningKey = true,
    IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(signingSecret)),
    ValidateIssuer = true,
    ValidIssuer = issuer,
    ValidateAudience = true,
    ValidAudience = audience,
    ValidateLifetime = true,
    ClockSkew = TimeSpan.Zero
};
services.ConfigureIdentityOptions(connectionString, redisConnectionString,
    tokenParameters, tokenExpireTime: 60, otpCodeLen: 6);
services.Configure<SDConfigs>(options =>
{
    options.MaxLoginAttempts = 5;
    options.LockoutMinutes = 15;
    options.TokenRefreshThresholdMinutes = 10;
});
```

Supply the signing secret, issuer, audience and connection strings through application configuration. HMAC-SHA256 requires a signing key of at least 256 bits. Configure the EF provider, Redis connection and OTP helper separately because the extension stores options only.

### 7. Identity domain models

**Packages** `Contract`, `Domain` · **Namespaces** `Sardanapal.Identity.Contract.IModel`, `Sardanapal.Identity.Domain.Model`

| Contract / base | Purpose |
| --- | --- |
| `IUser<TUserKey>` / `UserBase<TUserKey>` | Audited, logically deletable user with names, username, hash, contacts, verification flags and first-password-change flag. |
| `IRoleBase<TKey>` / `RoleBase<TKey>` | Identified role with title. |
| `IRole<TKey,TUserKey,TUR>` | Role contract with typed user-role navigation, required by the EF role manager. |
| `IUserRole<TUserKey,TRoleKey>` / `UserRoleBase<TUserKey,TRoleKey>` | Long-keyed association between users and roles. |
| `IUserClaim<TUserKey,TClaimKey>` / `UserClaimBase<TUserKey,TClaimKey>` | Long-keyed association between users and claims. |
| `IClaim<TKey>` / `ClaimBase<TKey>` | Identified, typed claim. |
| `IControllerActionClaim<TKey>` / `ControllerActionClaimBase<TKey>` | Claim with controller GUID and action byte. |

The convenience classes `SardanapalUser`, `SardanapalRole`, `SardanapalClaim`, `SardanapalUserRole` and `SardanapalUserClaim` provide navigation properties. Alternatively, derive from the independent bases as shown below, with the strongly typed role navigation expected by `EFRoleManagerBase`.

```csharp
public class AppUser : UserBase<long> { }
public class AppUserRole : UserRoleBase<long, byte> { }
public class AppUserClaim : UserClaimBase<long, byte> { }

public class AppRole : RoleBase<byte>, IRole<byte, long, AppUserRole>
{
    public ICollection<AppUserRole> UserRoles { get; set; } = new List<AppUserRole>();
}

public class AppClaim : ClaimBase<byte>
{
    public override byte ClaimType => (byte)SdClaimType.AccessRight;
}
```

For controller-action claims, derive a concrete type from `ControllerActionClaimBase<byte>` and set `ControllerId` and `ActionType`. Configure EF inheritance if both claim categories coexist in a common entity hierarchy.

### 8. `SdIdentityUnitOfWorkBase`

**Package** `Domain` · **Namespace** `Sardanapal.Identity.Domain.Data`

Extends Core's `SardanapalUnitOfWork` and implements `ISdIdentityUnitOfWork`, exposing `Users`, `Roles`, `Claims`, `UserRoles` and `UserClaims`. For auditing, it reads the authorized `id` claim from `IIdentityProvider` and invokes your `CreateUserKey` override. It inherits the Core audit and logical-delete behavior.

```csharp
public class AppDbContext : SdIdentityUnitOfWorkBase<long, byte, byte,
    AppUser, AppRole, AppClaim, AppUserRole, AppUserClaim>
{
    public AppDbContext(DbContextOptions<AppDbContext> options, IIdentityProvider identity)
        : base(options, identity) { }

    protected override long CreateUserKey(string rawUserKey) => long.Parse(rawUserKey);
}
```

Define EF mappings, including foreign keys, role navigation, unique usernames and unique association pairs. Core discovers domain models in the context assembly through `GetDomainModels` and applies `FluentModelConfig<T>` through `ApplyFluentConfigs`. Override discovery when models live in a different assembly. Register the concrete context with your chosen EF provider and `EFDatabaseManager<AppDbContext>` according to the Core guide.

### 9. Identity repositories

**Packages** `Repository`, `Contract` · **Namespaces** `Sardanapal.Identity.Repository`, `Sardanapal.Identity.Contract.IRepository`

| Base | Contract and role |
| --- | --- |
| `EFUserRepositoryBase<TContext,TUserKey,TRoleKey,TUser,TUR,TUC,TClaim>` | Implements `IEFUserRepository`, extends EF CRUD with role links and claim links. |
| `UserRepositoryBase<TUserKey,TRoleKey,TUser,TUR,TUC,TClaim>` | Implements `IUserRepository` using Core memory storage and dictionaries for roles and claims. |
| `RoleRepositoryBase<TContext,TKey,TModel>` | EF role CRUD base. Implement `IEFRoleRepository<TKey,TModel>` on the concrete class for the role manager. |
| `ClaimRepositoryBase<TContext,TKey,TModel>` | EF claim CRUD base. |

```csharp
public class AppUserRepository : EFUserRepositoryBase<AppDbContext, long, byte,
    AppUser, AppUserRole, AppUserClaim, AppClaim>
{
    public AppUserRepository(AppDbContext context) : base(context) { }
}
public class AppRoleRepository : RoleRepositoryBase<AppDbContext, byte, AppRole>,
    IEFRoleRepository<byte, AppRole>
{
    public AppRoleRepository(AppDbContext context) : base(context) { }
}
public class AppClaimRepository : ClaimRepositoryBase<AppDbContext, byte, AppClaim>
{
    public AppClaimRepository(AppDbContext context) : base(context) { }
}
```

User repositories expose `FetchAllUserRoles`, `AddUserRole`, `DeleteUserRolesAsync`, `FetchAllUserClaims`, `FetchUserClaims`, `AddUserClaim` and `DeleteUserClaimsAsync` with applicable asynchronous variants. EF queries return `IQueryable`; memory queries return `IEnumerable`. User claim retrieval joins assignments with claim definitions. EF writes require saving through the unit of work. Memory repositories also expose `AddClaim` and `AddClaimAsync` to populate claim definitions.

Register EF repositories as scoped. Memory repositories should retain their storage for the intended application lifetime. Configure key generation for models that require it.

### 10. Identity seeding (`IdentitySeeds`)

**Package** `Domain` · **Namespace** `Sardanapal.Identity.Domain`

Use these extensions on the application service provider after database creation or migrations. Register the concrete context as `DbContext` as well so the extensions can resolve it.

```csharp
services.AddScoped<DbContext>(sp => sp.GetRequiredService<AppDbContext>());
```

```csharp
app.Services.AddRoles<AppRoleId, AppRole, byte>();
await app.Services.AddAdminUser<AppRoleId, AppUser, AppUserRole, long, byte>();
```

`AddRoles` creates missing roles using enum values as IDs and names as titles. `AddAdminUser` creates the configured username if absent, assigns all roles in the enum, hashes its password and sets `MustChangePassword = true`. The default username is `admin`. If a password is not supplied through `SDConfigs`, a random bootstrap password is generated and logged once when the account is created. Restrict access to those logs and supply bootstrap credentials securely.

### 11. `ITokenService` and `TokenService`

**Packages** `Contract`, `Services` · **Namespaces** `Sardanapal.Identity.Contract.IService`, `Sardanapal.Identity.Services.Services`

Issues HMAC-SHA256 JWTs using `SDConfigs.TokenParameters`, applies the configured expiration and validates tokens against the configured parameters.

| Method | Result |
| --- | --- |
| `GenerateToken(uid, roleIds, claims, mustChangePassword = false)` | `IResponse<string>` containing the JWT |
| `ValidateToken(token, out ClaimsPrincipal claims)` | `IResponse<bool>` and validated principal |
| `ValidateTokenRoles(token, roleIds, claims)` | `IResponse<bool>` with success when at least one requested role matches and at least one requested claim matches, if claims were supplied |

```csharp
IClaim[] claims = { new AppClaim { Id = 7 } };
IResponse<string> issued = tokenService.GenerateToken("42", new byte[] { 1 }, claims);
if (issued.IsSuccess)
{
    IResponse<bool> validated = tokenService.ValidateToken(issued.Data, out var principal);
}
```

Register with `AddAuthServices<TTokenService>()` (section 18). The token service requires `IOptions<SDConfigs>` and `ILogger`; a derived class can accept `ILogger<AppTokenService>` from DI.

### 12. `ILoginAttemptTracker` and `LoginAttemptTracker`

**Package** `Services` · **Namespace** `Sardanapal.Identity.Services.Services.AccountService`

Register the default singleton tracker with `AddSardanapalAccountLockout()` from `Sardanapal.Identity.Services`. It tracks failures in memory by identifier, supports checking remaining attempts and remaining lockout time, and clears state on success or explicit reset.

```csharp
services.AddSardanapalAccountLockout();
```

```csharp
if (!tracker.IsLockedOut(identifier))
{
    tracker.RecordFailure(identifier);
}
int attempts = tracker.GetRemainingAttempts(identifier);
```

Password login uses the submitted identifier. OTP confirmation methods use `otp:{userId}:{roleId}`. Pass the tracker into the account service constructor. For shared lockouts across multiple application instances, implement `ILoginAttemptTracker` with shared persistence.

### 13. `IRoleManager` and `EFRoleManagerBase`

**Packages** `Contract`, `Services` · **Namespace** `Sardanapal.Identity.Services.Services.RoleManager`

Resolves role entities and checks user membership through the role repository and `IRole.UserRoles`. `GetRole` / `GetRoleAsync` return a role, and `HasRole` / `HasRoleAsync` return a boolean.

```csharp
public class AppRoleManager : EFRoleManagerBase<AppRoleRepository, long, byte,
    AppRole, AppUserRole>
{
    public AppRoleManager(AppRoleRepository repository, ILogger<AppRoleManager> logger)
        : base(repository, logger) { }
}
```

```csharp
bool isAdministrator = await roleManager.HasRoleAsync((byte)AppRoleId.Administrator, userId);
```

Register the manager as scoped. With memory persistence, implement `IRoleManager` against your storage.

### 14. `IUserManager`, `EFUserManager` and `UserManager`

**Packages** `Contract`, `Services` · **Namespace** `Sardanapal.Identity.Services.Services.UserManager`

User managers extend Core panel services, adding identity-specific operations. `EFUserManager` uses EF repositories and a database manager, while `UserManager` uses memory repositories.

| Operation | Behavior |
| --- | --- |
| `GetUser(string)` / `GetUser(TUserKey)` | Retrieve by username, email, phone string or ID. |
| `RegisterUser(model)` | Check duplicate username, hash password, create user and assign roles. EF registration uses a transaction. |
| `Login(id)` | Load user, roles and assigned claims, issue JWT including first-password-change flag. |
| `RefreshToken(id)` | Reload roles and claims and issue a new JWT. |
| `VerifyUser(recipient)` | Mark matching email or phone verified. |
| `Edit(id, model)` | Map editable fields and synchronize role and claim assignments. |
| `ChangePassword(id, newPassword)` | Hash the new password and clear `MustChangePassword`. |
| `DeleteUser(id)` | Delete through the repository. |

Inherited panel methods provide listing, searching, details and editable projections. The default search supports username, email and phone fragments. User creation populates username and hashed password by default. Override `CreateNewUser` to map your own registration fields such as name and contact details.

```csharp
public class AppUserManager : EFUserManager<EFDatabaseManager<AppDbContext>,
    AppUserRepository, long, AppUser, UserSearchVM, UserVM<long>,
    RegisterVM<byte>, UserEditableVM, AppUserRole, AppUserClaim, AppClaim>
{
    public AppUserManager(EFDatabaseManager<AppDbContext> database, AppUserRepository repository,
        IMapper mapper, ILogger<AppUserManager> logger, ITokenService tokenService)
        : base(database, repository, mapper, logger, tokenService) { }
}
```

Configure AutoMapper for user projections and editable models. Protect the hash and verification fields from editable requests, initialize the roles list, and restrict role and claim assignment to authorized operations. The service treats a null `Claims` list as empty during editing.

`Login(id)`, `RefreshToken(id)`, `ChangePassword(id, ...)` and `VerifyUser(recipient)` are trusted internal operations. The application or account layer must establish authorization before invoking them. The current explicit `RefreshToken(id)` implementation omits the first-password-change flag, so ensure the application's password-change requirement has been satisfied before using it.

### 15. `IOtpHelper`, `OtpHelper` and `OTPModel`

**Packages** `OTP`, `OTP.Service` · **Namespaces** `Sardanapal.Identity.OTP.Domain`, `Sardanapal.Identity.OTP.Services`

`OtpHelper(int otpLength)` generates numeric strings with leading zeroes preserved. Lengths are limited to 4–10 digits. The current implementation uses `Random.Shared`; applications requiring cryptographic OTP generation can implement `IOtpHelper` with a cryptographically secure generator and register that implementation instead.

```csharp
services.AddScoped<IOtpHelper>(sp =>
    new OtpHelper(sp.GetRequiredService<IOptions<SDConfigs>>().Value.OTPLength ?? 6));
```

`OTPModel<TUserKey,TKey>` implements `IOTPModel<TUserKey,TKey>` and contains `Code`, `UserId`, `RoleId`, and `ExpireTime`. Add recipient storage if registration verification needs it, since the base entity does not include that property.

```csharp
public class AppOtp : OTPModel<long, Guid>
{
    public string Recipient { get; set; } = string.Empty;
}
```

### 16. OTP repositories and storage/delivery services

**Packages** `Repository`, `OTP.Service`, `Contract` · **Namespaces** `Sardanapal.Identity.Repository`, `Sardanapal.Identity.OTP.Services`

| Implementation | Storage | Contract |
| --- | --- | --- |
| `EFOTPRepositoryBase<TContext,TKey,TModel>` | EF entities | `IEFOTPRepository<TKey,TModel>` |
| `OTPRepositoryBase<TKey,TModel>` | Core memory repository | `IOTPRepository<TKey,TModel>` |
| `EFOtpService<TDatabase,TRepository,TUserKey,TKey,TModel,TListItem,TVM,TNew,TEditable>` | EF repository | `IOtpService<TUserKey,TKey,TVM,TNew,TEditable>` |
| `OtpService<TRepository,TUserKey,TKey,TModel,TListItem,TVM,TNew,TEditable>` | Memory repository | `IOtpService<TUserKey,TKey,TVM,TNew,TEditable>` |
| `OtpCacheService<TUserKey,TKey,TCacheModel,TNew,TEditable>` | Redis hash | `IOtpCacheService<TUserKey,TKey,TCacheModel,TNew,TEditable>` |

For EF or memory, implement the concrete repository and add OTP entity mappings to your context when using EF. The services require an `IMapper`, `IRequestService`, `IEmailService`, `ISmsService`, `IOtpHelper` and logger from Core or the application. EF additionally requires a database manager.

```csharp
public class AppOtpRepository : EFOTPRepositoryBase<AppDbContext, Guid, AppOtp>
{
    public AppOtpRepository(AppDbContext context) : base(context) { }
}
public class AppOtpService : EFOtpService<EFDatabaseManager<AppDbContext>,
    AppOtpRepository, long, Guid, AppOtp, OtpListItemVM<Guid>,
    OtpVM<long>, NewOtpVM<long>, OtpEditableVM<long>>
{
    public AppOtpService(EFDatabaseManager<AppDbContext> database, AppOtpRepository repository,
        IMapper mapper, IRequestService request, IEmailService email, ISmsService sms,
        IOtpHelper helper, ILogger<AppOtpService> logger)
        : base(database, repository, mapper, request, email, sms, helper, logger)
    {
        expireTime = 5;
    }
}
```

Register mappings from `NewOtpVM<long>` to `AppOtp` (including `Recipient`), from the entity to `OtpVM<long>` and `OtpListItemVM<Guid>`, and any editable mappings used by CRUD. Use the appropriate identifier generation strategy for the chosen repository.

```csharp
services.AddScoped<AppOtpRepository>();
services.AddScoped<IOtpService<long, Guid, OtpVM<long>, NewOtpVM<long>, OtpEditableVM<long>>,
    AppOtpService>();
```

Calling `Add` generates a code and UTC expiry using `expireTime` in minutes. It rejects duplicate records for the same user and role, stores the code, and sends it through SMS if the recipient parses as a number, otherwise through email. Override `CreateSMSOtpMessage` and `CreateEmailOtpMessage` for delivery templates. `ValidateCode` matches user, role and code, rejects expired values, and deletes the successful match before returning the OTP projection.

```csharp
IResponse<Guid> created = await otpService.Add(new NewOtpVM<long>
{
    UserId = userId,
    RoleId = 2,
    Username = username,
    Recipient = emailAddress
});
```

EF and memory services currently check for any stored record for the user and role before issuing a code. Arrange periodic removal of expired records so they do not prevent new requests. The OTP repositories provide bulk `RemoveRange` methods, with EF changes saved through the unit of work.

The Redis cache variant requires an `IConnectionMultiplexer`, a cache-compatible OTP model implementing both `ICacheModel<TKey>` and `IOTPModel<TUserKey,TKey>`, adapter mappings, email/SMS services and an OTP helper. Supply each cache record's ID, configure a positive expiry, and use Redis with support for `HEXPIRE` (hash-field expiry). Its current `ValidateOtpRegister` and `ValidateOtpLogin` return a boolean match; they do not consume the code or explicitly check the expiry field. Implement consumption and expiry checks if using this variant for one-time authentication. It provides a separate interface from `IOtpService` and needs an adapter or custom account integration.

### 17. `IAccountService` and `AccountServiceBase`

**Packages** `Contract`, `Services` · **Namespace** `Sardanapal.Identity.Services.Services.AccountService`

Combines user management and password verification. Derive a concrete class using your chosen user manager and role manager types, forwarding the logger and tracker to its base constructor.

```csharp
public class AppAccountService : AccountServiceBase<AppUserManager, AppRoleManager,
    long, AppUser, AppRole, AppUserRole, UserSearchVM, UserVM<long>,
    RegisterVM<byte>, UserEditableVM>
{
    public AppAccountService(AppUserManager users, AppRoleManager roles,
        ILogger<AppAccountService> logger, ILoginAttemptTracker tracker)
        : base(users, roles, logger, tracker) { }
}
```

| Method | Behavior |
| --- | --- |
| `Register` | Delegates user and role creation to the user manager. |
| `Login(LoginVM)` | Checks lockout, looks up the user, verifies the password and issues a token via the manager. |
| `ChangePassword(ChangePasswordVM)` | Verifies the old password and rejects an unchanged password before updating. |
| `ChangePassword(ChangePasswordVM<TKey>)` | Internal password-change operation by user ID, requiring caller authorization. |
| `RefreshToken` | Delegates explicit token renewal to the user manager. |
| `Edit`, `GetEditable`, `Delete` | Delegates identity management operations. |

```csharp
IResponse<LoginDto> response = await accountService.Login(new LoginVM
{
    Username = username,
    Password = password
});
if (response.IsSuccess)
{
    string jwt = response.Data.Token;
}
```

For missing users or incorrect credentials, login verifies against a dummy password hash as appropriate and returns a generic wrong-password message. Pass the lockout tracker to enable failure tracking. Account endpoints should validate input and determine which roles may be assigned during registration.

### 18. `IIdentityProvider`, authentication and middleware registration

**Packages** `Authorization.Data`, `Authorization`, `Services` · **Namespaces** `Sardanapal.Identity.Authorization.Data`, `Sardanapal.Identity.Authorization`, `Sardanapal.Identity.Contract.IService`

`IdentityProvider` holds request-specific identity state. Its `SetAuthorize(token)` validates the JWT and, on success, stores the principal, token, user ID and authorization state. It exposes `UserId`, `Claims`, `Token`, `IsAuthorized` and `IsAnonymous`. Register it with scoped lifetime.

`AddAuthServices<TTokenService>()` registers an HTTP context accessor and scoped token service. Register `IIdentityProvider` explicitly.

```csharp
public class AppTokenService : TokenService
{
    public AppTokenService(IOptions<SDConfigs> options, ILogger<AppTokenService> logger)
        : base(options, logger) { }
}
```

```csharp
services.AddAuthServices<AppTokenService>();
services.AddScoped<IIdentityProvider, IdentityProvider>();
```

```csharp
app.UseRouting();
app.UseSardanapalAuthentication();
app.UseSardanapalFirstPasswordChange();
app.MapControllers();
```

`SdAuthorizationMiddleware` reads `AUTH` case-insensitively and calls the scoped provider before invoking the next middleware. Authenticated requests can then use the principal in services and filters. It stores identity in `IIdentityProvider` independently of ASP.NET Core's `HttpContext.User`.

```csharp
if (identityProvider.IsAuthorized)
{
    long currentUserId = long.Parse(identityProvider.UserId);
}
```

The client sends `AUTH: <raw-jwt>` on subsequent requests, without a scheme prefix. Ensure any browser CORS policy allows this request header and exposes it on responses if automatic refresh is enabled.

### 19. Authorization filters

**Package** `Authorization` · **Namespace** `Sardanapal.Identity.Authorization.Filters`

| Attribute | Order | Behavior |
| --- | ---: | --- |
| `[Anonymous]` | 0 | Marks a specific action anonymous, allowing the other identity filters to bypass ordinary access checks. |
| `[Authorize]` | 1 | Requires an authorized or anonymous request; rejects unauthenticated protected requests with 401 and first-password-change restrictions with 403. |
| `[HasRole(...)]` | 3 | Requires at least one specified byte role ID, otherwise 401. |
| `[HasAccessRight(...)]` | 4 | Requires at least one specified byte access-right ID, otherwise 401. |
| `[AllowFirstPasswordChange]` | — | Exempts a class or action from the password-change restriction. |

```csharp
[Authorize]
public class AccountsController : ControllerBase
{
    [Anonymous]
    [HttpPost("login")]
    public IActionResult Login() => Ok();

    [HasRole((byte)AppRoleId.Administrator)]
    [HasAccessRight(7)]
    [HttpGet("management")]
    public IActionResult Management() => Ok();
}
```

These are Sardanapal MVC filters; use their namespace when ASP.NET Core authorization attributes are also imported. Both role and access filters must pass when combined on a protected endpoint. For controller-action claims, implement your application policy by checking the validated principal for `SdClaimTypes.ControllerAction` and the controller/action value, or use `ValidateTokenRoles` where its matching semantics fit. The library provides no dedicated controller-action filter.

### 20. Automatic token refresh and first password change

**Package** `Authorization` · **Namespace** `Sardanapal.Identity.Authorization`

Enable `SdAuthorizationMiddlewareWithRefreshToken` by passing `true` to the authentication extension.

```csharp
app.UseRouting();
app.UseSardanapalAuthentication(withRefreshToken: true);
app.UseSardanapalFirstPasswordChange();
app.MapControllers();
```

When a valid token is within `SDConfigs.TokenRefreshThresholdMinutes` of expiration, this middleware reconstructs its roles, access-right and controller-action claims, preserves `must_change_pw`, generates a new JWT and places it in the response `AUTH` header. The client should replace its stored token when the response contains a renewed token. A threshold of zero or less disables renewal. This is sliding JWT renewal using existing token claims; the middleware does not reload role changes from storage.

The first-password middleware uses endpoint metadata and the provider populated by authentication. It returns HTTP 403 with a forbidden response when `must_change_pw=true` is present, except on endpoints marked `[AllowFirstPasswordChange]`. Unmatched routes pass through. The `[Authorize]` filter also enforces this restriction.

```csharp
[Authorize]
[AllowFirstPasswordChange]
[HttpPost("change-password")]
public async Task<IActionResult> ChangePassword(ChangePasswordVM model)
{
    // Resolve the current user from IIdentityProvider and verify ownership before changing the password.
    IResponse response = await accountService.ChangePassword(model);
    return Ok(response);
}
```

Keep the exemption limited to the intended action and retain authentication. A successful password change clears the database flag. Have the user authenticate again to obtain a token without the restriction, since the existing JWT remains unchanged. If automatic renewal runs on the change-password request, disregard that renewal and obtain a fresh login token.

### 21. OTP account service (`IOtpAccountService`, `OtpAccountServiceBase`)

**Packages** `Contract`, `Services` · **Namespace** `Sardanapal.Identity.Services.Services.AccountService`

Extends `AccountServiceBase` with one-time-code workflows and expects `IOtpService<TUserKey, Guid, OtpVM<TUserKey>, NewOtpVM<TUserKey>, OtpEditableVM<TUserKey>>`. Use an EF or memory OTP service from section 16, or an implementation of that interface.

```csharp
public class AppOtpAccountService : OtpAccountServiceBase<AppUserManager,
    AppRoleManager, long, AppUser, AppRole, AppUserRole, UserSearchVM,
    UserVM<long>, RegisterVM<byte>, UserEditableVM>
{
    public AppOtpAccountService(AppUserManager users, AppRoleManager roles,
        IOtpService<long, Guid, OtpVM<long>, NewOtpVM<long>, OtpEditableVM<long>> otp,
        ILogger<AppOtpAccountService> logger, ILoginAttemptTracker tracker)
        : base(users, roles, otp, logger, tracker) { }
}
```

| Request method | Confirmation method | Outcome |
| --- | --- | --- |
| `RequestLoginOtp(OtpRequestVM)` | `LoginWithOtp(OTPResponseVM<TKey>)` | JWT in `LoginDto` |
| `RequestRegisterOtp(OtpRequestVM)` | `RegisterWithOtp(OTPResponseVM<TKey>)` | Verify an existing user's recipient |
| `RequestResetPassword(ResetPasswordRequestVM)` | `ResetPassword(ResetPasswordVM<TKey>)` | Set a new password |

Request methods look up an existing user by submitted recipient and call the OTP service. They return the user ID upon success. Confirmation matches user ID, role ID and code, checks the attempt tracker, and delegates to the user manager. Registration verification rejects an already verified contact and requires the stored OTP projection to include its recipient. Create the account through `Register` before requesting registration verification.

```csharp
IResponse<long> requested = await otpAccountService.RequestLoginOtp(new OtpRequestVM
{
    Email = emailAddress,
    Role = 2
});
```

After delivery, submit the code with the returned user ID and same role ID:

```csharp
IResponse<LoginDto> loggedIn = await otpAccountService.LoginWithOtp(
    new OTPResponseVM<long> { UserId = requested.Data, RoleId = 2, Code = enteredCode });
```

`RequestResetPassword` issues the code with the default role value (zero), so use `RoleId = 0` when confirming the built-in reset flow. An application can extend these methods to distinguish allowed OTP purposes and recipients. The request implementations currently use dynamic recipient lookup; for numeric phone inputs, override the application integration to normalize the recipient to the string accepted by `IUserManager.GetUser(string)` and stored by `NewOtpVM.Recipient`.

## Putting the components together

For an EF-backed application supporting password and OTP authentication:

1. Install the selected packages and configure options, signing credentials and the lockout tracker.
2. Define concrete user, role, claim and link models. Add the OTP entity if needed.
3. Implement and register the identity unit of work, EF provider, database manager and concrete repositories. Configure EF relationships and migrations.
4. Configure AutoMapper for user and OTP projections, including recipient data and application-specific registration fields.
5. Register the token service, scoped identity provider and role/user managers, and OTP generation, storage and delivery dependencies if using OTP.
6. Register your account service under the desired interface. The OTP account service can serve password and OTP operations.
7. Build the application, apply database migrations and optionally seed roles and an administrative account.
8. Enable routing, authentication middleware, optional first-password middleware, then map controllers. Apply Sardanapal authorization filters to protected actions.
9. Expose account operations through your controllers with validated input and application authorization for administrative actions. Return the response contracts and have clients submit and renew the `AUTH` token.

After configuring the EF provider, mapper, token service and OTP infrastructure described above, the remaining scoped service registrations are:

```csharp
services.AddScoped<AppUserRepository>();
services.AddScoped<AppRoleRepository>();
services.AddScoped<AppClaimRepository>();
services.AddScoped<EFDatabaseManager<AppDbContext>>();
services.AddScoped<AppUserManager>();
services.AddScoped<AppRoleManager>();
services.AddScoped<AppOtpAccountService>();
services.AddScoped<IAccountService<long, RegisterVM<byte>, UserEditableVM>>(
    sp => sp.GetRequiredService<AppOtpAccountService>());
services.AddScoped<IOtpAccountService<long, RegisterVM<byte>, UserEditableVM>>(
    sp => sp.GetRequiredService<AppOtpAccountService>());
```

For password-only applications, register `AppAccountService` under `IAccountService` and omit OTP repository and delivery registrations. For memory-backed applications, use the memory repository and user manager variants and provide an `IRoleManager` implementation.

## Source examples and tests

The repository contains executable examples of component setup and behavior:

- [EF user manager](Tests/Sardanapal.Identity.Services.Tests/Integration/EFUserManagerIntegrationTests.cs)
- [Memory user manager](Tests/Sardanapal.Identity.Services.Tests/Integration/UserManagerIntegrationTests.cs)
- [EF role manager](Tests/Sardanapal.Identity.Services.Tests/Integration/RoleManagerIntegrationTests.cs)
- [Account service](Tests/Sardanapal.Identity.Services.Tests/Unit/AccountServiceBaseTests.cs) and [OTP account service](Tests/Sardanapal.Identity.Services.Tests/Unit/OtpAccountServiceBaseTests.cs)
- [OTP services](Tests/Sardanapal.Identity.OTP.Service.Tests/Unit/OtpServiceTests.cs), [EF and memory parity](Tests/Sardanapal.Identity.OTP.Service.Tests/Unit/OtpServiceParityTests.cs), and [cache service](Tests/Sardanapal.Identity.OTP.Service.Tests/Unit/OtpCacheServiceTests.cs)
- [Authentication middleware](Tests/Sardanapal.Identity.Authorization.Tests/Integration/SdAuthorizationMiddlewareTests.cs), [token refresh](Tests/Sardanapal.Identity.Authorization.Tests/Integration/SdAuthorizationMiddlewareWithRefreshTokenTests.cs), and [first password change](Tests/Sardanapal.Identity.Authorization.Tests/Unit/FirstPasswordMiddlewareTests.cs)
- [Identity seeding](Tests/Sardanapal.Identity.Domain.Tests/Integration/IdentitySeedsIntegrationTests.cs)

Run the solution build and tests from the repository root:

```powershell
dotnet build "Sardanapal Identity.sln"
dotnet test "Sardanapal Identity.sln"
```
