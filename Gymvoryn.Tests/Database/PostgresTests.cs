using Gymvoryn.Application.Exceptions;
using Gymvoryn.Domain.Organizations;
using Gymvoryn.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using static Gymvoryn.Tests.Database.PostgresFixture;

namespace Gymvoryn.Tests.Database;

public sealed partial class PostgresTests(PostgresFixture fixture) : IClassFixture<PostgresFixture>
{
    private Guid A => fixture.A.Id;
    private Guid B => fixture.B.Id;

    private static async Task Rejected(string state, Func<Task> operation)
    {
        var error = await Record.ExceptionAsync(operation);
        Assert.NotNull(error);
        Assert.Equal(state, Assert.IsType<PostgresException>(error.GetBaseException()).SqlState);
    }

    [PostgresFact]
    public async Task BothRuntimeRolesPassReadinessAfterProvisioning()
    {
        await using var cloud = new ServiceCollection().AddCloudStore(Connection(false)).BuildServiceProvider();
        await using var local = new ServiceCollection().AddLocalStore(Connection(true)).BuildServiceProvider();
        await using var cloudScope = cloud.CreateAsyncScope();
        await using var localScope = local.CreateAsyncScope();
        Assert.True(await Registration.IsReadyAsync<CloudDbContext>(cloudScope.ServiceProvider, default));
        Assert.True(await Registration.IsReadyAsync<LocalDbContext>(localScope.ServiceProvider, default));
    }

    [PostgresFact]
    public async Task BothStoresMaterializeOperationalParentGraphs()
    {
        foreach (var local in new[] { false, true })
        {
            await using var db = Create(A, local);
            await db.ExecuteAsync(async ct =>
            {
                var installation = await db.Installations.SingleAsync(ct);
                Assert.True(installation.IsOperational);
                Assert.Equal(A, installation.TenantId);
                Assert.Equal(local ? fixture.LocalOrigin : fixture.Origin, installation.Id);
                Assert.Equal("PKR", (await db.Tenants.SingleAsync(ct)).Details.Currency);
            });
        }
    }

    [PostgresFact]
    public async Task RegistryAndBranchCodesHaveDifferentUniquenessScopes()
    {
        await using var source = NpgsqlDataSource.Create(Connection(false, "REGISTRY"));
        var duplicate = new Tenant(fixture.A.Code.ToLowerInvariant(), fixture.A.Details);
        Assert.False(await new PlatformRegistry(source).TryRegisterAsync(duplicate, default));
        await using var db = Create(A);
        await Rejected("23505", () => AddBranch(db, "main"));
        await using var other = Create(B);
        await other.ExecuteAsync(async ct => Assert.True(await other.Branches.AnyAsync(x => x.Code == "MAIN", ct)));
    }

    [PostgresFact]
    public async Task PooledConnectionLosesScopeOnCommitAndRollback()
    {
        int? pid = null;
        foreach (var owner in new[] { A, B })
        {
            await using var db = Create(owner);
            await db.ExecuteAsync(async ct =>
            {
                var current = await db.Database.SqlQueryRaw<int>("SELECT pg_backend_pid() AS \"Value\"").SingleAsync(ct);
                pid ??= current;
                Assert.Equal(pid, current);
                Assert.Equal(owner, (await db.Tenants.IgnoreQueryFilters().SingleAsync(ct)).Id);
                Assert.False(await db.Branches.IgnoreQueryFilters().AnyAsync(x => x.TenantId != owner, ct));
            });
            await Assert.ThrowsAsync<InvalidOperationException>(() =>
                db.ExecuteAsync(_ => throw new InvalidOperationException("Rollback")));
            await using var conn = new NpgsqlConnection(Connection(false));
            await conn.OpenAsync();
            Assert.Equal(pid, conn.ProcessID);
            await using var cmd = new NpgsqlCommand("""SELECT count(*) FROM "Tenants" """, conn);
            Assert.Equal(0L, await cmd.ExecuteScalarAsync());
        }
    }

    [PostgresFact]
    public async Task MissingScopeAndCrossTenantSqlFailClosed()
    {
        const string insert = """
            INSERT INTO "Branches" ("Id","TenantId","Code","Name","Address","Status","CreatedAtUtc","Version")
            VALUES (gen_random_uuid(),$1,'OTHER','Other','Address',1,now(),1)
            """;
        await Rejected("42501", () => Sql(Connection(false), insert, A));
        await using var db = Create(A);
        await db.ExecuteAsync(async ct =>
        {
            var affected = await db.Database.ExecuteSqlInterpolatedAsync($"""
                UPDATE "Branches" SET "Status"=2,"Version"="Version"+1,"UpdatedAtUtc"=now() WHERE "TenantId"={B}
                """, ct);
            Assert.Equal(0, affected);
        });
        await Rejected("42501", () => db.ExecuteAsync(ct =>
            db.Database.ExecuteSqlInterpolatedAsync($"""
                INSERT INTO "Branches" ("Id","TenantId","Code","Name","Address","Status","CreatedAtUtc","Version")
                VALUES (gen_random_uuid(),{B},'OTHER','Other','Address',1,now(),1)
                """, ct)));
        await using var next = Create(A);
        await Rejected("42501", () => next.ExecuteAsync(ct =>
            next.Database.ExecuteSqlInterpolatedAsync($"DELETE FROM \"Branches\" WHERE \"TenantId\"={B}", ct)));
    }

    [PostgresFact]
    public async Task RequiredFieldsAndCompositeRelationshipsAreEnforced()
    {
        await using var db = Create(A);
        await Rejected("23502", () => db.ExecuteAsync(ct => db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO "Branches" ("Id","TenantId","Code","Name","Address","Status","CreatedAtUtc","Version")
            VALUES (gen_random_uuid(),{A},'BAD',NULL,'Address',1,now(),1)
            """, ct)));
        await using var other = Create(B);
        var branch = await AddBranch(other);
        await Rejected("23503", () => Sql(Connection(false, "REGISTRY"), """
            INSERT INTO "Installations" ("Id","TenantId","BranchId","Name","Status","Version","CreatedAtUtc")
            VALUES (gen_random_uuid(),$1,$2,'Test',1,1,now())
            """, A, branch.Id));
    }

    [PostgresFact]
    public async Task LocalBindingCannotBeReplacedOrBypassed()
    {
        await using var wrong = Create(B, true);
        await Assert.ThrowsAsync<ForbiddenException>(() => wrong.ExecuteAsync(_ => Task.CompletedTask));
        await Rejected("42501", () => Sql(Connection(true), "UPDATE local_binding SET tenant_id=$1", B));
        await Rejected("23505", () => Sql(Connection(true, "REGISTRY"),
            "INSERT INTO local_binding(tenant_id,installation_id) VALUES ($1,$2)", B, Guid.NewGuid()));
        await Rejected("23503", () => Sql(Connection(true, "REGISTRY"), """
            INSERT INTO "Tenants" SELECT $1,'OTHER',1,'gym@example.org','PKR','Other','UTC',now(),NULL,1
            """, B));
        await using var db = Create(A, true);
        await db.ExecuteAsync(async ct =>
        {
            await db.Database.ExecuteSqlInterpolatedAsync($"SELECT set_config('gym.tenant_id',{B.ToString()},true)", ct);
            Assert.Empty(await db.Tenants.IgnoreQueryFilters().ToListAsync(ct));
        });
    }

    [PostgresFact]
    public async Task ChangedOwnerAndTrackedDeletesAreRejected()
    {
        await using var db = Create(A);
        await Assert.ThrowsAsync<InvalidOperationException>(() => db.ExecuteAsync(async ct =>
        {
            var branch = await db.Branches.FirstAsync(x => x.Code == "MAIN", ct);
            db.Entry(branch).Property(x => x.TenantId).CurrentValue = B;
            await db.SaveChangesAsync(ct);
        }));
        await using var next = Create(A);
        await Assert.ThrowsAsync<ForbiddenException>(() => next.ExecuteAsync(async ct =>
        {
            next.Branches.Remove(await next.Branches.SingleAsync(x => x.Code == "MAIN", ct));
            await next.SaveChangesAsync(ct);
        }));
    }

    [PostgresFact]
    public async Task StaleVersionFailsInsteadOfOverwriting()
    {
        await using var first = Create(A);
        var branch = await AddBranch(first);
        await using var second = Create(A);
        await second.ExecuteAsync(async ct =>
        {
            var copy = await second.Branches.SingleAsync(x => x.Id == branch.Id, ct);
            copy.Suspend();
            await second.SaveChangesAsync(ct);
        });
        branch.Suspend();
        await Assert.ThrowsAsync<ConcurrencyConflictException>(() => first.SaveChangesAsync());
    }

    private OutboxMessage Message(Branch branch, Guid operation) => new()
    {
        TenantId = A, OperationId = operation, EntityId = branch.Id, Kind = ResourceKind.Branch,
        OriginInstallationId = fixture.Origin, EntityVersion = branch.Version
    };

    [PostgresFact]
    public async Task OutboxCommitAndFailureAreAtomic()
    {
        var operation = Guid.NewGuid();
        await using var db = Create(A);
        await db.ExecuteAsync(async ct =>
        {
            var branch = (await db.Tenants.SingleAsync(ct)).OpenBranch("Test", "Address", "COMMIT");
            db.Add(branch);
            db.Add(Message(branch, operation));
            await db.SaveChangesAsync(ct);
        });
        await using var next = Create(A);
        await Rejected("23505", () => next.ExecuteAsync(async ct =>
        {
            var branch = (await next.Tenants.SingleAsync(ct)).OpenBranch("Test", "Address", "ROLLBACK");
            next.Add(branch);
            await next.SaveChangesAsync(ct);
            next.Add(Message(branch, operation));
            await next.SaveChangesAsync(ct);
        }));
        await using var read = Create(A);
        await read.ExecuteAsync(async ct =>
        {
            var id = (await read.Outbox.SingleAsync(x => x.OperationId == operation, ct)).EntityId;
            Assert.True(await read.Branches.AnyAsync(x => x.Code == "COMMIT" && x.Id == id, ct));
            Assert.False(await read.Branches.AnyAsync(x => x.Code == "ROLLBACK", ct));
        });
    }

    [PostgresFact]
    public async Task InboxRejectsReplaysAndForeignOrigins()
    {
        var operation = Guid.NewGuid();
        async Task Insert(Guid origin)
        {
            await using var db = Create(A);
            db.Add(new InboxMessage
            {
                TenantId = A, OperationId = operation, OriginInstallationId = origin,
                Kind = ResourceKind.Tenant, EntityId = A, EntityVersion = 1
            });
            await db.SaveChangesAsync();
        }
        await Rejected("23503", () => Insert(fixture.OtherOrigin));
        await Insert(fixture.Origin);
        await Rejected("23505", () => Insert(fixture.Origin));
    }

    [PostgresFact]
    public async Task MismatchedWritesAndForeignEntityReferencesAreRejected()
    {
        await using var db = Create(A);
        await Assert.ThrowsAsync<ForbiddenException>(() => db.ExecuteAsync(async ct =>
        {
            db.Checkpoints.Add(new SyncCheckpoint { TenantId = B, InstallationId = fixture.OtherOrigin });
            await db.SaveChangesAsync(ct);
        }));
        await using var other = Create(B);
        var foreign = await AddBranch(other);
        await using var next = Create(A);
        next.Outbox.Add(Message(foreign, Guid.NewGuid()));
        await Rejected("23503", () => next.SaveChangesAsync());
    }

    [PostgresFact]
    public async Task RuntimeAuditIsAppendOnly()
    {
        await using var db = Create(A);
        var audit = new AuditEvent
        {
            TenantId = A, ActorId = Guid.NewGuid(), EntityId = A, Kind = ResourceKind.Tenant,
            Action = AuditAction.Created, Outcome = AuditOutcome.Allowed, CorrelationId = Guid.NewGuid()
        };
        db.Add(audit);
        await db.SaveChangesAsync();
        await db.ExecuteAsync(async ct => Assert.True(await db.Audit.AnyAsync(x => x.Id == audit.Id, ct)));
        await Rejected("42501", () => db.ExecuteAsync(ct =>
            db.Database.ExecuteSqlRawAsync("""UPDATE "Audit" SET "Outcome"=2""", ct)));
        await using var other = Create(A);
        await Rejected("42501", () => other.ExecuteAsync(ct =>
            other.Database.ExecuteSqlRawAsync("""DELETE FROM "Audit" """, ct)));
    }
}
