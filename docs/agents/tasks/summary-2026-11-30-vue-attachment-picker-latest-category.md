# Keep Vue attachment choices in the current category

- Clear old thumbnails when a category request starts and apply picker state only from the latest response. Thumbnail clicks require a currently listed attachment. The existing upload selection and autosave callbacks are reused.
- `pwsh -NoProfile -File scripts/test.ps1 -Profile Browser -Filter 'FullyQualifiedName~AttachmentPickerAllowsSelectionOnlyFromLatestCategory'` reproduced selectable old thumbnails and a late reply replacing the chosen category (run `519a1957de824b05b3d0242da1579ab2`). The same offline test then passed and selected the attachment from the current category (run `40cebb8a5f154944b2c4cdba4c28e988`).
- `pwsh -NoProfile -File scripts/test.ps1 -Profile Browser -Filter 'TestCategory=VueBrowser'` passed all 85 tests (run `1c7fb6e58022434daedd8550ff5ba152`). The fixture uses local Bootstrap and Mande with controlled GET replies in Chromium. Upload and request failure handling were inspected in code.
