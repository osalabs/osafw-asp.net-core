# Classic form attachment chooser

- Made the classic form attachment chooser keyboard-operable with the existing upload control.
- The saved-record launcher uses a Bootstrap button with native Tab, Enter and Space behavior. It retains the selector used by the existing click handler. The associated file input, multiple-file setting, and drop handler stay in the existing flow.
- Chromium tests rendered the shared classic attachment field and exercised the real file chooser. Both keyboard activation cases failed on the original template and passed after the change. All 11 usability browser tests passed. The tests also checked that activation does not submit the form.
- Local review traced the template and its existing click handler. Native file dialog contents and browsers other than Chromium were not exercised.
