# Development guide

## Prerequisites

- .NET SDK 10 (from `global.json`)
- Node.js (for Vue frontend)
- Docker Desktop (for local SQL/Azurite dependencies)
- Optional: Azure CLI and Azurite tooling if running storage services outside Docker
- A valid Six Labors ImageSharp license for Release builds. Provide `SixLaborsLicenseKey` or `SixLaborsLicenseFile` outside source control; see [Six Labors pricing](https://sixlabors.com/pricing/).

## Environment configuration

The .NET hosts load configuration in the normal order: base appsettings, `appsettings.Development.json`, user secrets, then environment variables. Later sources override earlier sources.

1. Copy `src/HeroStory.Frontend/.env.example` to `src/HeroStory.Frontend/.env`.
2. Configure the API secrets:
   - `dotnet user-secrets set "ConnectionStrings:Default" "Server=localhost,1434;Database=HeroStoryDb;User Id=sa;Password=<SQL_PASSWORD>;TrustServerCertificate=True" --project src/HeroStory.Api`
   - `dotnet user-secrets set "JWT_SECRET" "<32-BYTE-OR-LONGER-SECRET>" --project src/HeroStory.Api`
   - `dotnet user-secrets set "OPENAI_API_KEY" "<OPENAI-KEY>" --project src/HeroStory.Api`
3. Configure the worker SQL secret:
   - `dotnet user-secrets set "ConnectionStrings:Default" "Server=localhost,1434;Database=HeroStoryDb;User Id=sa;Password=<SQL_PASSWORD>;TrustServerCertificate=True" --project src/HeroStory.Worker`
4. Review non-secret values in both projects' `appsettings.Development.json` and the frontend `.env`.
5. Copy `.env.example` to `.env` only when using this repository's Docker Compose stack or environment-variable overrides.

When sharing an existing SQL Server container, `<SQL_PASSWORD>` is the password used when that container was first created. `MSSQL_SA_PASSWORD` initializes a new Compose container but does not reset the password of an existing container.

## Running services locally

Start the committed SQL Server and Azurite stack, or reuse compatible services. The Compose SQL Server listens on host port `1434` (container port `1433`), and Azurite listens on ports `10000`-`10002`. When using another SQL Server, set its host and port in both projects' connection strings:

1. `docker compose up -d`
2. `docker compose ps`

Compose automatically reads the root `.env` file for its `${MSSQL_SA_PASSWORD}` and `${ACCEPT_EULA}` values. The named volumes preserve local database and storage data between starts. Stop the dependencies with `docker compose down` when finished.

Then run the application services directly:

1. API: `dotnet run --project src/HeroStory.Api`
2. Worker: `dotnet run --project src/HeroStory.Worker`
3. Frontend:
   - `npm --prefix src/HeroStory.Frontend install`
   - `npm --prefix src/HeroStory.Frontend run dev`

With `DB_APPLY_MIGRATIONS=true`, API startup applies the committed EF Core migrations. A bad SQL login or unavailable server therefore fails during startup instead of surfacing later as a request-time error.

After starting the API with its Development profile, open [Swagger UI](http://localhost:8080/swagger/index.html) to browse and try API requests. See [API documentation](api-summary.md#api-documentation) for the document endpoint and environment restrictions.

Creating a story calls OpenAI moderation and chat generation immediately to produce the opening passage. The configured API key must have access to `omni-moderation-latest`, the configured text model, and available quota. Provider rate-limit, quota, or timeout failures prevent creation, and the incomplete session is removed rather than left in the user's story list; the API error response is described in [api-summary.md](api-summary.md).

Moderation is category-aware rather than using the provider's overall `flagged` result. Superhero and sci-fi action routinely trips the `violence` category, so `violence` and non-threatening `harassment` do not block; `sexual`, `sexual/minors`, `hate`, `hate/threatening`, `harassment/threatening`, `self-harm*`, `illicit*`, and `violence/graphic` do. A flagged response with no categories blocks as `unspecified`. Override the blocking set with the comma-separated `MODERATION_BLOCKED_CATEGORIES` setting. Blocked input is rejected; blocked output is replaced with a short safe passage and stored as `Sanitized` with the matching categories in `ModerationDetail`.

## Development authentication

The Development profile enables a temporary authentication shortcut for exercising authenticated application flows without registering or entering a password:

1. Keep `DEV_AUTH_ENABLED=true` in the API's `appsettings.Development.json`.
2. Keep `VITE_DEV_AUTH_ENABLED=true` in `src/HeroStory.Frontend/.env` to show the development-login button.
3. Start the API and frontend, then select **Continue as development user** on the login page.

The endpoint creates or reuses the user configured by `DEV_AUTH_EMAIL` and issues the same JWT and refresh-token format as normal login. The API maps `POST /api/auth/dev-login` only when both the host environment is `Development` and the feature flag is enabled. The frontend flag controls visibility only; the API environment and flag are the security boundary.

## Frontend TypeScript output

- TypeScript and Vue source files under `src/HeroStory.Frontend/src` are the canonical source.
- `tsconfig.json` sets `noEmit`, so type checking does not create adjacent `.js` files.
- Vite transpiles and bundles production JavaScript into `src/HeroStory.Frontend/dist`, which is ignored by Git.

## Production host readiness

The API, worker, and frontend each have a Dockerfile rooted at the repository directory. The .NET images use ASP.NET Core port `8080`; the frontend image serves the Vite output through Nginx. Build commands use placeholders and must receive deployment-specific non-secret Vite values as build arguments:

- `VITE_API_BASE_URL` defaults to `http://localhost:8080/api`.
- `VITE_APP_TITLE` defaults to `Hero Story`.
- `VITE_IMAGE_POLL_INTERVAL_MS` defaults to `3000`.
- `VITE_DEV_AUTH_ENABLED` defaults to `false`.

The worker Release image consumes an optional Docker BuildKit secret named `sixlabors_license_key`. This keeps the Six Labors license value out of source control and image arguments. The frontend's static-hosted deployment path does not require the frontend container image.

Production .NET processes accept managed-identity configuration without storing account keys or database passwords:

- `AZURE_SQL_SERVER_FQDN` and `AZURE_SQL_DATABASE_NAME` build an encrypted SQL connection with `Authentication=Active Directory Default`.
- `AZURE_QUEUE_SERVICE_URI` selects queue access through `DefaultAzureCredential`.
- `AZURE_BLOB_SERVICE_URI` selects blob access through `DefaultAzureCredential`.
- `AZURE_CLIENT_ID` selects the user-assigned managed identity for both `DefaultAzureCredential` and SQL Active Directory Default authentication.
- `AZURE_QUEUE_CONNECTION_STRING` and `AZURE_BLOB_CONNECTION_STRING` remain available to local Development and fail in Production.

The API and worker expose `/health/live` for process health and `/health/ready` for SQL, queue, and blob readiness. Production requires `JWT_ISSUER`, `JWT_AUDIENCE`, and HTTPS `CORS_ALLOWED_ORIGINS`; deployment-managed secrets are supplied as `JWT_SECRET` and `OPENAI_API_KEY`. Keep `DB_APPLY_MIGRATIONS` disabled in Production and run the reviewed post-provision migration hook before application rollout.

## Running tests

- Unit tests: `dotnet test tests/HeroStory.UnitTests/HeroStory.UnitTests.csproj`
- Integration tests: `dotnet test tests/HeroStory.IntegrationTests/HeroStory.IntegrationTests.csproj`
- Frontend tests: `npm --prefix src/HeroStory.Frontend run test`
- Frontend type check: `npm --prefix src/HeroStory.Frontend run lint`

## Project conventions

- API business logic lives in services, not controllers.
- Infrastructure adapters are in `HeroStory.Infrastructure`.
- Continuity compaction is tuned with `STORY_CONTINUITY_RECENT_TURNS` (default `6`, clamped to `2`-`20`), `STORY_CONTINUITY_COMPACTION_INTERVAL` (default `4`, clamped to `1`-`20`), and `STORY_CONTINUITY_MAX_CHARACTERS` (default `12000`, clamped to `2000`-`40000`). The character budget trims the oldest uncovered scene context first; the persisted summary and latest scene remain intact, so together they can exceed the budget. The setting does not change the fixed 4,000-character limit on a persisted summary.
- `OPENAI_REQUEST_TIMEOUT_SECONDS` sets the timeout for each OpenAI request in seconds. It defaults to `30` when unset or invalid; the Development API profile sets it to `30`, and the Development worker profile sets it to `120`.
- Worker strategy selection is controlled by `IMAGE_STRATEGY`: `placeholder` or `openai`. The OpenAI strategy uses `OPENAI_IMAGE_MODEL` (default `gpt-image-1`); its provider name is independent of the selected model. The Development worker profile selects `openai`. Replace any legacy `dalle3` value in environment-variable or user-secrets overrides with `openai`; the legacy name is not accepted.
- Queue retries and poison handling are controlled through `AZURE_QUEUE_*` settings. Keep the worker's `AZURE_QUEUE_VISIBILITY_TIMEOUT_SECONDS` above observed image-provider latency so redelivery does not duplicate in-flight generation.
- Private portraits are stored in the container named by `AZURE_BLOB_PORTRAITS_CONTAINER`, which must be a private container separate from `AZURE_BLOB_IMAGES_CONTAINER`. The API and worker must resolve the same container name.
- The worker bounds how long a portrait may be used as a provider reference through `LIKENESS_PROVIDER_REFERENCE_MAX_AGE_MINUTES`; expired or provenance-mismatched jobs fail closed.

## Documentation workflow

Every fact has exactly one home. When adding or changing functionality:

1. Record completion or new deferrals in [roadmap.md](roadmap.md); it is the only page that tracks status.
2. Describe the behavior in present tense on the owning page: [api-summary.md](api-summary.md) for routes and contracts, [architecture.md](architecture.md) for flow and boundaries, [data-model.md](data-model.md) for entities and migrations.
3. Update [story-experience.md](story-experience.md) only when the product contract itself changes.
4. Add new configuration keys, secrets, containers, or commands to this guide.
5. Keep the index in [application-overview.md](application-overview.md) and the README links in sync.

## Related docs

- Doc index: [application-overview.md](application-overview.md)
- Delivery status: [roadmap.md](roadmap.md)
