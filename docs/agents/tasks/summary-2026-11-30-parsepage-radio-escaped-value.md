# File-backed radio selection

- Corrected file-backed radio selection for stored values containing characters escaped in HTML.
- ParsePage now compares the stored value with the option before escaping its emitted HTML. The existing radio name, option order, label and checked markup are preserved.
- The regression uses an isolated selector file. The ordinary numeric option passed on the base revision and the `R&D` case failed. All 65 ParsePage and parser-isolation tests passed with the fix in the Fast profile.
- A local second pass checked the change at the radio renderer and verified that value and label still use the existing HTML escaping. Browser rendering was not needed to verify the emitted checked state.
