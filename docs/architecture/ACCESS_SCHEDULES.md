# Schedule semantics

A group binds one member, package code or planning role to one or more logical doors. Date bounds are inclusive in the operating zone. Each interval uses Sunday zero through Saturday six, inclusive start minute and exclusive end. End 1440 represents midnight. An end before start crosses into the following day. Equal endpoints are invalid. Overlap uses union. Calendar exclusions block every interval on the excluded local date, including a previous night's carryover. Revocation overrides all matching allow intervals.

Store up to 64 intervals and 366 exclusions per group. Every save creates a full new revision. The preview uses the existing tenant operating zone for the branch and rejects invalid or ambiguous local times. Separate per-branch zone overrides are outstanding.
