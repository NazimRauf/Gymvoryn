using Gymvoryn.Application.Updates;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Gymvoryn.Infrastructure.Identity;

/// <summary>Hosted single-host updater. Registration is opt-in and requires every lifecycle dependency;
/// each operation still has a durable store lease and signed-package checks.</summary>
public sealed class UpdateLifecycleWorker(UpdateLifecycle lifecycle, IUpdateLifecycleStore store,
    IAuthenticatedUpdateDiscovery discovery, TimeProvider clock, ILogger<UpdateLifecycleWorker> logger,
    string workerId, string currentVersion, bool enabled, TimeSpan pollInterval) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!enabled) return;
        if (string.IsNullOrWhiteSpace(workerId) || pollInterval < TimeSpan.FromSeconds(15) ||
            pollInterval > TimeSpan.FromHours(1) || string.IsNullOrWhiteSpace(currentVersion))
            throw new InvalidOperationException("Update worker configuration is invalid.");

        using var timer = new PeriodicTimer(pollInterval, clock);
        while (!stoppingToken.IsCancellationRequested)
        {
            try { await TickAsync(stoppingToken).ConfigureAwait(false); }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { return; }
            catch (Exception) { logger.LogWarning("Signed update scan failed closed; no package was executed."); }
            try { if (!await timer.WaitForNextTickAsync(stoppingToken).ConfigureAwait(false)) return; }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { return; }
        }
    }

    internal async Task TickAsync(CancellationToken cancellationToken)
    {
        var pending = await store.GetResumableAsync(20, cancellationToken).ConfigureAwait(false);
        AuthenticatedUpdateOffer? offer = null;
        var discoveryAttempted = false;
        foreach (var operation in pending)
        {
            var needsOffer = operation.Status is UpdateLifecycleStatus.Discovered or UpdateLifecycleStatus.Staging;
            if (needsOffer && !discoveryAttempted)
            {
                discoveryAttempted = true;
                try { offer = await discovery.DiscoverAsync(cancellationToken).ConfigureAwait(false); }
                catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { throw; }
                catch (Exception) { offer = null; }
            }

            var freshOffer = needsOffer && offer?.OfferId == operation.OfferId ? offer : null;
            if (needsOffer && freshOffer is null)
            {
                logger.LogWarning("An un-staged update operation awaits an authenticated offer.");
                continue;
            }
            var result = await lifecycle.ResumeAsync(operation.OperationId, workerId, freshOffer, cancellationToken)
                .ConfigureAwait(false);
            if (!result.Accepted && result.Code is not ("lease_unavailable" or "operation_terminal"))
                logger.LogWarning("Update operation could not advance. Result {ResultCode}.", result.Code);
        }

        if (!discoveryAttempted)
        {
            try { offer = await discovery.DiscoverAsync(cancellationToken).ConfigureAwait(false); }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { throw; }
            catch (Exception)
            {
                logger.LogWarning("Authenticated update discovery failed; existing staged operations were still recovered.");
                return;
            }
        }
        if (offer is null || pending.Any(x => x.OfferId == offer.OfferId)) return;
        var started = await lifecycle.DiscoverAndApplyAsync(Guid.NewGuid(),
            currentVersion, workerId, new FixedOfferDiscovery(offer), cancellationToken).ConfigureAwait(false);
        if (!started.Accepted && started.Code != "no_update_available")
            logger.LogWarning("Update offer was not applied. Result {ResultCode}.", started.Code);
    }

    private sealed class FixedOfferDiscovery(AuthenticatedUpdateOffer offer) : IAuthenticatedUpdateDiscovery
    {
        public Task<AuthenticatedUpdateOffer?> DiscoverAsync(CancellationToken cancellationToken) =>
            Task.FromResult<AuthenticatedUpdateOffer?>(offer);
    }
}
