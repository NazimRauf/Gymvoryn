# Logical Dahua controller planning

1. Register an ASC candidate against the authorized installation in Device management. Enter the planned private address, port and time zone. HTTP and NetSDK remain disabled for communication.
2. In Access Control Center select the controller. As owner, name the doors and areas and assign unique entry and optional exit readers. The generic simulator allows four logical doors and eight readers. These numbers express no model capacity. The default fixture pairs readers 1/2 through 7/8. Match the plan to fixture events.
3. Assign a group to a member or package, choose doors and effective dates, and configure weekly windows. A window crossing midnight carries into the next day. A holiday excludes that calendar day. Save the desired revision.
4. Map a device user to an existing member for future observations. Preview the saved door and area at a branch-local time. The existing service checks membership and settlement. A preview or grant cannot prove entry.
5. For fixture tests use DahuaPort.CreateSyntheticPanel with the registered controller ID. Read pages of up to 100 events. Review synthetic history separately from attendance. ReconcileSynthetic tracks a desired revision in the local journal. A simulated acknowledgement or completion cannot verify deployment. No physical command or production reconciliation worker is available.
