# Saved inactive attachment category

- Preserved the saved inactive upload category when editing attachment metadata.
- The classic edit form supplies the current category to the existing select-option lookup. This keeps the saved inactive option selected and labeled as inactive. Other inactive and deleted categories stay out of the options. The create form, filter, picker, and explicit blank save retain their existing behavior.
- The regression rendered the stock attachment form with real controller state and a disposable SQLite fixture. Before the fix, the saved-inactive case failed while the deleted-category and inactive creation-default controls passed. The fixed attachment controller and lookup checks passed all 24 tests, including explicit clearing. The default app build passed with zero warnings and errors.
- Verification covered the rendered option markup and controller save tests. No browser or live database was used.
- `pwsh -NoProfile -File scripts/test.ps1 -Profile Fast -Filter 'FullyQualifiedName~AdminAttControllerTests|FullyQualifiedName~FwModelLookupTests|FullyQualifiedName~AttachmentLookupTests'` passed all 24 focused cases on the final diff. `dotnet build osafw-app/osafw-app.csproj --nologo` passed with zero warnings or errors.
