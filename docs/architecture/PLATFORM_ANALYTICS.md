# Platform analytics

Gym business analytics and SaaS platform analytics are separate authorization domains. The current `/api/v1/gym/reports` endpoint provides a selected gym branch summary only. No Phase 12 SuperAdmin analytics endpoint or platform KPI implementation was added in this checkpoint.

Tenant/installations, subscription plan distribution, normalized recurring revenue, cancellations, growth, license usage, sync and backup aggregates remain unavailable. Any future MRR/ARR must exclude one-time fees and normalize recurring billing periods. Platform analytics must not expose tenant member or gym financial details.
