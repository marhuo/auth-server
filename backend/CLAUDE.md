# CLAUDE.md — Backend

Backend-specific guidance for AuthServer.

## Overview

ASP.NET Core Web API on .NET 10 (C# 14), PostgreSQL via EF Core (Npgsql, snake_case naming), Serilog logging to PostgreSQL. Multi-tenant: every business entity belongs to an organization. The domain model is still evolving; there are no tests yet.

The code follows the layered structure below; deviations are listed under Documented exceptions.

## Commands

Run from `backend/`:

```bash
dotnet build AuthServer.slnx
dotnet run --project AuthServer.Web

# Add a migration (Package Manager Console)
Add-Migration <Name> -OutputDir Persistence/Migrations -Project AuthServer.Infrastructure -StartupProject AuthServer.Web
```

TypeGen generates TypeScript types for the admin UI: `TypeGen generate`.

`AuthServer.Web/readme.txt` is the developer's personal command cheat sheet. Keep it, and keep it in sync with this section.

## Architecture

| Project | Responsibility | References |
|---|---|---|
| `AuthServer.Domain` | Aggregates, repository interfaces, validation primitives | — |
| `AuthServer.Application` | Use-case services, validators, request/DTO messages | Domain |
| `AuthServer.Infrastructure` | Infrastructure code: EF Core, repositories | Application, Domain |
| `AuthServer.Web` | Controllers, middleware, composition root | all |

There is no separate shared/helpers project. General-purpose helpers that belong to no feature (e.g. date utilities) go in the `AuthServer.Domain.Common` namespace, where every layer can reach them.

The dependency direction is a rule, not just the current state. Do not add project or package references that break it (e.g. EF Core or ASP.NET in Domain). If new code seems to need one, use an interface in the inner layer or ask.

Code is organized by feature: `Domain/Clients/`, `Application/Clients/Messages/`, `Application/Clients/Services/`, etc.

Service and pipeline setup goes in a static `XxxSetup` class in `Web/Setup/` (namespace `AuthServer.Web.Setup`) with `AddXxx` for services and `UseXxx` for the pipeline, e.g. `SerilogSetup` (`AddLogging`, `UseLogViewer`), `HangfireSetup` (`AddBackgroundJobs`, `UseBackgroundJobs`), `AuthenticationSetup` (`AddAuthServerAuthentication`, `AddAuthorizationPolicies`), `ErrorResponseSetup` (`AddErrorResponses`, `UseErrorResponses`), `RateLimitSetup` (`AddRateLimits`), `TurnstileSetup` (`AddTurnstile`) and `CorsSetup` (`AddCorsPolicy`). A class that configures one library is named after it (`SerilogSetup`, `HangfireSetup`); otherwise after the concern (`AuthenticationSetup`). Add new setup code there, not inline in `Program.cs`. A `UseXxx` method is added only when it does more than call one built-in middleware; built-in calls whose order matters (`UseRouting`, `UseRateLimiter`, `UseCors`, `UseAuthentication`, ...) stay in `Program.cs` so the pipeline order is visible there.

Hangfire recurring jobs are classes in `Web/Jobs/` (namespace `AuthServer.Web.Jobs`, e.g. `SerilogCleanupJob`, `ExpiredTokenCleanupJob`, `UnusedOrganizationCleanupJob`, `UnusedUserCleanupJob`, `OrganizationDomainRecheckJob`) and are scheduled in `HangfireSetup.UseBackgroundJobs`. A job is thin like a controller: it calls an Application service. The exception is `SerilogCleanupJob`, which works directly on the log database because the log table belongs to `SerilogSetup`, not to any layer.

## Rules

### General

1. **Namespaces:** Every file has a file-scoped namespace that matches its folder path (e.g. `AuthServer.Domain.Clients`). No types in the global namespace.
2. **Async suffix:** Every method returning `Task`/`ValueTask` ends with `Async`. Exception: controller actions (ASP.NET strips the suffix, which breaks `CreatedAtAction(nameof(...))`).
3. **Guids:** Use `Guid.CreateVersion7()`. `Guid.NewGuid()` is banned (`BannedSymbols.txt`, build error). Version 7 Guids are time-ordered, so new ids are increasing, which keeps database indexes efficient.
4. **User-facing text** is bilingual: every validation message has `MessageEn` and `MessageFi`. All other strings (exception messages, logs, comments) are in English.
5. **Query in the database:** Filtering, sorting and paging run in the database via `IQueryable`. Loading a full set into memory is allowed only as a documented exception (see below) and must have a comment pointing here.
6. **Named arguments for aggregate construction:** Calls to an aggregate's static `Create(...)` factory (in services) and to its rehydration constructor (`ToDomain` in EF entities, and the `new Xxx(...)` inside `Create`) always use named arguments, one per line (`id: Id, name: Name, ...`). These methods have many parameters of the same type, and positional arguments in the wrong order would still compile.
7. **Comments describe their own layer only:** A comment says what this code does and, when needed, why. It never describes an upper layer: a service does not mention pages, controllers or what the user sees, and the domain does not mention services. Write `// Returns nothing on purpose: otherwise anyone could check which emails are registered.`, not `// The page always shows the same message.` Put notes about a single case next to the branch that handles it. Keep comments short.

### Domain

**Structure and naming**

- Aggregates are grouped into feature folders with a plural namespace: `Client` → `AuthServer.Domain.Clients`. The folder contains the aggregates, repository interfaces (`IXxxRepository`) and query classes.
- A small, closely related aggregate shares the folder of its main aggregate instead of getting its own. It still has its own repository and service. This is the developer's decision: when creating a new aggregate, ask which folder it belongs to.
- When a repository lookup needs several parameters, wrap them in a `XxxQuery` class in the Domain (e.g. `RolePagedListQuery : KeysetPagedListQuery`). Application-side counterparts are `XxxRequest`.
- The `Entity` suffix is reserved for EF entities in Infrastructure. Never use it for domain types.
- `AuthServer.Domain.Common` holds building blocks used by almost every aggregate and is imported via `GlobalUsings.cs`. Do not add `using AuthServer.Domain.Common;` inside the Domain project.

**Aggregates**

- Aggregates inherit `AggregateRoot` and implement `IOrganizationScoped` when the data is organization-specific. Data that belongs to a resource server (e.g. `Role`) is not organization-scoped.
- The logged-in user and organization are read from `CurrentUser`.
- Properties have `private set`.
- New instances are created through a static `Create(...)` factory that validates and trims input. The public full constructor is only for rehydration from persistence. When the new instance always starts in a specific state, the factory may have a more descriptive name that starts with `Create`, e.g. `User.CreateInvited` (a new user is always invited, `UserStatuses.Invited`). The rules for `Create` (named arguments, validation) apply to such factories too.
- State changes go through `SetXxx(...)` methods that: validate, return early if nothing changed, otherwise update state.
- Field-level validation rules are `public static void ValidateXxx(ErrorCollector errors, string value)` methods on the aggregate. `Create`, `SetXxx` and the Application validator all call them, so each rule exists in one place.
- Time is passed in as a parameter (`DateTimeOffset now`); services get it from `TimeProvider`. Never call `DateTimeOffset.UtcNow` in the domain.
- Deletion is physical (hard delete): the service validates (e.g. the validator rejects deleting something still in use) and calls the repository's `DeleteAsync(id)`. There is no soft delete: the auth server's data is configuration managed by its admin, not business history. Recovery is from database backups.
- A `DeleteAsync` deletes, in one transaction, the rows that must go with the aggregate and are not worth blocking the delete for (e.g. a client's tokens). All foreign keys are `Restrict`, so such rows are deleted explicitly before the aggregate.
- Validation constants (e.g. `MaxNameLength`) are `const` on the aggregate. Infrastructure reads them from there; never duplicate the value.
- Enum type names are plural: `ClientTypes`, `OrderDirections`.
- There are no domain events.

**Validation and exceptions**

- Use `ErrorCollector` to report several errors at once (`ThrowIfAny()`). Throwing a `ValidationException` directly on the first error is also fine.
- Error keys are property names (`nameof(Name)`).
- Validate in stages: if the input already has errors, throw before any check that needs the database. Never call a repository while errors are known. Example: `Name1` and `Name2` are both required and unique; if `Name1` is missing, do not query whether `Name2` is unique.
- `ValidationException` is shown to the end user through the API and UI. Its messages must never contain sensitive information.
- Situations that should never happen with a correctly working client (e.g. creating data for another organization) are not validation errors. Throw a dedicated exception such as `OrganizationMismatchException` (guard with `OrganizationMismatchException.ThrowIfMismatch(...)`), which is not exposed to the user.
- **Domain models must be serializable with `System.Text.Json`:**
  - The full rehydration constructor is marked `[JsonConstructor]` and takes every piece of persisted state as a parameter. Parameter names match property names (`name` ↔ `Name`).
  - Computed properties (e.g. `IsSuspended`) are marked `[JsonIgnore]`.
  - No persisted state outside the constructor parameters. Do not add state that can only be set through methods.
  - A new aggregate or a new property must survive a serialize → deserialize round trip unchanged.

### Application

**Structure**

- Folders and namespaces mirror the Domain feature folders (`Clients/`), including shared folders for closely related aggregates.
- `Xxx/Messages/`: everything that crosses the Application boundary — requests, DTOs and their enums. **All** public input and output types live under a `Messages` namespace, so that TypeGen can generate TypeScript types from them. Never put a request or DTO elsewhere.
- `Xxx/Services/`: logic — services (command handlers) and validators.
- `Common/Messages/`: DTOs and requests shared by all features (`KeysetPagedListDto`, `KeysetPagedListRequest`, `ErrorResponseDto`). `Common/` (outside `Messages`) is for shared services.

**Messages**

- The Application layer never returns domain objects. It always maps them to DTOs.
- Naming: returned objects are `XxxDto` (`Client` → `ClientDto`). Requests (CQRS commands and queries) end with `Request`: `XxxCreateRequest`, `XxxUpdateRequest`, `XxxPagedListRequest`.
- Use `class` with `required` + `init` properties.
- Requests and DTOs never contain `OrganizationId`. The organization always comes from the authenticated user (`CurrentUser.OrganizationId`).
- DTOs never expose domain enums. Define a `XxxDtoKinds`-style enum and map with `ToDomain()` / `ToDto()` extension members.
- Mapping domain → DTO is a static `XxxDto.ToDto(domain)` method.

**Services**

- Services (`XxxService`) orchestrate: load, validate, call domain methods, save. Business rules belong in the domain.
- Validation logic lives in validator classes (`XxxValidator`), not in services. Validators hold rules that need repository access (e.g. name uniqueness); rules that the aggregate can check on its own stay in the domain.
- Validators never depend on other validators. A validator uses repositories and the aggregates' static `ValidateXxx` methods only. When two validators need the same lookup, add a repository method for it (e.g. `IResourceServerRepository.GetAuthServerAsync`).
- The only check a service does itself is whether the loaded object exists: `?? throw new ValidationException(Errors.NotFound(...))`.
- Flow of a write operation: load → `validator.ValidateXxxAsync(...)` → domain call (`Xxx.Create(...)` or one `SetXxx(...)` per field) → repository `CreateAsync`/`UpdateAsync`. The validator first collects all input errors with the aggregate's static `ValidateXxx` methods and throws them together, then does the checks that need repositories. The domain calls therefore normally do not fail; their own validation is a safety net.
- Roles is the reference implementation of this structure: `Domain/Roles`, `Application/Roles`, `Infrastructure/Persistence/RoleRepository.cs`, `Controllers/Admin/RoleController.cs`.
- Services never depend on other services. A service may use repositories, validators and other non-service components, but not another `XxxService`. When two services need the same logic, move it to the domain or to a separate shared component that both use. Do not add service-to-service dependencies.
- Register services and validators in `Application/DependencyInjection.cs`.

### Infrastructure

**Structure**

- `Persistence/`: repository implementations of the Domain interfaces (`XxxRepository : IXxxRepository`) and the `DbContext` (`AuthDbContext`).
- `Persistence/Ef/`: everything EF Core specific — entities, base classes, serializers.
- `Persistence/Seed/`: database seeding run at startup (`CommonDatabaseSeeder` for every environment, `DevDatabaseSeeder` for development data). Seeders write EF entities directly.
- `<Feature>/`: implementations of other domain interfaces of a feature, e.g. `Users/LoggingUserEmailSender.cs` (`IUserEmailSender`) and `OAuth/SigningKeyService.cs` (`ITokenSigner`, `ISigningKeyManager`).
- `Persistence/Migrations/`: generated EF migrations. Do not edit by hand. The project is at an early stage: the developer drops the database and regenerates a single `InitialCreate` migration after model changes. Do not create migrations and do not write data-migration or backward-compatibility code for schema changes; change the model and tell the developer that the database and `InitialCreate` need to be regenerated.

**EF entities**

- Named after the domain model with an `Entity` suffix: `Client` → `ClientEntity`. Child tables follow the same pattern: `ClientRedirectUriEntity`.
- Each aggregate entity has `FromDomain`, `UpdateFrom` and `ToDomain`.
- There are no global query filters.

**Repositories**

- Repositories implement the domain interface and return domain objects, never EF entities.
- A query method belongs to the repository of the aggregate it reads, not of the aggregate it is filtered by. E.g. revoking a user's refresh tokens is in `IRefreshTokenRepository`, and whether a role has another active holder is in `IUserRepository` (`HasOtherActiveHolderAsync`).
- Prefer `GetByIdAsync` / `GetByIdsAsync` and filtering in code over a new query method that joins aggregates (e.g. a user's organizations: the user's roles → `roles.GetByIdsAsync` → `organizations.GetByIdsAsync`). Few query shapes keep the database cheap and make reads easy to cache by id.
- Methods that insert new data are named `CreateXxxAsync` / `CreateAsync`, never `Add...`/`Insert...` (e.g. `CreateAsync(Role role)`, `CreateAsync(SignInCode code)`). Updates are `UpdateAsync`, deletes `DeleteAsync(Guid id)`.
- Read queries use `AsNoTracking()`.
- Register repositories in `Infrastructure/DependencyInjection.cs`.

**Database queries**

- Never filter, join or sort on a column that has no index. When a new query needs a column that has no index, add the index (in `AuthDbContext.OnModelCreating`) in the same change.
- Organization-scoped indexes start with `OrganizationId`, because every query is filtered by organization.
- Lists are keyset paged (`ToKeysetPagedListAsync`): `WHERE key > After ORDER BY key`, no offset and no total count. The key is a unique, indexed column (organizations: `Slug`, because the name is not unique).
- Substring search (`ILIKE '%term%'`) needs a trigram GIN index: `.HasMethod("gin").HasOperators("gin_trgm_ops")`. The `pg_trgm` extension is enabled.

**Caching**

- `HybridCache` (`AddHybridCache` in `Infrastructure/DependencyInjection.cs`), in memory only for now. Caching is done inside the repositories, not in decorators.
- Cached: lookups by id and by a unique key (client id, audience, role and scope name, normalized email, an organization's domains). Not cached: paged lists, `Any`/exists checks across tables, and tokens and codes (single-use, must always be exact).
- `GetByIdAsync` calls `GetByIdsAsync`, which uses `HybridCacheExtensions.GetOrLoadAsync`: cached items from the cache, the missing ones with one query. The result is sorted in memory. `GetOrLoadAsync` does not cache "not found".
- A lookup that caches a key → id with `GetOrCreateAsync` also caches "not found" (null): its `CreateAsync` removes that key.
- Every write removes the keys it affects after saving, including the keys of old values (old name, email, audience). A bulk `ExecuteDeleteAsync` reads the ids first. A repository that changes another aggregate's rows also removes that aggregate's keys (e.g. `OrganizationRepository.DeleteAsync` deletes user roles and domains); the key functions are `internal static` for this. Never write to cached tables outside their repository (the seeders run at startup, when the cache is empty).
- Keys: `<aggregate>:{id}` and `<aggregate>-<field>:{value}`. Each repository has its own `CacheOptions`: Scope, Role and ResourceServer 10 minutes; Client, Organization and OrganizationDomain 5 minutes; User 1 minute (the lock and the roles affect sign-in).
- With several servers, a removal only clears the local memory: other servers see the change when the entry expires. When Redis is added as the second level, prefix the keys with the build version, so a new release never reads JSON serialized by the old model.

### API

**Controller groups**

- `Controllers/Admin/`: controllers that serve the admin UI (`admin-ui`). They may return Application-layer DTOs and requests directly.
- `Controllers/Api/`: controllers for external integrations. They use their own DTOs on top of the Application layer: the controller maps its own request to an Application request, calls the service, and maps the returned Application DTO to its own DTO. This keeps the integration contract stable when the admin UI contract changes. Never return Application DTOs or accept Application requests directly from these controllers. The DTOs live in `Controllers/Api/Dto/` and follow the same naming as Application messages (`XxxDto`, `XxxCreateRequest`, ...).
- `Controllers/OAuth/`: OAuth 2.0 / OpenID Connect protocol endpoints. Their routes and payloads follow the protocol specifications, not the conventions below.

**Conventions**

- One controller per Application feature namespace (`Application/Users` → `UserController`), named after the folder's main aggregate. Endpoints of a secondary aggregate in the same folder are sub-routes of the main controller (`POST api/admin/user/invite`). Applies to `Admin/` and `Api/` controllers.
- Controllers are named in singular form: `ClientController`, `UserController`. File name matches the class name.
- Routes are singular and kebab-case: `api/admin/client`, `api/admin/resource-server`, `api/user`.
- Standard endpoints: `GET` (paged list, `[FromQuery]`), `GET {id:guid}`, `POST by-ids` (body: list of ids), `POST` (create, returns `201` with id), `PUT` (update, id in body, returns `204`), `DELETE {id:guid}` (returns `204`; takes the id only, no request object).
- Controllers are thin: they call service methods (several are fine when an endpoint combines use cases) and contain no business logic. Api controllers additionally do their DTO mapping.
- Errors: `ValidationException` is converted by `ValidationExceptionHandler` into `ErrorResponseDto`, always with status `400`. Clients distinguish error types by `ErrorDto.Code` (`Required`, `Taken`, `NotFound`, ...), not by HTTP status.

## Documented exceptions

- **The OAuth namespace is the protocol area and may use domain objects:** `Application/OAuth/Services` serves the sign-in pages, the OAuth endpoints (`Controllers/OAuth/`) and the sign-in cookie validation (`Web/Authentication/UserSession`), not the admin API. Its services may return or take domain objects when the protocol needs their behavior: `UserAuthenticationService` (`User`: `CanSignIn`), `ClientAuthenticationService` (`Client`: allowed redirect URIs, grant types, scopes), `AuthorizationCodeService.RedeemAsync` and `TokenService.RenewRefreshTokenAsync` (`AuthorizationCode`, `RefreshToken`). These are not exposed through any API as such and are not TypeGen messages. Feature services (`UserService`, `ClientService`, ...) do not have sign-in or protocol methods.
- **Protocol logic in OAuth controllers:** `Controllers/OAuth/` contains the OAuth/OIDC protocol flow (grant handling, scope and organization checks, error responses). This is intentional for now; do not move it without asking.
- **Organizations are physically deleted, and only if never used:** `Organization.FirstSignInAt` is set when the first authorization code with the organization is created (`AuthorizationCodeService`), i.e. at the first sign-in to an app inside the organization. Only an organization with `FirstSignInAt` null can be deleted (`OrganizationValidator.ValidateDeleteAsync`; the admin UI hides "Poista" otherwise), because a product may have data for a used organization. `OrganizationRepository.DeleteAsync` deletes the organization's user roles and domains with it. `UnusedOrganizationCleanupJob` (nightly) deletes organizations that nothing points to (no user roles, clients or domains, e.g. created in the admin UI and left empty) 30 days after creation (`Organization.UnusedRetention`).
- **Unused users are physically deleted:** a user who is still `Invited` (has never signed in) and has no roles is deleted 30 days after creation (`User.UnusedInvitedRetention`), e.g. an invitation whose roles were removed. `UnusedUserCleanupJob` (nightly) calls `UserService.DeleteUnusedInvitedAsync`, and `UserRepository.DeleteUnusedInvitedAsync` deletes the user's token rows first. The user never had access, so nothing of value is lost, and their email is not kept without a purpose (GDPR). An invited user who has roles is kept: an admin invited them and can resend the invitation.
- **Expired tokens are physically deleted:** authorization codes, refresh tokens and sign-in codes are short-lived security records, not business data. `ExpiredTokenCleanupService` (run nightly by `ExpiredTokenCleanupJob`) deletes them with the repositories' `DeleteExpiredAsync` once they have been expired for 7 days (`ExpiredTokenCleanupService.ExpiredTokenRetention`).
- **Signing keys have no domain aggregate:** `Infrastructure/OAuth/SigningKeyService` implements `ITokenSigner` and `ISigningKeyManager` directly on `SigningKeyEntity`, because the keys are pure infrastructure (RSA, Data Protection).
- **Data Protection keys are in the main database:** `AuthDbContext.DataProtectionKeys` (ASP.NET's own `DataProtectionKey` type, no `Entity` suffix, no repository) is used by `PersistKeysToDbContext` in `Program.cs`. They must stay in the same database as the signing keys they protect, so that one backup holds both. Never delete them: anything protected with a deleted key, including the signing keys, becomes unreadable.

## Current state

- The `/serilog-ui` log viewer (`SerilogSetup.UseLogViewer`) and the `/hangfire` dashboard (`HangfireSetup.UseBackgroundJobs`) require the `Admin` policy (`AuthorizationPolicies`), i.e. the `AuthServerAdmin` role.
- Every feature is in the layered structure: Roles, ResourceServers, Scopes, Clients, Organizations, Users, OAuth.
- Token lifetimes are stored per client (`Client.AccessTokenLifetime`, `IdTokenLifetime`, `RefreshTokenLifetime`, `interval` columns). ID and refresh token lifetimes are null for clients that do not sign in users (machine clients); `Client.ValidateTokenLifetimes` enforces this. They cannot be edited yet: `ClientService.CreateAsync` and the seeder set the `Client.DefaultXxxLifetime` values. `ClientDto` exposes them in seconds and the client details page shows them read-only. `AuthTokenOptions` (section `Tokens`) holds only the `Issuer`.
- Google sign-in (docs/google-kirjautuminen.md): enabled only when `Google:ClientId` and `Google:ClientSecret` are set (user-secrets; `AuthenticationSetup.AddGoogleSignIn`). The `ExternalLogin` page sends the user to Google and reads the answer; Google's own logic is only there. Everything else is in `UserAuthenticationService.SignInExternalAsync(ExternalIdentity)`: the user is found by `User.ExternalIds` (table `user_external_ids`, Google's `sub`, never the email); on the first sign-in an existing user with the same email is linked automatically if Google has verified the email (`email_verified`), otherwise a new user is created (`User.CreateExternal`); an unverified email is never linked or created. A user with an external id is `Active` and can also sign in with a code. In development, `DevExternalLogin` ("Kirjaudu (testi-Google)") calls the same method with values typed in a form, so it can be tested without Google; it returns 404 outside development.
- There are no passwords (docs/salasanaton-kirjautuminen.md). The `Login` page signs in with a six-digit code sent by email (`SignInCode`: valid 30 minutes, 10 attempts, only a hash stored, a new code invalidates the email's earlier ones; `UserAuthenticationService.SendSignInCodeAsync` / `SignInWithCodeAsync`). The code is bound to the email, not to a user: the first correct code creates the user, so the same page also registers (`prompt=create` from a product, `AuthorizeController`, only changes the heading). The page always says the code was sent (no account enumeration); a locked user gets nothing. Emails are only logged for now (`LoggingUserEmailSender`).
- Users are also created by invitation (`UserService.InviteAsync`, `POST api/admin/user/invite` and `POST api/user/invite`). The invitation email links to the app's `InitiateLoginUri` when the invitation names the client (`ClientId`, also in `POST api/organization`; like Okta's "Initiate login URI": the product's address that starts the sign-in, set in the admin UI), otherwise to the auth server's `Login` page with the email filled in. The email names the organization the user joins (from the roles; without one, the auth server's name). The link to the app carries `login_hint` (the invited email); a product that passes it on to `/connect/authorize` gets the email filled in on the `Login` page (`AuthorizeController`). Emails are HTML templates (docs/sahkopostiviestit.md). The user then signs in with a code. `User.Status` (`UserStatuses.Invited` / `Active`) is a stored column: it becomes `Active` at the first sign-in (code or external account), and never goes back. Locking is separate from the status. Inviting an existing user only adds the roles. An admin can send the invitation email again to a user who has not signed in (`UserService.ResendInviteAsync`, `POST api/admin/user/{id}/resend-invite`, "Lähetä uudelleen" on the user details page); the external API does the same by calling `invite` again with the same email. The external API must never give auth server roles: it resolves role names among the products' roles only (`RoleService.GetOrganizationRoleIdsByRoleNamesAsync`), it always gives the roles with an organization, and the validator rejects an auth server role with an organization. Keep it that way if the external API changes. Otherwise it accepts any product's roles: giving the right role is the calling product's responsibility.
- Domain verification (`OrganizationDomain`, in the Organizations folder; docs/domainin-vahvistus.md): an organization adds a domain and gets a TXT record (`OrganizationDomain.TxtRecord`); the domain is verified when its DNS has the record (`IDnsTxtLookup`, `Infrastructure/Organizations/DnsTxtLookup` with the DnsClient package). A domain is verified for one organization at a time (unique partial index `ix_organization_domains_verified_name`). Organizations do it through their product: the external API `api/organization/{organizationId}/domain` (list, add, `verify`, delete), because only the product knows its organization admins. The admin UI can also list, add, verify ("Tarkista") and delete an organization's domains (`api/admin/organization/...domain`); verification still requires the DNS record. `OrganizationDomainRecheckJob` re-reads verified domains weekly and removes the verification when the record is gone; a failed lookup changes nothing. Verification gives no rights yet: managing the users of a verified domain is a later step.
- Sign-out (`/connect/logout`, `LogoutController`) always signs the user out. It redirects back to the app only when the client is known, from `client_id` or `id_token_hint` (the ID token's `aud`, signature checked with the server's own keys, expiry ignored; both must name the same client), and `post_logout_redirect_uri` is registered for that client. Otherwise the user goes to the login page.
- Organization switch with a refresh token (docs/Miten käyttäjä valitsee ja vaihtaa organisaation.md): the token endpoint accepts `organization` with `grant_type=refresh_token` and issues tokens for that organization, if the user has a role in it in the client's target (`TokenController`). The organization is checked before the refresh token is exchanged, so a refused switch leaves the token usable. The browser does not visit the auth server.
- Sign-in without an organization: when the user has no organization in the client's target (and the client is not tied to an organization), `AuthorizeController` signs them in without one. `AuthorizationCode.OrganizationId` and `RefreshToken.OrganizationId` are then null, and the ID and access tokens have no `org_id` and no `role`. The product decides what to do, e.g. lets the user create an organization with `POST api/organization` and signs them in again (`demos/RazorPagesDemo`).
- A client's resource server is its **target** (`Client.TargetResourceServerId`: the product users sign in to, or the API the client calls), and a client has only its target's scopes (plus global scopes for clients that sign in users), so an access token has one audience. Creating a resource server also creates its backend client `<audience>-backend` (`ResourceServer.BackendClientId`): a machine client whose target is the auth server, with the scope `auth_server:api` (`SystemScopes.AuthServerApi`), for calling the external API. Nothing links that client to the resource server afterwards, and deleting the resource server does not delete it.
- Sending a sign-in code (`Login` page) is protected by Cloudflare Turnstile as well as the IP rate limit: the `_Turnstile` partial shows the widget and `Captcha/TurnstileVerifier` checks the token before the email is sent. The keys are in section `Turnstile` and required at startup (`TurnstileSetup`); development uses Cloudflare's test keys (`appsettings.Development.json`, always pass). There is no per-email limit.
- The Razor pages (sign-in, registration) use Tailwind CSS 4 and daisyUI 5, same versions and theme as the admin UI. `wwwroot/css/site.css` is the source (theme and own styles); Tailwind builds `wwwroot/css/site.min.css` from it and from the classes used in `Pages/`: keep `npm run watch` running in `AuthServer.Web/` while editing the pages, or run `npm run build`. `site.min.css` is committed, so building and publishing the app do not need node. In development Razor runtime compilation is on, so changes show on page refresh. `demos/RazorPagesDemo` works the same way.
- The Razor pages are in Finnish and English: `UseRequestLocalization` in `Program.cs` sets the language from the browser (`Accept-Language`; default Finnish). ASP.NET Core's standard localization: texts are written in Finnish in the code, `@Localizer["Kirjaudu"]` on pages (`IViewLocalizer`, injected in `_ViewImports`) and `IStringLocalizer<T>` in classes. The English translations are in `Resources/` with the same path as the page or class, keyed by the Finnish text: `Pages/Login.cshtml` → `Resources/Pages/Login.en.resx`, `LoginModel` → `Resources/Pages/LoginModel.en.resx`, `Authentication/ExternalSignIn` → `Resources/Authentication/ExternalSignIn.en.resx`. A missing translation shows the Finnish text; changing a Finnish text also changes its key. The sign-in code email uses the same language. `DevExternalLogin` (development only) is not translated.
- There is no user name: the email is the login identifier and the `name`/`preferred_username` claim. The email is unique among current users only: when it is changed, the old address is free for another user at once (e.g. a company gives a leaver's address to a new employee). So an email does not identify a person over time: logs and products identify users by `Id` (`sub`), never by email.
- Active users are never deleted : access is removed by removing roles, which also revokes the user's refresh tokens. Only unused users are deleted, see Documented exceptions. A person whose roles were removed can be invited again. A product removes a user with the external API `DELETE api/user/{userId}/organization/{organizationId}?resourceServer=<audience>` (`UserService.RemoveFromOrganizationAsync`): it removes the user's roles of that product in that organization only, never the auth server's roles, and keeps the user's roles in other organizations and other products. The caller is not tied to a product, so it names the product with the audience.
- Locking: `User.Locked` is set by an admin and lasts until unlocked. `User.CanSignIn` is checked at sign-in, at the authorize and token endpoints and when the sign-in cookie is validated.
- The sign-in cookie (login page, authorize endpoint, admin UI) lasts 90 days after the last visit (`UserSession.Lifetime`) and holds the auth server roles from sign-in. `Web/Authentication/UserSession` re-checks the user (lock, roles, email) at most once per `Authentication:SessionValidationInterval` (default 5 minutes), so locking a user or removing a role takes effect within that interval.
