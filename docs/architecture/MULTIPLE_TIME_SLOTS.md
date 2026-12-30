# Multiple time slots

A saved access plan owns the slots for one branch, installation and controller. A slot can be selected by multiple member and package groups across that controller's doors. Reuse across controllers requires separate configuration. Access:MaxSlots defaults to 128 and is clamped to 1–256. The existing 32 KiB plan budget and 64-group limit still apply. The editor lists ten slots per page.

Local intervals include the start and exclude the end. 05:00–08:00 ends exactly at 08:00. An end earlier than the start crosses midnight from the opening weekday. A Monday 21:00–02:00 interval includes Tuesday 01:59. An exclusion on Monday cancels that opening. An exclusion on Tuesday blocks Tuesday's portion. Closing grace is 0–120 minutes. Inclusive effective dates and exclusions take priority over grace. Full-day access uses an explicit flag and minutes 0–1440 with no grace. Equal endpoints are invalid.

The union of matching intervals yields one decision. A preview never records attendance. Tenant-configured local time is used for membership previews and business days. Device observations use the registered device zone for normalization. Asia/Karachi remains a registration default. Separate branch timezone overrides are not implemented.
