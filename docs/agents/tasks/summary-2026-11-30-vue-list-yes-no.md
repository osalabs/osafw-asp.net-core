# Vue read-only list Yes/No labels

## Outcome

Vue read-only list cells display localized Yes/No labels when their field is configured as yesno. The existing field type supplies the display behavior. The formatter recognizes Boolean values, numeric 0/1, and the corresponding strings, including the capitalized strings returned by SQL Server. Null and empty values display as blank. Unknown values display as stored. Custom cells and editable checkboxes retain their existing paths and the row data keeps its stored values.

## Verification

- The focused Chromium regression exercised normal list loading and rendered the stock list cell through ParsePage. It covered supported scalar values, blank and unknown values, a numeric field, a custom cell, unchanged row data, and editable checkbox transitions.
- All 149 VueInteractionBrowserTests cases passed after reconciling with master. The tests use offline fixtures and Chromium.
