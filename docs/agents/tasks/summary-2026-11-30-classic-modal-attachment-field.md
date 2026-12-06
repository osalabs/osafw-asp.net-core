# Classic attachments in remote forms

- Initialized the standard classic attachment chooser and drop area in remotely loaded forms.
- The modal loader passes each freshly inserted content element to the existing attachment initializer. The initializer scans that scope and binds the standard chooser and file input. The established upload handler processes both selection paths.
- `pwsh -NoProfile -File scripts/test.ps1 -Profile Browser -Filter 'FullyQualifiedName~RemoteClassicModal_InitializesTheStockAttachmentChooserAndDropArea'` reproduced the original failure while waiting for the chooser. `pwsh -NoProfile -File scripts/test.ps1 -Profile Browser -Filter 'FullyQualifiedName~UsabilityBrowserTests'` passed all 10 tests with a clean build after the fix.
- In a separate scratch checkout with the published classic drop-limit change applied, `pwsh -NoProfile -File scripts/test.ps1 -Profile Browser -Filter 'FullyQualifiedName~RemoteClassicModal_InitializesTheStockAttachmentChooserAndDropArea|FullyQualifiedName~ClassicAttachmentDrop_RespectsTheFileSelectionLimit'` passed all three combined cases.
- The regression opened an actual framework Bootstrap modal, chose one file and dropped another. Both reached the intercepted local upload endpoint exactly once and appeared in the rendered attachment list. Live storage and native drag gestures were outside verification.
