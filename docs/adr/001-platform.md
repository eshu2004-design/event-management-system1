# ADR 001 · Foundation platform

**Decision.** Use .NET 10, ASP.NET Core Identity, EF Core and SQL Server. Serve the versioned API and future Angular frontend from the same host. The supplied roadmap places the Angular application in Phase 3. The current browser page exercises the real HTTP API for the Phase 1 review.

**Boundaries.** Domain owns event state and seat invariants. Application defines role names, validated input contracts and the reset-mail port. Infrastructure maps Identity, sessions and event data. API composes services, enforces policies and translates results to HTTP.

**Identity.** Public registration assigns Participant in a transaction. Privileged accounts come from environment settings. Access tokens expire in 15 minutes. Refresh tokens expire in seven days, are stored as SHA-256 hashes and are replaced transactionally. Password changes and resets invalidate prior security stamps. Sign-out revokes the submitted refresh session. Its existing access JWT expires normally.

**Persistence.** SQL Server migrations are authoritative for deployment. A separate SQLite development path gives the presenter a persistent local account demo without installing Docker. SQLite uses EnsureCreated and cannot validate SQL Server rowversion or migration behaviour. CI repeats the account journey against a fresh SQL Server instance.

**Later booking work.** The schema already enforces one active booking per event and user, and bounds the stored confirmed count. Phase 2 must reserve seats and add bookings in one database transaction, then exercise concurrent requests.

## References

- [Microsoft · JWT bearer validation](https://learn.microsoft.com/aspnet/core/security/authentication/configure-jwt-bearer-authentication?view=aspnetcore-10.0)
- [Microsoft · Identity configuration](https://learn.microsoft.com/aspnet/core/security/authentication/identity-configuration?view=aspnetcore-10.0)
- [Microsoft · ASP.NET Core health checks](https://learn.microsoft.com/aspnet/core/host-and-deploy/health-checks?view=aspnetcore-10.0)
- [Microsoft · Applying EF Core migrations](https://learn.microsoft.com/ef/core/managing-schemas/migrations/applying)
- [GitHub · OpenID Connect with Azure](https://docs.github.com/en/actions/security-for-github-actions/security-hardening-your-deployments/configuring-openid-connect-in-azure)
