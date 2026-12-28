# Permission matrix

The canonical registry is AccessRules in Gymvoryn.Application. Identifiers use lower-case module.action strings. This is a policy catalogue for future modules. Only implemented routes enforce live business operations today.

| Module | Actions |
| --- | --- |
| dashboard | view |
| tenants | view, create, update, configure |
| branches | view, create, update, configure |
| users | view, create, update |
| roles | view, create, configure |
| members | view, create, update, delete, export |
| memberships | view, create, update, approve |
| attendance | view, create, update, export |
| devices | view, configure |
| finance | view, create, approve, export |
| expenses | view, create, update, approve, export |
| reports | view, export |
| billing | view, configure, approve |
| licensing | view, configure |
| sync | view, configure |
| backup | view, create, configure |
| restore | approve |
| settings | view, configure |
| audit | view, export |

## Protected defaults

| Role | Grants |
| --- | --- |
| SuperAdmin | All dashboard, tenants, billing, licensing, users, audit and settings actions plus roles.view within platform scope |
| PlatformAdministrator | dashboard.view, tenants.view, tenants.update, billing.view, licensing.view, audit.view |
| SupportOperator | dashboard.view, tenants.view |
| GymOwner | Every listed action except tenants, billing and licensing, limited to the gym |
| Manager | dashboard.view, branches.view, members.view/create/update, memberships.view/create, attendance.view/create, reports.view, expenses.view |
| Receptionist | dashboard.view, branches.view, members.view/create, attendance.view/create |
| Trainer | dashboard.view, branches.view, attendance.view, members.view |
| Accountant | dashboard.view, branches.view, finance.view/export, expenses.view/create, reports.view |

Custom roles may use explicit actions in dashboard, members, memberships, attendance, reports, expenses and branches except branches.configure. Assigning a role never creates a branch assignment. System names cannot be reused. Tenant and platform roles cannot be exchanged. Platform audit refers to platform activity only. Permissions provide no unrestricted data access or cross-tenant support override.
