# Coding conventions

The build enforces these; this page explains them so a review never has to. Story: E1.3 (with E1.7 async and
immutability rules and E1.8 dependency policy referenced where they overlap).

## Enforced by the build

| Rule | How it is enforced |
|------|--------------------|
| Nullable reference types on in every project | `Directory.Build.props` (`<Nullable>enable</Nullable>`) |
| Analyzer violations fail the build, in every configuration | seven analyzers + `TreatWarningsAsErrors` in `Directory.Build.props` (E1.2) |
| Async methods end in `Async` | `VSTHRD200` at `warning` in `.editorconfig`; test projects opt out in `tests/.editorconfig` |
| No sync-over-async, no blocking waits | AsyncFixer, VS Threading analyzers, `BannedSymbols.txt` (`.Result`, `.Wait()`) (E1.7) |
| Every source file carries the license header | `file_header_template` + `IDE0073` in `.editorconfig` (E1.6) |
| Conversion methods live in the layer that knows both types | `ConversionMethodPlacementTests` in `Wolfgang.Wms.UnitTests` (see below) |

## Warning suppressions

A suppression is a decision, and the decision has to be readable next to the code it affects.

- **Targeted:** `#pragma warning disable XXXX` / `restore` around the specific lines, or `[SuppressMessage(..., Justification = "...")]` on the member. Either form needs a one-line reason; a bare suppression is rejected at review.
- **Global** (`.editorconfig` / `.globalconfig` severity changes, `<NoWarn>`): only with a documented reason in the file itself, reviewed at the PR gate because those files are protected. The list is expected to stay very short; prefer fixing the code.
- Never suppress to make a build pass under time pressure. Fix, or open an issue and suppress with its number in the justification.

## Naming

- **Async methods** end in `Async` (analyzer-enforced). Test methods are excluded.
- **Test methods** are `snake_case` sentences that describe behaviour, for example
  `Domain_assembly_references_neither_EF_Core_nor_ASP_NET_nor_MAUI`. The name is the documentation.
  XML doc comments on tests are optional and used only when they add something the name cannot carry:
  setup rationale, the bug being pinned, a link to the story. Never restate the name. The missing-doc
  analyzer is off for test projects.
- **Type conversions** are extension methods named `ToXxx()` / `FromXxx()` for the lower-level type, defined in
  the higher layer that knows both types:

  | Conversion | Lives in | Never in |
  |------------|----------|----------|
  | `ToDto()` / `FromDto()` | `Wolfgang.Wms.Api` | Domain, Infrastructure |
  | `ToEntity()` / `FromEntity()` | `Wolfgang.Wms.Infrastructure` | Domain, Api |

  `Wolfgang.Wms.Domain` knows neither DTOs nor entities and defines none of these. The direction is enforced by
  `ConversionMethodPlacementTests`.

## Domain rules (E1.4)

`Wolfgang.Wms.Domain` is shared with the handheld, so a rule the device applies is byte-for-byte the rule the
server applies. To keep that true:

- Rules are **pure functions**: static methods in `Wolfgang.Wms.Domain` (the namespace
  `Wolfgang.Wms.Domain.Rules` is created with the first one) that take values and return
  values, with no I/O, no clock, no randomness, no static mutable state. Anything a rule needs (the current
  time, a setting) is passed in.
- Expected failures return `Result<T>` / `Result` from `Wolfgang.TryPattern` (E1.7); exceptions are for bugs.
- Rules stay **synchronous**. Domain has no `Task`/`ValueTask`-returning members.
- **One test class per rule** in `Wolfgang.Wms.UnitTests`, covering each rule independently.
- Purity is enforced by `DomainPurityTests`: Domain may reference only an allow-listed set of assemblies, and an
  IL scan rejects calls into `System.IO`, `System.Net`, `System.Data`, `System.Diagnostics.Process`, and
  `System.Threading.Tasks` from any Domain method.

## Async rules (E1.7)

A blocked server thread is a picker waiting at a bin, so:

| Rule | Enforced by |
|------|-------------|
| I/O methods are async and return `Task<T>` / `ValueTask<T>` | review; `VSTHRD200` names them `…Async` |
| No sync-over-async: no `.Result`, `.Wait()`, `.GetAwaiter().GetResult()` | `BannedSymbols.txt` (build error) |
| No `async void`, no blocking waits inside async code | `VSTHRD100`/`VSTHRD101`, `VSTHRD002` |
| No `out` parameters on async methods | C# compiler (CS1988) |
| Expected failures return `Result<T>` instead of throwing | `Wolfgang.TryPattern`; review |
| Pure Domain rules stay synchronous | `DomainPurityTests` (no `Task`/`ValueTask` members in Domain) |
| Return the task directly when nothing follows the `await` | `AsyncFixer01` (off in test projects, where `await` is needed for `Assert.ThrowsAsync`) |
| `ValueTask` on hot paths (scan, deposit, task-list) | review; `CA2012` guards misuse |

## Typed keys, no magic strings (E1.13)

Feature flags, setting keys, permissions, license limits and features, error codes, issue types and job names
are each a small key type in `Wolfgang.Wms.Domain.Keys` (`FeatureFlag`, `SettingKey<T>`, `Permission`,
`LicenseLimit`, `LicenseFeature`, `ErrorCode`, `IssueType`, `JobName`):

- Defined once, as `static readonly` instances in a definitions class per module (string + metadata, one
  place only); `KeyDefinitions.Enumerate<TKey>(typeof(PickingPermissions))` builds registries (settings
  pages, the permission catalog, the troubleshooting reference) from those definitions.
- Every API takes the key type, never a string: `IFeatures.IsEnabled(Features.BulkPicking, site)`,
  `ISettings.GetAsync(PickingSettings.LeaseTimeout, scope, cancellationToken)` with `T` inferred from the key,
  `ILicense.Check(LicenseLimits.Devices, n)`. String overloads are not written; a reviewer rejects one on
  sight and the module descriptor only accepts the key types.
- Key names are lower-case dotted identifiers (`picking.lease_timeout`) validated at construction.
- Feature flags are settings `feature.<name>` (bool, organisation → site cascade), checked only at edges;
  hidden endpoints return 404; a ship-dark flag names the release that removes it.
- Error codes carry HTTP status, message template, docs anchor and severity; `const` strings only where an
  attribute or `switch` requires one.
- A message template uses positional placeholders only (`{0}`, `{1}`, with an optional `,alignment` or
  `:format`, exactly as `string.Format` reads them) and `{{` / `}}` for literal braces; a named `{tote}` or a
  stray brace is refused when the `ErrorCode` is constructed, so a bad template fails at startup instead of
  turning the error response into a 500 the first time an argument is passed.
- Modules contribute their keys through `ModuleDescriptor.With…()` so the host can enumerate them.

## Settings (E6)

Every configurable value is a `SettingKey<T>` declared once in its module and contributed through
`ModuleDescriptor.WithSettings(...)`; the host's `SettingRegistry` is the only list of settings the console,
the documentation and the accessor use (docs/SETTINGS.md). A key states its kind (through its codec), the
scopes it may be configured at, its default, description and validator, and whether a change needs a
restart or a device resync. Values are stored as invariant-culture text; a type without a built-in codec
passes `SettingCodecs.Json(...)` built on the module's source-generated JSON context. Code reads and writes
settings only through `ISettings` with the key (`GetAsync(PickingSettings.LeaseTimeout, scope, cancellationToken)`); the API's
by-name endpoints are the one place a name string appears. Nothing writes `core.setting` directly.
`appsettings` carries bootstrap keys only (`BootstrapConfiguration.RecognizedKeys`, docs/CONFIGURATION.md);
a new bootstrap key is added to that list with its story, never read ad hoc from `IConfiguration`.

## Identity (E9, ADR 0005)

Local accounts live in `core.user` and are reached only through `ILocalAccounts`; the password hash is
`[NotAudited]` and never leaves Infrastructure. The API signs users in with a cookie protected by the shared
Data Protection ring and answers 401/403 problems, never redirects. Endpoints that need a signed-in user say
so with `RequirePermission(ModulePermissions.X)` (E10.1); an endpoint open to everyone says
`AllowAnonymous()` with a comment naming why; the architecture test refuses an endpoint that says neither.
Modules declare their permissions with `WithPermissions(...)`; the catalog is the only list. A signed-in user
who must change the password reaches only `/auth/local/password`, `/auth/logout` and `/auth/me`.

## Secrets (E8)

A secret is encrypted and decrypted only through `ISecretProtector` (`Wolfgang.Wms.Core.Secrets`); the stored
form is `enc:v1:…` (`ProtectedText`), a value without the prefix is plain and accepted. The default
implementation is Data Protection over the ring `Wms:DataProtection` names; nothing else calls
`IDataProtector` directly. Plain text never reaches a log or an exception message (`ProtectedText.Mask`).

## Data access (E1.11, ADR 0002)

- Single tenant per install: no `tenant_id`. Site separation is `site_id` on every site-scoped entity with an
  EF global query filter from the caller's site context. The context carries the set of sites the caller has
  been granted (`site_id IN (granted)`), not one site: a user granted sites A, B and C reads across those three
  and never sees E, F or G. The current working site is a narrowing the caller applies on top (criteria or
  handler parameter). `IgnoreQueryFilters()` is not how a user reads across sites; it is reserved for system
  jobs and for an explicit all-sites permission, and each use is reviewed. Writes to a site outside the
  granted set are rejected at `SaveChanges`.
- One `DbContext` per request or job, behind `IUnitOfWork` (`Wolfgang.Wms.Core.Data`): `SaveChangesAsync`
  once per operation, `ExecuteInTransactionAsync` only for the listed multi-step operations and never around
  non-database I/O. No `Set<T>()`, no change tracker.
- Repositories are per aggregate, not per table: `ISkuRepository : IReadOnlyRepository<Sku, SkuId>,
  ISearchableRepository<Sku, SkuCriteria>, IWriteOnlyRepository<Sku>` plus the few business-named methods
  that need EF. Contracts never expose the provider: no `IQueryable`, no `DbContext`, no expression trees;
  search takes a criteria record. `DataAccessConventionTests` scans `Wolfgang.Wms.Core.Data` for leaks.
- Handlers depend on repositories and `IUnitOfWork`, never a context (`DataAccessConventionTests` checks
  constructor parameters of types under `*.Features.*`). Repositories fetch and persist; handlers orchestrate.
- Screens and reports use query classes projecting to records (`AsNoTracking`), not repositories. Handler
  unit tests use hand-written fakes of the repository interfaces.

## Read models and caching (E1.12, ADR 0003)

- Screens and reports read through one query class per read in Infrastructure (`OpenReleasesQuery`): LINQ
  projection with `AsNoTracking` straight to the API record. Hand-written SQL only inside that class when a
  plan requires it; a rollup table only when the raw tables are measurably too slow. Never a repository.
- Caching is per instance and in memory: `VersionedCache<T>` (`Wolfgang.Wms.Core.Caching`) rebuilds its
  value only when `IRowVersionSource` reports a changed `RowVersionStamp` (highest `row_version` plus row
  count) for the watched entity types, probed at most once per poll interval. Callers name entity types,
  never tables. No shared cache component; the database is the truth.
- HTTP caching is validation, never time-based: a resource's `ETag` is its `row_version`
  (`EntityTag.FromRowVersion`), a list's is max `row_version` + count (`EntityTag.FromCollection`), and
  `ConditionalResults.GetOrNotModified` answers a matching `If-None-Match` with `304` from the version column
  alone. API responses send `Cache-Control: private, no-cache` (`CacheControl.Api`); content-hashed static
  assets send `public, max-age=31536000, immutable` (`CacheControl.StaticAsset`). Never `no-store`, never
  `max-age` on data.

## Validation, localization and time (E1.14)

- Request validation is hand-written or DataAnnotations with the source-generated validator
  (`AddValidation()`, AOT-safe); a Domain rule returns `Result<T>` (E1.4), never throws for an expected
  failure. API JSON is camelCase (`ConfigureHttpJsonOptions` in the host); URLs use natural keys where a
  customer would (`/skus/{skuCode}`), surrogate ids where they would not.
- Time is UTC `DateTimeOffset` everywhere except display. No public member of a product assembly exposes
  `DateTime` (`TimeConventionTests`); the clock is an injected `TimeProvider` (`DateTimeOffset.Now/UtcNow` are
  banned symbols); time zones are `TimeZoneInfo` from the site's settings. NodaTime is on the deny list until
  shift math proves `TimeZoneInfo` inadequate, with a written reason.
- Localization exists from day one: `AddWmsLocalization()` / `UseWmsRequestLocalization()`
  (`Wolfgang.Wms.Core.Localization`) register resource-file localizers under each host's `Resources/` folder
  and resolve the request culture from the user's picker cookie, then `Accept-Language`, with parent-culture
  fallback and `Content-Language` on the response. `Cultures` (`Wolfgang.Wms.Domain.Localization`) is the one
  list, shared by the API and the console; English is the only shipped language in v1. UI text comes from
  `IStringLocalizer`, never a literal in a component: `ConsoleMarkupTests` renders every console component with a
  marking localizer and fails on any letters outside a localized string.

## API versioning and the one API (E82.1, E82.2)

- Every capability is an endpoint under `/api/v{n}/` (`WmsApi.RouteTemplate`, `Wolfgang.Wms.Core.Api`); modules
  map into the group `MapWmsApi()` returns, never onto the app directly. The console and every customer tool
  are clients of the same API; `ConsoleUsesApiOnlyTests` keeps `Wolfgang.Wms.Web` on Domain + the API client
  only (no Core, Infrastructure or EF).
- `v0` is the unstable contract through product 0.x: breaking changes ship in place, each with a `breaking`
  fragment naming the contract. At 1.0, `v1` freezes (`WmsApi.Frozen`); additive changes (new optional fields,
  endpoints, enum values, error codes) stay in-version and clients must ignore unknown fields. See
  [docs/API-VERSIONING.md](API-VERSIONING.md).
- One OpenAPI document per served version at `/openapi/v{n}.json`; the committed copy under `docs/api/` must
  match the served document (`OpenApiDocumentTests`; regenerate with `WMS_UPDATE_OPENAPI=1`).

## API conventions (E82.3)

[docs/API-CONVENTIONS.md](API-CONVENTIONS.md) is the contract; in code (`Wolfgang.Wms.Core.Http`):

- Errors are `ApiProblems.Problem(code, …)` from a typed `ErrorCode`; never `Results.BadRequest("text")`.
- Status codes: 200 read/update/replay, 201 + `Location` + body create (never 3xx), 202 outbox work, 204
  delete/body-less; 412 for an `If-Match` miss, 428 for a change without one (`Preconditions.RequireIfMatch`), 422 for an
  `Idempotency-Key` reused with a different body.
- `POST`/`PATCH` handlers honour `Idempotency-Key` (`IdempotencyKey`, `IIdempotencyStore`, `IdempotencyRules.Decide`)
  inside their transaction; the console generates the key when a form opens.
- Lists take `[AsParameters] PageRequest`, resolve it against the endpoint's `PageSorting` (the fields it sorts
  on, each backed by an index ending with the id) and return `Page<T>` (keyset, bidirectional `Cursor` bound to
  its sort, exact `total_count`, `min_id`/`max_id`); unbounded tables require a time-range filter.
- Compression is on for JSON/XML/text (`WmsCompression`); authentication endpoints call
  `.DisableResponseCompression()`.

## Console (E82.4)

- One deployable (`Wolfgang.Wms.Web`, Blazor Web App in Server render mode for v1) hosting five workspaces,
  each its own project: `Wolfgang.Wms.Web.Configure`, `.Supervise`, `.Resolve`, `.Report`, `.Insights`
  (`/configure` … `/insights`), plus `Wolfgang.Wms.Web.Shared` (workspace definitions, layout chrome,
  `WorkspaceNav`, `ScanListener`, `ScanDispatcher`). A workspace project references Domain and `Web.Shared`;
  the API client (`Wolfgang.Wms.Client`, E82.8) is the only other project it may reference, added when the
  workspace first calls the API (`ConsoleUsesApiOnlyTests` holds the console to an explicit project list).
- Every workspace is a license feature (`workspace.<name>`) and a permission (`workspace.<name>.enter`)
  defined once in `Workspaces`; the entry gate is `IWorkspaceAccess` consulted by `WorkspaceLayout`, which
  every page under a workspace's `Pages/` inherits from that folder's `_Imports.razor` (prefer that over a
  per-page `@layout`; either way the layout must derive from `WorkspaceLayout`, which is what
  `WorkspacePageGateTests` holds every routable workspace component to); the
  free tier is Configure, Supervise, Resolve and Report; Insights is paid. A single-role user lands in their
  workspace; others pick on `/`.
- Components are render-mode-agnostic: API client only, no server services, no `DbContext`
  (`ConsoleUsesApiOnlyTests`). Switching to WebAssembly/Auto later changes the host, not the components.
- Tethered-scanner input goes through the one `ScanListener` (keyboard wedge: text then Enter) that
  `WorkspaceLayout` renders for every workspace. A screen takes scans by calling `Listen` on the cascading
  `ScanDispatcher` and disposing the registration when it goes away (the most recent listener wins); a scan no
  screen takes shows "not used on this screen". When focus lands on nothing (the page body), the listener's script
  returns it to the scan field; focus on another input, button or link is left alone. The listener applies the
  device's validation and feedback rules (E40) once they exist.
- Console text lives in `Web.Shared/Resources/ConsoleText.resx` and is read through
  `IStringLocalizer<ConsoleText>`; the host registers it with `AddConsoleLocalization()` (the console may not
  reference Core). A workspace's title and description are keys (`Workspace.TitleKey`, `DescriptionKey`).
  `ConsoleTextTests` keeps the resx and the keys the components use identical in both directions.

## API client (E82.8, ADR 0004)

`Wolfgang.Wms.Client` is generated by Kiota from the committed `docs/api/openapi-v0.json`
(`scripts/Update-ApiClient.ps1`, output committed under `Generated/`) and references only the Kiota runtime,
never Domain (`ClientIsolationTests`): client models are the wire contract and Domain records are mapped at
the edge. Every API change regenerates the spec and the client in the same PR. Consumers start from
`WmsApiClient.Create(HttpClient, IAuthenticationProvider?)`. The console workspaces reference the client and
will reach the API only through it; their first API calls arrive with the workspace stories.

## Bootstrap exceptions (E82.5)

The steps that run outside the API are the ones in [docs/BOOTSTRAP.md](BOOTSTRAP.md) (migrate, identity and
first administrator, license install, TLS/proxy, backup/restore) and nothing else; a new one is an ADR. The API's
only bootstrap surface is the read-only `GET /system/schema` (`SchemaModule`, `ISchemaVersionSource`).
API records get a `[JsonSerializable]` line in `WmsJsonContext` so they serialise without reflection.

## Database provider (E2)

The installer picks SQL Server or PostgreSQL at run time: `Wms:Database:Provider` (`SqlServer` | `PostgreSql`;
`None` starts the host without a database for bootstrap only), `Wms:Database:ConnectionString`, and for SQL
Server `Wms:Database:TrustServerCertificate` (see [docs/CONFIGURATION.md](CONFIGURATION.md)). An unknown
provider or a missing connection string fails startup with a message naming the setting. `WmsDbContext`
(`Wolfgang.Wms.Infrastructure.Database`) is the only place a provider is chosen; no provider-specific SQL in
the shared model (E2.3). Migrations are per provider (E2.4): `Wolfgang.Wms.Infrastructure.Migrations.SqlServer`
and `.PostgreSql`, generated together by `scripts/Check-Migrations.ps1 -Add <Name>` and never hand-edited except
for index comments (E3.5); `scripts/Check-Migrations.ps1` (also a CI step) fails when the model changed without
both migrations. The API references both migration assemblies; EF reads migrations only from the
`MigrationsAssembly` that `DatabaseServiceCollectionExtensions.Configure` names for the configured provider,
so a SqlServer install never runs the PostgreSql migrations and vice versa.

## Schema conventions (E3)

[docs/DATABASE-CONVENTIONS.md](DATABASE-CONVENTIONS.md) is the contract: module schemas (never `dbo`/`public`),
snake_case names (`container.zone_group_id`, `pk_`/`fk_`/`ix_`/`ux_` prefixes), server-assigned `long` `id`
keys, no GUIDs, `Restrict` foreign keys with explicit indexes, `decimal(9,3)` quantities, UTC
`DateTimeOffset` timestamps at millisecond precision (truncated, not rounded, on the way in on both
providers, so a value read back equals the value written and signed). `ModelConventions.Apply` enforces the names and types;
`ModelConventions.Verify` is asserted empty by `ModelConventionsTests` for both providers, so a violation
fails the build.

## Customer-supplied identifiers (E3.6–E3.9)

[docs/IDENTIFIERS.md](IDENTIFIERS.md) is the contract. In code (`Wolfgang.Wms.Domain.Identifiers`): every
customer-supplied value goes through `IdentifierValidator.Validate(profile, raw)` with the field's
`ValidationProfile` (defaults: trimmed, case-sensitive, control characters rejected, capped at the column);
never a hand-rolled check at one surface. Formats are `IdentifierFormat` (mask via `MaskCompiler`, or a
.NET regex), always anchored, `NonBacktracking` where possible, 100 ms timeout otherwise. GS1 element strings
go through `Gs1.TryParse`. Domain may reference `System.Text.RegularExpressions` for this and nothing else.

## Migrations at run time (E4)

[docs/MIGRATE.md](MIGRATE.md) is the operator's contract. In code: `MigrationRunner`
(`Wolfgang.Wms.Infrastructure.Database`) is the one place migrations are applied, reverted or scripted; the
API never migrates (its service account has no schema rights) and refuses to start on a
schema that is behind, ahead or unreachable (`SchemaStartupCheck`). Every migration has a working `Down`; a
downgrade that drops tables, columns, schemas or sequences, restarts a sequence, deletes or updates rows,
narrows a column or runs raw SQL needs `--confirm-data-loss`. The migrations history
table lives in schema `wms`, never `dbo`/`public`.

## Records and classes (E1.7)

DTOs, requests, responses and journal events are `record` types: immutable, `with` for copy-and-change, value
equality. EF entities and sqlite-net table models are classes because their frameworks need mutation and
parameterless constructors. Mutable DTOs are rejected at review; a `record` with `init`-only members is the
default shape for anything that crosses the API or the journal.

## AOT, trimming and packaging (E1.9)

- `IsAotCompatible` and `IsTrimmable` are on for every non-UI product project (`Directory.Build.props`), and the
  Trimming/AOT/SingleFile analyzer categories fail the build, so reflection-based code is rejected at compile
  time rather than at publish time. One exception: `Wolfgang.Wms.Infrastructure` sets both to `false`
  because EF Core is reflection-based (its migrations APIs carry `RequiresDynamicCode`, so the IL3050 warnings
  cannot be fixed on our side). It is rooted, not trimmed, at publish, and nothing that references it publishes
  NativeAOT, so the AOT smoke job does not cover it.
- Minimal APIs only (no MVC); endpoints compile to typed request delegates (`EnableRequestDelegateGenerator`);
  JSON uses source-generated `JsonSerializerContext`s. EF Core will use compiled models once the model
  settles (an E2/E3 follow-up); nothing on `main` uses one yet.
- Publish shape: API and worker publish JIT + ReadyToRun until EF Core supports NativeAOT, then flip the flag
  with no code change; the simulator publishes NativeAOT from day one (`PublishAot`), as will the `wms` CLI
  when it arrives (E82.6); `wms-migrate`, which needs EF, is its own JIT executable and not a CLI subcommand
  ([MIGRATE.md](MIGRATE.md)); MAUI uses its platform defaults;
  the Blazor Server console is excluded. `Wolfgang.Wms.Infrastructure` (EF Core: reflection-based, not
  trim/AOT-clean) has the analyzers off and is rooted (not trimmed) at publish.
- One assembly per project, single-file publish for distribution; self-contained runtime for the Windows
  installer and the CLI, framework-dependent inside containers (runtime patched by rebuilding the base image).
  Generated code (EF migrations, compiled model, source generators) is `[ExcludeFromCodeCoverage]`.

## Dependencies (E1.8)

Prefer the BCL and Microsoft packages. Any other package needs a written reason in the PR and sits behind an
interface this repository owns. Chris-Wolfgang libraries are exempt. Deny list: MediatR, AutoMapper, Moq,
FluentAssertions, Hangfire, MassTransit. Tests use xUnit with built-in asserts; NSubstitute for infrastructure
boundaries; hand-written fakes for Domain interfaces.
