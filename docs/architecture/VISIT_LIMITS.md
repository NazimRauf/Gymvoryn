# Visit accounting

Cloud manual attendance and visit changes share the tenant advisory transaction lock. Operation replay is checked before inserting an attendance decision. The counter reads distinct recorded or overridden check-ins for this branch and member, excluding corrections. A denial, preview, authentication scan, exit, grant, synthetic entry or repeated operation cannot consume a visit. An authorized manual check-in represents a confirmed visit. Unmapped scans never create members.

Limits are independent nullable maxima per local calendar day, Monday-based week and calendar month. Blank means unlimited. Same-day re-entry strictly inside grace uses the last counted visit and does not extend grace. Next apply the minimum elapsed interval, then the three ceilings. Clock rollback fails closed. Audited owner membership exceptions still face these ceilings.

The PostgreSQL concurrency case submits two distinct authorized exceptions with a daily maximum of one. Its execution is pending. Offline global counters, physical entry confirmation and distributed reservations are unqualified. No disconnected device receives a promise of exact global enforcement.
