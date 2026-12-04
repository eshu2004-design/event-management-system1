# Venueflow · Event Management System
 
[Open Venueflow on Azure](https://venueflow-b532aerqu3t5e.azurewebsites.net/)

Choose **Try demo** for isolated Participant, Organiser and Super Admin sessions. **Sign up** creates a real participant. The capstone runs on a single free Linux instance in Central India with Production authentication and SQLite under /home. Use synthetic data for evaluation. For shared production workloads use SQL Server and configure backups. Password recovery requires a verified SMTP sender.

Every main push runs CI and packages the tested build. Automatic publishing requires a main-branch Azure federated identity scoped to this app and the repository variables AZURE_CLIENT_ID, AZURE_TENANT_ID and AZURE_SUBSCRIPTION_ID. Without a client ID the deploy job is skipped. The separate manual deployment workflow below uses the azure environment.

Individual Wipro COE capstone for XYZ Events Pvt Ltd. Angular client, ASP.NET Core 10 API, Identity with JWT sessions, EF Core and SQL Server. The local SQLite mode lets you demonstrate all roles without Docker.

## Run the demo on Windows

Extract the ZIP to a normal folder and double-click **Start-Demo.cmd**. Keep the terminal open. On the first run the launcher restores dependencies and uses Windows Package Manager to install the .NET 10 SDK if needed. Open **http://localhost:5080** if the browser does not open automatically. Choose **View event** to see details or **Sign in** to book. Press Ctrl+C in the terminal to stop.

On macOS or Linux with .NET 10 installed, run from the extracted directory:

```sh
ASPNETCORE_ENVIRONMENT=Development dotnet run --project src/Ems.Api --no-launch-profile --urls http://localhost:5080
```

### Demonstrate all three roles

1. The Windows launcher opens the Angular event calendar with nine sample events. It prints local organiser and admin credentials in the terminal and protects them with your Windows account. Use a new participant account for booking.
2. As **Participant**, open **Sign in → Create account**, register, then select **View event → Reserve a seat**. **My bookings** shows the reservation, cancellation control and booking updates.
3. Sign in as **Organiser**. In **Event studio**, create a draft with capacity 1, enable its waitlist, and publish it. Choose a start more than 24 hours away to demonstrate cancellation.
4. Book from two participant accounts. The second account joins the waitlist. Cancel the first booking and verify the second participant is promoted.
5. In the organiser's roster, mark the confirmed participant present. Open **Reports** to see the count and download CSV.
6. As **SuperAdmin**, open **Accounts** to change participant/organiser roles. The admin can also manage all events and export global reports.

The original eight-step account demo is available at /demo.html in local development. Its recording is in docs/Phase-1-demo.mp4.

## SQL Server and local mail

Install Docker with Linux containers. In this folder create a local untracked .env file with the single line EMS_SQL_PASSWORD= followed by a newly generated strong password (at least 16 characters, upper/lowercase, number and punctuation; avoid semicolons, quotes and dollar signs for Compose interpolation). Run:

```sh
docker compose up --build --wait
```

The API on http://localhost:5080 now applies the initial SQL Server migration. Mailpit displays reset messages at http://localhost:8025. Stop the standalone demo first so port 5080 is free. Stop this stack with `docker compose down`. Data is retained in the named SQL volume.

### Privileged demo accounts

Set **Seed__SuperAdmin__Email** and **Seed__SuperAdmin__Password** before launching the standalone API. Use **Seed__Organiser__Email** and **Seed__Organiser__Password** for the organiser. Use fresh addresses and unique strong passwords. Each is created once at startup. Log in and call the matching /api/v1/admin/access or /api/v1/organiser/access route. Public registration always assigns Participant.

## Verification from this build

All 11 Release tests passed on the local stack. Both integration tests also passed against fresh SQL Server 2022 databases. Fifty concurrent requests for a ten-seat event produced ten confirmed bookings and forty waitlist entries. The test also checks duplicate rejection, cross-account ownership, promotion, capacity changes, attendance and cancellation history. The browser walkthrough exercises Angular registration, booking, organiser attendance and reports, and admin accounts. The [live acceptance test](https://github.com/eshu2004-design/event-management-system1/actions/runs/47397023172) passed registration, login, role restrictions, booking, duplicate rejection, cancellation history and logout. It leaves a synthetic account and cancelled booking.

## Build and verify

```sh
dotnet restore
dotnet build -c Release --no-restore
dotnet test -c Release --no-build
dotnet tool restore
dotnet ef migrations script --idempotent --configuration Release --no-build -p src/Ems.Infrastructure -s src/Ems.Api
```

The tests cover lifecycle and capacity, input validation and the account journey. CI also runs the integration test with EMS_TEST_SQL pointing to a fresh SQL Server database. The local demo uses a separate SQLite database. Its JWT signing key changes on restart unless Jwt__Key is configured. Never expose Development mode publicly. Reset codes appear in local console output only when SMTP is absent in Development.

## Development and delivery

The Angular source lives in web/src. The compiled bundle is checked in so the Windows launcher needs only .NET. After frontend edits, run `npm ci` and `npm run build` from web. CI recompiles the frontend, builds the .NET solution, runs its tests, and repeats integration tests on SQL Server.

The public project is [eshu2004-design/event-management-system1](https://github.com/eshu2004-design/event-management-system1). The deployment workflow is manually dispatched after Azure is configured.

**Azure Phase 0.** Using Azure CLI, sign in with `az login` and select your intended subscription. Run `python scripts/azure_setup.py --region REGION --amount MONTHLY_BUDGET --email ALERT_ADDRESS`. Use the region, currency amount and inbox you intend. The script creates rg-xyz-events and a budget notification at 80%. A budget sends alerts and does not cap charges.

**Deployment.** A manual GitHub Actions workflow is included for an existing compatible Linux App Service and Azure SQL database. Configure .NET 10, HTTPS Only, production mode, ConnectionStrings__SqlServer, Jwt__Key (random key of at least 32 bytes), SMTP settings and seed credentials as App Service settings. The database identity needs migration privileges for this foundation. Configure an Azure federated credential for the repository's azure environment, assign scoped deployment access, and set AZURE_CLIENT_ID, AZURE_TENANT_ID, AZURE_SUBSCRIPTION_ID and AZURE_WEBAPP_NAME as GitHub environment variables. Dispatch **Deploy Event Management System** on main. The workflow tests, publishes and checks the live /health endpoint. Confirm the free offer and spending settings in your own subscription before provisioning paid resources.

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

Watch the [full application walkthrough](docs/Event-management-demo.mp4) or the [original account demo](docs/Phase-1-demo.mp4). The optional **scripts/install-tools.ps1** installs the wider Phase 0 Windows developer toolchain. The demo launcher handles its own smaller set of prerequisites.
