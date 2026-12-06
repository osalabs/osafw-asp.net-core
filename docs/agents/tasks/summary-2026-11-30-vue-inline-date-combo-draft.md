# Keep incomplete Vue inline dates local until they can be saved

- In the editable Vue list, partial dates and impossible calendar dates retain their selected parts without changing the row. An impossible complete date shows the existing validation message. A corrected date saves as `YYYY-MM-DD`, and selecting a blank part can still deliberately clear an optional date.
- The existing row error allows a rejected date or clear to be retried even when the optimistic cell value matches. Successful equivalent calendar values remain a no-op.
- The focused `InlineDateCombo_` browser cases initially reproduced unintended empty PATCHes (run `b99857bb73774a378be0a9ef8734e38f`, 0/3). A follow-up regression reproduced a rejected date failing to retry (run `ffa269a0c1d444cfb92192a7ef57bbb0`, 0/1). All four final cases passed, including rejected-date and rejected-clear retries (run `9906a74c811b472a8ee1a90e8b8970ee`).
- `pwsh -NoProfile -File scripts/test.ps1 -Profile Browser -Filter 'TestCategory=VueBrowser'` passed all 88 tests (run `90b44395adf644b4922f5a21516f8dc0`). Verification used offline Chromium, the stock table and date cell, and a controlled store API.
