# Hero Story Azure Deployment Plan

## Scope

Deploy a low-cost development environment of Hero Story to the Azure account
used by the Azure CLI. Do not provision resources or deploy application code
until the subscription, region, and production policy gates are confirmed.

This plan uses the repository as the source of truth:

- a Vue 3/Vite single-page application;
- an ASP.NET Core API;
- a .NET background worker;
- Azure SQL-backed EF Core persistence;
- Azure Queue Storage for image jobs and a poison queue;
- Azure Blob Storage for generated images, private portraits, and assets; and
- OpenAI text, moderation, and image APIs.

## Proposed Azure topology

Use `dev` as the first environment name and a new resource group named
`rg-hero-story-dev`. Use `eastus2` as the initial region unless subscription
quota or service availability requires another region.

| Component | Azure resource | Deployment shape |
| --- | --- | --- |
| Frontend | Azure Static Web Apps | Vite static output, HTTPS by default |
| API | Azure Container Apps | External ingress, HTTP autoscaling, one minimum replica in `dev` |
| Worker | Azure Container Apps | No ingress, queue-based scale rule, scale to zero when idle |
| .NET images | Azure Container Registry | `Basic` SKU for `dev` |
| Database | Azure SQL logical server and database | Entra-only authentication, General Purpose serverless with auto-pause for `dev` |
| Queue and blob data | StorageV2 account | Queue and blob services; public blob access disabled |
| Secrets | Azure Key Vault | OpenAI key and JWT signing secret |
| Telemetry | Application Insights and Log Analytics | Central logs, metrics, and traces |
| Container runtime | Azure Container Apps environment | Shared by API and worker |

Separate user-assigned managed identities are used for the API and worker so
their SQL, storage, queue, and Key Vault permissions can differ.

The API is externally reachable. The worker has no public ingress. The SQL
server, queues, blobs, Key Vault, and application resources are provisioned by
the same Bicep deployment and placed in one resource group.

## Account and subscription prerequisite

Use the **Default Directory** Microsoft Entra tenant and the **Pay-As-You-Go**
subscription for the deployment. Use an explicit `AZURE_SUBSCRIPTION_ID` in
every azd environment rather than relying on the CLI or VS Code extension
default. Resolve the selected subscription ID at setup time; do not commit it.
The Decidr Customers directory is not the deployment target because no
subscription is currently visible there.

The VS Code Azure extension and Azure CLI are signed into different tenant
contexts, so do not infer the deployment tenant from the extension. Before
provisioning:

```powershell
az login
az account set --subscription "Pay-As-You-Go"
az account show --query '{name:name,id:id,tenantId:tenantId,user:user.name}' -o table
azd auth login
azd env new dev
azd env set AZURE_SUBSCRIPTION_ID <subscription-id>
azd env set AZURE_LOCATION eastus2
```

The installed Azure Developer CLI is 1.18.1 and reports a newer release as
available. Upgrade `azd` before generating or executing the deployment
workflow.

No live Azure subscription ID, account identifier, OpenAI key, JWT secret, or
connection string belongs in committed files. Proposed logical names such as
`rg-hero-story-dev` are safe to retain in the repository.

## Deployment-readiness code work

Complete these changes before the first provision:

1. Add multi-stage Dockerfiles for `HeroStory.Api` and `HeroStory.Worker`.
   Preserve the worker's placeholder asset and publish self-contained runtime
   artifacts into the image.
2. Add unauthenticated liveness and readiness endpoints to the API. Readiness
   must test SQL reachability and reject startup when a Production configuration
   has no relational database.
3. Make Azure Queue and Blob clients support service URIs plus
   `DefaultAzureCredential`. Keep connection strings as an explicit
   Development-only fallback.
4. Replace account-key SAS creation with user-delegation SAS creation so
   generated-image access works with managed identity.
5. Add an Entra-aware SQL connection configuration. The deployed API and worker
   connection strings select `Authentication=Active Directory Default` and the
   applicable user-assigned identity client ID.
6. Keep `JWT_SECRET` in Key Vault and make the Production token issuer and
   audience required. The development-login route must remain unavailable
   outside the Development host environment.
7. Require exact Production values for `CORS_ALLOWED_ORIGINS`,
   `VITE_API_BASE_URL`, and `VITE_DEV_AUTH_ENABLED`. The frontend build must
   use the deployed API URL and must set development auth to `false`.
8. Add structured traces, metrics, and logs for API and worker operations,
   including queue delivery count, job ID, provider latency, and image
   generation outcome. Do not log prompts, portrait content, tokens, secrets,
   or signed image URLs.
9. Add a release gate for likeness features. Private deployment testing does
   not waive the privacy, provider-retention, adult-age, and consent decisions
   recorded in the roadmap and likeness policy review.
10. Obtain or provide the required Six Labors ImageSharp 4.1.3 license for
    Release worker builds. Pass it to Docker BuildKit as the
    `sixlabors_license_key` secret and store it in the deployment secret store
    or CI secret manager; never commit a key or add a license file to the
    repository.

## Infrastructure as code

Create the following deployment files:

```text
azure.yaml
infra/
  main.bicep
  modules/
    container-registry.bicep
    container-apps-environment.bicep
    container-app-api.bicep
    container-app-worker.bicep
    key-vault.bicep
    log-analytics.bicep
    application-insights.bicep
    sql.bicep
    storage.bicep
    static-web-app.bicep
  scripts/
    configure-database.ps1
    configure-database.sh
    grant-app-identities.sql
```

Prefer Azure Verified Modules where a suitable module exists. Review every SQL
firewall rule by address range; do not accept a rule named "Azure Services"
without verifying that its range is only `0.0.0.0` to `0.0.0.0`.

### Infrastructure outputs

Bicep must emit the values consumed by hooks and deployment:

- SQL server and database names;
- API and worker identity names, principal IDs, and client IDs;
- Storage queue, blob, and container endpoint URIs;
- API hostname;
- Static Web App hostname;
- Key Vault name;
- Container Registry login server; and
- Application Insights connection string.

### Managed identity permissions

Grant only the permissions required by the existing service boundaries:

- **API**
  - SQL read/write through a custom database role;
  - Storage Queue Data Message Sender on the image-jobs queue;
  - Storage Blob Data Contributor for images and private portraits;
  - Storage Blob Delegator for user-delegation SAS issuance;
  - Key Vault Secrets User.
- **Worker**
  - SQL read/write through a custom database role;
  - Storage Queue Data Message Processor on the image-jobs queue;
  - Storage Queue Data Message Sender on the poison queue;
  - Storage Queue Data Reader for the Container Apps scale rule;
  - Storage Blob Data Contributor for images and private portraits;
  - Key Vault Secrets User.

Do not grant either workload `db_owner`, broad Key Vault administration, or
storage account keys.

## Database bootstrap and migration sequence

The database identity grant is a post-provision operation because the SQL
server, user database, and managed identities must all exist first.

Register a project-level `postprovision` hook in `azure.yaml` with
`continueOnError: false`. The hook:

1. reads infrastructure outputs from `azd env get-values`;
2. authenticates to the Azure SQL user database as the Entra administrator
   that provisioned the environment;
3. creates the API and worker external database users;
4. creates or updates a least-privilege application database role;
5. grants only the required permissions to both identities; and
6. applies committed EF Core migrations using an EF migration bundle or the
   same reviewable migration script path.

The grant and migration must target the user database, never `master`. The
deployment must stop on failure before application traffic is enabled.

For later releases, schema migrations are forward/backward compatible and run
before the new application revision. Do not rely on `DB_APPLY_MIGRATIONS=true`
for unattended production deployments.

## Application configuration

### Shared non-secret values

```text
ASPNETCORE_ENVIRONMENT=Production
JWT_ISSUER=https://<api-host>
JWT_AUDIENCE=https://<frontend-host>
CORS_ALLOWED_ORIGINS=https://<frontend-host>
AZURE_QUEUE_IMAGE_JOBS_NAME=hero-story-image-generation-jobs
AZURE_QUEUE_POISON_NAME=hero-story-image-generation-jobs-poison
AZURE_QUEUE_VISIBILITY_TIMEOUT_SECONDS=<greater-than-observed-provider-latency>
AZURE_QUEUE_POLL_INTERVAL_SECONDS=5
AZURE_QUEUE_MAX_DEQUEUE_COUNT=3
AZURE_BLOB_IMAGES_CONTAINER=hero-story-images
AZURE_BLOB_ASSETS_CONTAINER=hero-story-assets
AZURE_BLOB_PORTRAITS_CONTAINER=hero-story-portraits
AZURE_BLOB_SAS_EXPIRY_HOURS=1
```

### Key Vault-backed values

```text
JWT_SECRET
OPENAI_API_KEY
```

### Worker values

```text
IMAGE_STRATEGY=openai
OPENAI_IMAGE_MODEL=gpt-image-1
OPENAI_IMAGE_SIZE=1024x1024
OPENAI_IMAGE_QUALITY=auto
OPENAI_REQUEST_TIMEOUT_SECONDS=120
```

### Frontend build values

```text
VITE_API_BASE_URL=https://<api-host>/api
VITE_APP_TITLE=Hero Story
VITE_IMAGE_POLL_INTERVAL_MS=3000
VITE_DEV_AUTH_ENABLED=false
```

`DB_APPLY_MIGRATIONS`, development authentication, and development-storage
connection strings must be false or absent in the deployed environment.

## Deployment sequence

1. Validate the authenticated subscription, destination region, required Azure
   resource providers, and quota.
2. Build and test the repository with the existing solution and frontend CI
   commands.
3. Validate Bicep with `azd provision --preview` and inspect the full resource
   list and SQL firewall ranges.
4. Run `azd provision` to create identities, infrastructure, and application
   settings.
5. Run the project-level post-provision hook and confirm that the SQL users,
   least-privilege roles, and schema migration all succeeded.
6. Package and push versioned API and worker images to ACR.
7. Deploy the worker before sending any image jobs, then deploy the API.
8. Build the frontend against the deployed API URL and deploy it to Azure
   Static Web Apps.
9. Run the smoke and end-to-end verification suite.
10. Narrow temporary deployment-machine SQL access after database bootstrap.
11. Configure a custom domain, production TLS, alerting, and retention only
    after the environment is healthy.

Pin azd's deployment order in `azure.yaml` instead of depending on the
internal ordering of `azd up`.

## Verification

A green provisioning command is not evidence that the application works.
Verify all of the following:

1. `azd env get-values` contains the expected SQL, storage, identity, and host
   outputs.
2. `azd show` lists only resources owned by the Hero Story environment.
3. The SQL server has a named Entra administrator and no overly broad firewall
   rule.
4. Queries in the user database show both application identities as `EXTERNAL`
   principals in the custom application role.
5. The Key Vault contains the two required secret names, and neither secret
   appears in deployment output, repository files, or application logs.
6. The API liveness and readiness endpoints respond successfully, and
   Application Insights receives requests and dependency calls.
7. Registration, login, refresh, authorization, and owner-isolation requests
   succeed from the deployed frontend.
8. Creating a story produces and persists an opening turn. An eligible artwork
   job reaches the queue, the worker processes it once, and the API returns a
   working short-lived signed image URL.
9. Queue retries, duplicate delivery, poisoned jobs, and worker restart do not
   corrupt or duplicate generation state.
10. Portrait upload, consent, revocation, and deletion tests run only in an
    approved private evaluation environment.
11. No Production route exposes development login, Swagger, raw exceptions,
    stack traces, prompts, portrait bytes, or provider secrets.

## CI/CD

Extend the existing CI workflow after the manual deployment succeeds:

- keep build, type-check, test, and frontend production-build jobs;
- validate Bicep and publish deployment artifacts;
- use GitHub Actions OIDC with a deployment identity instead of a client
  secret;
- configure an environment-protection approval for production;
- run database migration and infrastructure checks before application rollout;
- deploy API and worker revisions together; and
- run smoke tests after frontend publication.

The pipeline identity must be the Azure SQL Entra administrator for migration
and grant operations. A federated deployment identity cannot inherit database
administrator permission merely by receiving Azure RBAC at the resource group.

## Cost controls

The `dev` baseline should minimize fixed cost:

- Static Web Apps on an eligible free tier;
- Container Apps consumption with the worker scaled to zero when the queue is
  empty;
- one small always-on API replica for predictable smoke testing;
- Azure SQL serverless with auto-pause;
- Container Registry `Basic`;
- one Log Analytics workspace with a short `dev` retention period;
- no Private Link or NAT Gateway in the first private-development pass; and
- Azure budgets and cost alerts on the Hero Story resource group.

Production should replace assumptions with measured load, add zone and backup
requirements, and review Private Link, WAF, egress control, alerting retention,
and custom-domain DNS.

## Rollback and recovery

- Keep immutable container image tags and Container Apps revisions.
- Roll application traffic back to the previous healthy API revision when a
  release fails.
- Pause the worker before schema rollback or a deploy that is incompatible with
  the previous code.
- Restore Azure SQL through point-in-time restore and validate the restored
  database against the application version that owns it.
- Exercise blob deletion and queue poison-replay procedures without reusing
  sensitive payloads in logs.
- Treat `azd down --force --purge` as destructive; it removes databases and
  soft-deleted resources and is not a rollback command.

## Production release gates

Do not expose the application as generally available until these gates are
closed:

- privacy approval for likeness preview and consent wording;
- verified OpenAI model/account operation, retention, and deletion behavior;
- approved age-verification and adult-evaluation workflow;
- data retention, export, and backup-expiry policy;
- content-rating, mature-theme, irreversible-outcome, sharing, and publishing
  decisions;
- measured load, cost, backup, restore, disaster-recovery, and alerting
  requirements; and
- security review of identity, SQL roles, storage access, CORS, headers, and
  CI/CD federation.

## Recommended first slice

The first implementation slice should produce a repeatable `dev` deployment,
not a production launch:

1. add container and health-check support;
2. add managed-identity-aware SQL, queue, and blob clients;
3. create Bicep and `azure.yaml`;
4. add the post-provision database grant and migration hook;
5. deploy the three runtime services;
6. prove the full story-to-artwork path;
7. document deployment commands and measured costs; and
8. stop for privacy and production-readiness review before external launch.
