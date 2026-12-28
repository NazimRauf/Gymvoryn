# Shared portal components

The private @gymvoryn/portal package is resolved from frontend by both Vite projects. Keep the relative directory structure when restoring dependencies. Portal owns session lifetime, the query provider, error handling, status checks and reduced-motion configuration. LoginPage handles sign-in, invitations, MFA, recovery and expiry. Workspace is lazy-loaded and owns permission-aware navigation.

| Building block | Behavior |
| --- | --- |
| Brand, Button, Field, Select | Local identity, keyboard controls, busy labels, password reveal and associated form labels |
| Card, Metric, ActivityList | Responsive panels and summaries of authorized data |
| Table | Labeled search, native headings, pagination, horizontal overflow |
| Dialog, Confirm | Native modal focus handling and Escape dismissal. Sign-out requires confirmation |
| Menu, Theme, Tabs | Dismissible menus, theme controls and pressed-button tab selectors |
| Status, Notice, Toast | Text status, alert region and dismissible live feedback |
| Boundary, Skeleton, Empty, LoadError | Fallback and loading states with safe messages |
| Tooltip | Hover and focus help. Never put required information only in a tooltip |
| Directory, PasswordDialog | Read-only user summaries and a password change form with confirmation |

### Navigation

Hash paths prevent a static host from needing history rewrites. The authenticated shell checks routes as well as hiding unauthorized links. Unknown pages and unauthorized deep links have separate fallback states. My account gives profile, permission and history views. A branch selector lists only assigned branch IDs or names from the authorized branch projection. The selected branch is a display choice, never authorization evidence.

The gym portal prepares dashboard, members, memberships, attendance, biometric devices, trainers, finance, expenses, reports, staff and permissions, synchronization, backup and restore, and settings. The platform console prepares dashboard, gyms and tenants, branches, subscription plans, monthly and yearly subscriptions, licenses, installations, payments, sync monitoring, backup monitoring, user administration, audit logs and platform settings. Upcoming platform items use the closest current platform grant. Define resource-specific authorization before adding operations.

Current functionality comprises account and activity views, permission summaries, authorized branch information, user directory search and pagination, password change, theme and format controls, notices, sign-out and service status. Unimplemented modules carry a Soon indicator and an empty state. There are no generated operational figures. Activity, authorized branch counts and permission counts use returned data. API reachability and database readiness use health probes. Deployment activation, cloud sync and offline authentication are never inferred from successful probes.
