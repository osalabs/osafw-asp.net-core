# Classic radio control attributes

- Applied configured class and input attributes to each option in classic Dynamic radio fields.
- The stock radio template reads field-level settings from the parent scope of the options repeat. Class text uses normal escaping. Raw attributes come from the trusted field definition, matching the existing select and input templates.
- The regression renders a stock two-option field with and without control attributes. On the base revision only the configured case failed. Both fixed cases preserve field names, option IDs and values, the checked choice, and inline layout. Record data with matching keys never reaches the input attributes.
- FwDynamicControllerTests and ParsePageTests passed all 48 focused Fast tests. DevCodeGenTests passed all 20 focused Fast tests because static extraction also includes the radio template. Both builds completed with zero warnings or errors. Verification used server-rendered HTML.
