# Vue radio keyboard groups

- Grouped Vue radio and yes/no choices using each rendered control's existing unique ID as a native radio name. Tab reaches the checked option in each group, and arrow keys select among that field's choices.
- The existing accessible group labels, option labels, and value updates still apply. Framework edit saves read the Vue store. Custom pages that use native form serialization can now receive the selected radio entry under the rendered control ID.
- In Chromium, both regressions failed on the original template because Tab did not focus the checked radio in the next field. With the shared name in place, both passed along with the existing repeated-form label test.
- Verified with `pwsh -NoProfile -File scripts/test.ps1 -Profile Browser -Filter 'FullyQualifiedName~GeneratedRadioChoices_ArrowKeysSelectWithinOneField|FullyQualifiedName~GeneratedFormLabelsTargetTheirOwnControlsAcrossRepeatedForms'`. The build reported zero warnings or errors. The full Vue Browser group passed all 86 cases. The fixture exercised stock Vue field grouping with two independent renderings of the same field. Native form submission and other browsers were outside the checks.
