using System.Text.Json;
using Gymvoryn.Application;
using Gymvoryn.Application.Exceptions;
using Gymvoryn.Application.Interfaces;
using Gymvoryn.Application.Security;
using Gymvoryn.Application.Services;
using Gymvoryn.Application.Validators;
using Gymvoryn.Domain.Organizations;
using Gymvoryn.Shared;
using Microsoft.Extensions.DependencyInjection;

namespace Gymvoryn.Tests.Unit;

public sealed class FoundationTests
{
    private sealed record Context(Guid? TenantId) : ITenantContext;

    [Fact]
    public void AbsentNullAndEmptyContextsDenyAccess()
    {
        Assert.Throws<MissingTenantException>(() => new TenantGuard().RequireTenantId());
        Assert.Throws<MissingTenantException>(() => new TenantGuard(new Context(null)).RequireTenantId());
        Assert.Throws<MissingTenantException>(() =>
            new TenantGuard(new Context(Guid.Empty)).RequireOwnership(Guid.Empty));
    }

    [Fact]
    public void OwnershipRequiresAnExactMatch()
    {
        var id = Guid.NewGuid();
        var guard = new TenantGuard(new Context(id));
        Assert.Equal(id, guard.RequireTenantId());
        guard.RequireOwnership(id);
        Assert.Throws<ForbiddenException>(() => guard.RequireOwnership(Guid.NewGuid()));
    }

    [Fact]
    public void RegistrationIsIdempotentAndDoesNotSupplyAnIdentity()
    {
        var services = new ServiceCollection().AddGymvorynApplication().AddGymvorynApplication();
        Assert.Equal(ServiceLifetime.Scoped, Assert.Single(services, s => s.ServiceType == typeof(TenantGuard)).Lifetime);
        Assert.Equal(ServiceLifetime.Singleton, Assert.Single(services, s => s.ServiceType == typeof(TimeProvider)).Lifetime);
        Assert.DoesNotContain(services, s => s.ServiceType == typeof(ITenantContext) ||
            s.ServiceType == typeof(IUserContext) || s.ServiceType == typeof(ICurrentUser));
    }

    [Fact]
    public void UpdateChecksOwnershipBeforeDisclosingVersionConflicts()
    {
        var tenant = new Tenant("gym", new GymDetails("Gym", "info@example.org"));
        var branch = tenant.OpenBranch("North", "Main Road");
        var guard = new TenantGuard(new Context(tenant.Id));
        var other = new TenantGuard(new Context(Guid.NewGuid()));
        guard.RequireForUpdate(branch, 1);
        branch.Suspend();
        Assert.Throws<ForbiddenException>(() => other.RequireForUpdate(branch, 1));
        Assert.Throws<ConcurrencyConflictException>(() => guard.RequireForUpdate(branch, 1));
        guard.RequireForUpdate(branch, 2);
    }

    [Fact]
    public void ProvisioningRequiresExplicitOptIn()
    {
        var services = new ServiceCollection().AddGymvorynApplication();
        Assert.DoesNotContain(services, s => s.ServiceType == typeof(TenantRegistration));
        services.AddTenantProvisioning();
        Assert.Equal(ServiceLifetime.Scoped,
            Assert.Single(services, s => s.ServiceType == typeof(TenantRegistration)).Lifetime);
    }

    private sealed class Registry(bool permitted) : ITenantRegistry, ITenantProvisioningPolicy
    {
        public HashSet<string> Codes { get; } = [];
        public Task<bool> CanRegisterAsync(CancellationToken cancellationToken) => Task.FromResult(permitted);
        public Task<bool> TryRegisterAsync(Tenant tenant, CancellationToken cancellationToken) =>
            Task.FromResult(Codes.Add(tenant.Code));
    }

    [Fact]
    public async Task ProvisioningChecksPolicyBeforeWritingAndRejectsCanonicalDuplicates()
    {
        var details = new GymDetails("Gym", "gym@example.org");
        var denied = new Registry(false);
        await Assert.ThrowsAsync<ForbiddenException>(() =>
            new TenantRegistration(denied, denied).RegisterAsync("gym", details));
        Assert.Empty(denied.Codes);
        var store = new Registry(true);
        var service = new TenantRegistration(store, store);
        var tenant = await service.RegisterAsync("gym", details);
        Assert.Equal("GYM", tenant.Code);
        await Assert.ThrowsAsync<BusinessRuleViolationException>(() => service.RegisterAsync(" GYM ", details));
        Assert.Single(store.Codes);
    }

    [Fact]
    public void ResultsEnforceExclusiveStates()
    {
        Assert.True(Result.Success().IsSuccess);
        Assert.Null(Result.Success().Error);
        Assert.False(Result.Failure(Error.Forbidden).IsSuccess);
        Assert.Throws<ArgumentNullException>(() => Result.Failure(null!));
        var success = Result<int>.Success(0);
        Assert.True(success.IsSuccess);
        Assert.Equal(0, success.Value);
        Assert.Null(success.Error);
        var failure = Result<int>.Failure(Error.NotFound);
        Assert.False(failure.IsSuccess);
        Assert.Same(Error.NotFound, failure.Error);
        Assert.Throws<InvalidOperationException>(() => failure.Value);
        Assert.Throws<ArgumentNullException>(() => Result<int>.Failure(null!));
        Assert.Throws<ArgumentNullException>(() => Result<string>.Success(null!));
    }

    [Theory]
    [InlineData(0, 1)]
    [InlineData(-1, 1)]
    [InlineData(1, 0)]
    [InlineData(1, 101)]
    [InlineData(int.MaxValue, 2)]
    public void InvalidPageBoundsAreRejected(int page, int size) =>
        Assert.Throws<ArgumentOutOfRangeException>(() => new PaginationRequest(page, size));

    [Fact]
    public void PagesHaveConsistentTotalsAndImmutableSnapshots()
    {
        Assert.Equal(25, new PaginationRequest().PageSize);
        Assert.Equal(0, new PaginatedResult<int>([], new(), 0).TotalPages);
        var items = new[] { 3 };
        var page = new PaginatedResult<int>(items, new(2, 2), 3);
        items[0] = 42;
        Assert.Equal(3, Assert.Single(page.Items));
        Assert.Equal(2, page.Request.Offset);
        Assert.Equal(2, page.TotalPages);
        Assert.Equal(int.MaxValue, new PaginatedResult<int>([1], new(int.MaxValue, 1), int.MaxValue).TotalPages);
        Assert.Empty(new PaginatedResult<int>([], new(2, 100), 1).Items);
        Assert.Throws<ArgumentException>(() => new PaginatedResult<int>([1, 2], new(1, 1), 2));
        Assert.Throws<ArgumentOutOfRangeException>(() => new PaginatedResult<int>([], new(), -1));
    }

    private sealed class NameValidator : IValidator<string>
    {
        public IEnumerable<ValidationError> Validate(string input) =>
            string.IsNullOrWhiteSpace(input) ? [new("name")] : [];
    }

    [Fact]
    public void ValidationReportsOnlySchemaFields()
    {
        var validator = new NameValidator();
        validator.ValidateAndThrow("Example");
        var failure = Assert.Throws<ValidationFailureException>(() => validator.ValidateAndThrow(" "));
        var problem = new ApiProblem(failure.Error, failure.Errors);
        Assert.Equal(400, problem.Status);
        Assert.Equal("name", Assert.Single(problem.Errors).Field);
        Assert.Throws<ArgumentException>(() => new ValidationError("invalid field"));
        Assert.Throws<ArgumentException>(() => new ValidationFailureException([]));
        Assert.Throws<ArgumentException>(() => new ApiProblem(Error.NotFound, failure.Errors));
    }

    [Fact]
    public void ProblemContractsUseStableStatusAndSafeDetails()
    {
        (Error Error, int Status)[] cases = [
            (new MissingTenantException().Error, 403), (new ForbiddenException().Error, 403),
            (new ResourceNotFoundException().Error, 404), (new ConcurrencyConflictException().Error, 409),
            (new BusinessRuleViolationException().Error, 409), (Error.Unexpected, 500)];
        foreach (var (error, status) in cases)
        {
            var json = JsonSerializer.SerializeToElement(new ApiProblem(error));
            Assert.Equal(status, json.GetProperty("status").GetInt32());
            Assert.Equal(error.Code, json.GetProperty("code").GetString());
            Assert.Equal(error.Message, json.GetProperty("detail").GetString());
            Assert.False(json.TryGetProperty("stackTrace", out _));
        }
    }
}
