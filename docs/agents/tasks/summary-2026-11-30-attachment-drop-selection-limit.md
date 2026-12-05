# Attachment form drop selection limit

- Applied the configured attachment file-count setting to dropped files in classic and Vue forms.
- Each existing drop handler checks the associated native input before passing files to its upload path. Single-file controls show a message when several files are dropped together. Multiple-file controls can still accept a batch. The standard chooser and the upload request, linking, and form-save paths were not changed.
- Both single-file regression cases failed on the base revision. Both multiple-file controls passed. All four cases passed with the fix, including a single-file retry after a rejected drop. The classic and Vue usability browser groups passed all 97 tests.
- Ran `pwsh -NoProfile -File scripts/test.ps1 -Profile Browser -Filter 'FullyQualifiedName~AttachmentDrop_RespectsTheFileSelectionLimit'` for the focused cases and `pwsh -NoProfile -File scripts/test.ps1 -Profile Browser -Filter 'FullyQualifiedName~UsabilityBrowserTests|FullyQualifiedName~VueInteractionBrowserTests'` for both groups.
- Chromium used synthetic drop events, real stock controls, and an intercepted Vue upload endpoint. The classic check covered the input change handoff. A live server and native OS drag gestures were not exercised.
