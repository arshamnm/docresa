# Phase 1 flow map

The user locked direction A for frontend implementation reference in [S0005](../tracking/sessions/S0005.md). Apply its visual system to these flows within the existing Phase 1 contracts.

1. V01 start → session check → V05 or V02. Signup V03 and recovery V04 return to a validated destination.
2. V05 new → V06 → V08. Import → V07 upload → inspect → acknowledge warnings → create new document → V08. Cancel leaves existing documents untouched.
3. V08 edit → save → workspace, or save successfully → V11. Unsaved exit prompts. Conflict offers reload with confirmation, save as new, or remain. Expired session requests reauthentication with local work retained.
4. V09 new/open/import → V10 → save independent dataset revision. When entered from generation, return the saved revision to V11. Ordinary library navigation remains in V10.
5. V11 choose dataset → select rows → map variables or defaults → validate all selected rows → preview → output options → review → explicit submit → V13. Retry uses the same request identity.
6. V12 open → V13. Cancel requests worker cancellation. Download only an available private unexpired ZIP. Rerun → V11 with explicit revision review and revalidation when inputs change.
7. V14 account changes and deletion require the specified confirmations. V15 provides safe notices and exceptional return paths.

## Prototype boundaries

The gallery's buttons either navigate among sample views or explain the intended action. The editor changes local sample data. No network, real uploads, jobs, downloads, authentication or durable storage are connected. Review-state selectors do not imply additional product controls.
