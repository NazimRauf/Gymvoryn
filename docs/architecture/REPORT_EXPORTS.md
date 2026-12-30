# Report exports

The available export is aggregate CSV from the authorized branch report endpoint. Export requires both report viewing/export permissions and records an audit event. Columns are stable daily aggregate dates, member registrations, eligible entry observations, unique member observations, and finance totals where the finance permission is present. The export has no member identifiers or arbitrary profile text.

PDF and XLSX exports are unavailable. CSV output is UTF-8 and uses invariant numeric formatting; CSV file structure, spreadsheet formula injection, Unicode, large exports, download authorization and representative long reports have not received a dedicated export test in this continuation. Do not describe CSV verification as complete and do not rename CSV as XLSX.
