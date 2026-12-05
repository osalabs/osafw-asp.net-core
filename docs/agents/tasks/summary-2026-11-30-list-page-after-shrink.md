# List page recovery after rows disappear

- Recovered the last available list page when the requested page no longer contains rows.
- After the existing filtered count query, ordinary paged requests beyond the end use the last available page. Empty lists use page zero. The row query, pager, working filter, and classic record range use the same page. Exports retain their existing paging.
- The classic filter session still saves the requested page at initialization, so a later request may recover from the same saved page again. Vue receives the resulting page through its existing `f` response and store update.
- The isolated SQLite regression exercised the classic Index action before and after deletion and then with no rows. The valid page passed and the recovery assertion failed on the original implementation. The focused Fast run passed all 34 tests and the full Fast profile passed all 1,137 tests with the fix. The default app build passed with zero warnings or errors.
- Vue response and store wiring were traced in source. A browser click-through and a live SQL Server run were outside this verification.
