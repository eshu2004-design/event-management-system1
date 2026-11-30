# XYZ Events · Event Management System

Individual Wipro COE .NET capstone. Phase 0 sets up delivery. Phase 1 delivers account registration, secure sign-in, three role policies, profile changes, reset mail, session rotation and the SQL Server schema.

## Run the demo on Windows

Extract the ZIP to a normal folder and double-click **Start-Demo.cmd**. Keep the terminal open. On the first run the launcher restores dependencies and uses Windows Package Manager to install the .NET 10 SDK if needed. Open **http://localhost:5080** if the browser does not open automatically. Choose **Run participant demo**. Each row shows the actual API response. Press Ctrl+C in the terminal to stop.

On macOS or Linux with .NET 10 installed, run from the extracted directory:

```sh
ASPNETCORE_ENVIRONMENT=Development dotnet run --project src/Ems.Api --no-launch-profile --urls http://localhost:5080
```

### Two-minute mentor walkthrough

1. Run the participant demo. Registration returns 201. Login, profile read and profile update succeed.
2. Point to the admin request returning **403**. The user has a valid token but lacks the SuperAdmin role.
3. Follow refresh, logout and the rejected refresh attempt. The final **401** proves the session cannot renew.
4. Open **API explorer** to try custom inputs. Register and login via /api/v1/auth, then paste only the accessToken in **Authorize**. Try GET /api/v1/me and GET /api/v1/admin/access.
5. For password reset, call forgot-password, find the code in the local console (or Mailpit with Docker), and submit it with email and newPassword to reset-password. Sign in with the new password.

## SQL Server and local mail

Install Docker with Linux containers. In this folder create a local untracked .env file with the single line EMS_SQL_PASSWORD= followed by a newly generated strong password (at least 16 characters, upper/lowercase, number and punctuation; avoid semicolons, quotes and dollar signs for Compose interpolation). Run:

```sh
docker compose up --build --wait
```

The API on http://localhost:5080 now applies the initial SQL Server migration. Mailpit displays reset messages at http://localhost:8025. Stop the standalone demo first so port 5080 is free. Stop this stack with `docker compose down`. Data is retained in the named SQL volume.

### Privileged demo accounts

Set **Seed__SuperAdmin__Email** and **Seed__SuperAdmin__Password** before launching the standalone API. Use **Seed__Organiser__Email** and **Seed__Organiser__Password** for the organiser. Use fresh addresses and unique strong passwords. Each is created once at startup. Log in and call the matching /api/v1/admin/access or /api/v1/organiser/access route. Public registration always assigns Participant.

## Verification from this build

The Release solution compiled without warnings or errors. All ten tests passed. The account integration test also passed against a fresh SQL Server 2022 database created by the included EF migration. It exercised seeded admin and organiser access, participant role denial, token replay rejection, profile editing and password reset. The eight-step live browser demo passed against the SQLite development database. GitHub-hosted checks and an Azure-hosted smoke test require connected accounts.

## Build and verify

```sh
dotnet restore
dotnet build -c Release --no-restore
dotnet test -c Release --no-build
dotnet tool restore
dotnet ef migrations script --idempotent --configuration Release --no-build -p src/Ems.Infrastructure -s src/Ems.Api
```

The tests cover lifecycle and capacity, input validation and the account journey. CI also runs the integration test with EMS_TEST_SQL pointing to a fresh SQL Server database. The local demo uses a separate SQLite database. Its JWT signing key changes on restart unless Jwt__Key is configured. Never expose Development mode publicly. Reset codes appear in local console output only when SMTP is absent in Development.

## Publish to your own accounts

**GitHub.** Install Git, GitHub CLI and Python 3, configure your own Git author identity, then run `gh auth login` and `gh auth refresh -s project,workflow`. From this folder run `python scripts/github_setup.py`. It creates a private repository named event-management-system, pushes main and develop, creates four milestones, five labels and all 39 roadmap issues, populates the project board and requests repository protection. Private repository plan limits can affect protection and secret scanning. To demonstrate PR checks, create a feature branch and open a pull request against main. Review its verify check before merging.

**Azure Phase 0.** Using Azure CLI, sign in with `az login` and select your intended subscription. Run `python scripts/azure_setup.py --region REGION --amount MONTHLY_BUDGET --email ALERT_ADDRESS`. Use the region, currency amount and inbox you intend. The script creates rg-xyz-events and a budget notification at 80%. A budget sends alerts and does not cap charges.

**Deployment.** Phase 4 owns the public deployment. A manual GitHub Actions workflow is included for an existing compatible Linux App Service and Azure SQL database. Configure .NET 10, HTTPS Only, production mode, ConnectionStrings__SqlServer, Jwt__Key (random key of at least 32 bytes), SMTP settings and seed credentials as App Service settings. The database identity needs migration privileges for this foundation. Configure an Azure federated credential for the repository's azure environment, assign scoped deployment access, and set AZURE_CLIENT_ID, AZURE_TENANT_ID, AZURE_SUBSCRIPTION_ID and AZURE_WEBAPP_NAME as GitHub environment variables. Dispatch **Deploy approved foundation** on main. The workflow tests, publishes and checks the live /health endpoint. Confirm the free offer and spending settings in your own subscription before provisioning paid resources.

## Roadmap

| Phase | Milestone |
| --- | --- |
| 0 | Toolchain, GitHub planning, Azure group and budget, architecture decision |
| 1 | API, schema, accounts, role checks, profile and reset demo |
| 2 | Event and booking endpoints, capacity under concurrency, waitlist, attendance and reports |
| 3 | Angular experiences for participants, organisers and admins |
| 4 | Live Azure release, monitoring and final demonstration |

[Platform decisions](docs/adr/001-platform.md) · [Database diagram](docs/erd.png) · [Roadmap issues](docs/backlog.json)

## Preview and workstation setup

Open **docs/Phase-1-demo.mp4** for a 12-second recording of the verified browser journey. The optional **scripts/install-tools.ps1** installs the wider Phase 0 Windows developer toolchain. The demo launcher handles its own smaller set of prerequisites.
