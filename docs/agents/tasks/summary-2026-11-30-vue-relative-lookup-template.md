# Selector lookup paths and Show labels in Vue

## Outcome

- Vue's lookup scope now passes the current controller path to the shared option reader. Root-relative selectors and the original config keys retain their behavior.
- Vue plaintext Show obtains the current selector label through the existing cached label reader and per-field lookup payload. This works for Show-only fields such as the Yes or No field in the Vue demo. Unknown values use the stored value.

## Verification

- The original public JSON lookup regression reproduced an empty controller-relative option list while its root-relative control passed.
- The Show regression reproduced the missing label through the public controller and the Vue form. The browser showed the stored zero instead of the configured Active label before the renderer fix.
- The final Fast run filtered to `VueInteractionBackendTests|SelectTemplateCacheTests|FwDynamicControllerColumnFilterTests` passed 47 tests. The final Browser run filtered to `VueInteractionBrowserTests` passed 85 tests with pinned Chromium and restored frontend assets.
- Model-backed lookups, edit-field options and original record values retain their existing data paths.
