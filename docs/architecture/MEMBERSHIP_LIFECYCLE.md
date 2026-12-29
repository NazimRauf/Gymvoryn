# Membership lifecycle

Use the tenant time zone for the business date and UTC for event history. Periods include the start and exclude the end. A day pass on Monday ends at Tuesday midnight. Month and year arithmetic clamps to the last valid day. Each renewal starts a new calendar calculation. A January 31 monthly start in a leap year ends on February 29. The final usable day is February 28.

A submitted offline request is pending and grants no access. Committed periods derive scheduled, active, frozen, expired, suspended or cancelled state on read. There is no mutable expiry job to miss during an outage. An active member account is required to assign or renew. Start today or within five years if future starts are allowed. The last uncancelled period must allow renewal and end by the new start. Overlap is always prohibited. A late renewal starts on the selected business date. A different package takes effect at the new boundary without retroactive repricing. Joining fees apply when no uncancelled term remains.

Freeze starts on the current business date. Its end is exclusive. Cumulative days cannot exceed the package allowance. The extension option moves expiry by frozen days. An early resume after at least one day returns unused extension days. A change that would overlap a later agreement is rejected. Suspension requires explicit resumption. Cancellation preserves the snapshot. No action silently changes the original amount.

Dashboard windows count the remaining usable calendar days, including today. Last day means one day to the exclusive end. Renewal counts use the trailing 30 days. Reminder flags use package-specific lead times. IMembershipReminder is a delivery contract only.
