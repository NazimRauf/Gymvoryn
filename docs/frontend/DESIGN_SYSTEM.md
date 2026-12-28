# Gymvoryn design system

**Power Your Fitness Business.**

Gymvoryn.Web is the owner and staff portal. Gymvoryn.SuperAdmin is the platform portal. Each Vite entry owns its API prefix, favicon, artwork and color overrides. Both consume the private local frontend package through a relative npm file link. No extra Visual Studio project is required.

## Visual language

The slanted G mark and triple slashes express forward motion. The gym sign-in uses an original battle-rope workout image. The console uses an original architectural stadium image. Both are locally encoded WebP assets with no customer photography. Preserve the dark overlay, clear space around the mark and the bottom-left headline. The sign-in form remains separate from the photograph. Avoid using customer information in illustrations or screenshots.

| Token | Usage |
| --- | --- |
| --bg | Dark #0B121B or light #F5F7FA |
| --surface and --raised | Card and control layers, including #172437 |
| --brand | Gym lime #C3FF49 or platform blue #78BAFF |
| --accent and --brand-ink | Foreground highlights adapted to the selected theme |
| --blue | Information blue #3B82F6 |
| --ok, --bad, --muted | Status emphasis accompanied by visible text |
| --space, --radius | 8px spacing unit and 12px control radius |
| --shadow | Menu and dialog elevation |
| --speed, --ease | 220ms and a decelerating transition |

Manrope Variable handles interface text. Barlow Condensed 700 handles the athletic headline. Fontsource packages supply local WOFF2 assets. Decorative photos use empty semantics. Keep the foreground legible without them. Themes support dark, light and system appearance. The default is dark. Choices are in memory for the page lifetime.

## Responsive and regional rules

The 1120px breakpoint tightens tablet spacing. At 900px, navigation becomes a dismissible drawer. At 740px the login switches to a single column, and at 480px compact metrics and branch controls wrap. Keyboard focus is visible. Escape closes menus and dialogs. The drawer makes the background inert. Navigation includes a skip link.

The region module prepares en-PK and ur-PK date and amount formatting, names and text direction. My account lets users switch regional formats. Defaults are PKR and Asia/Karachi. Phase 3 does not return tenant currency or zone in the user profile. Most labels remain English. Full translation, complete RTL mirroring and translated copy review are pending.

## Verified screens

[Gym sign-in](screenshots/gym-login.png) · [Gym dashboard](screenshots/gym-dashboard.png) · [Platform sign-in](screenshots/platform-login.png) · [Platform dashboard](screenshots/platform-dashboard.png)

Screenshots contain synthetic accounts only. Counts and history come from the isolated test API.
