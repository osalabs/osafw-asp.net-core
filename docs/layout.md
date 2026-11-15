# Screen Layout

This document describes the structural layout used by dashboard, list, view, and edit screens. For visual rules, theme tokens, colors, spacing, and component examples, use [design_system.html](design_system.html).

## Why list, view and edit are separate

These layouts serve repeated business work. The framework's purpose and division of responsibility are described in [architecture.md](architecture.md#why-the-framework-supplies-business-screen-patterns).

| Screen | User's purpose | Layout intent |
| --- | --- | --- |
| List | Find, compare, select and act on records | Put common filters near the table; keep column filtering, export, density, customization and bulk operations available where configured. |
| View | Understand one record and its context | Present identity, status and business facts with related records, attachments and history. This is a useful destination for view-only users as well as editors. |
| Edit | Change the record's own data | Keep primary business fields together, system metadata separate, and validation close to the affected fields. |
| Dashboard or task screen | Notice and process work | Reuse shared panels, tables and actions around the task; not every workflow needs to start from an entity list. |

Separate view and edit screens express different intentions and can support different access levels. A view is more than a disabled edit form: applications can add relationships and context that are unnecessary while editing. The screens do not impose a mandatory list-to-view-to-edit sequence. Keep direct Edit, configured Quick Edit and record navigation available when they help experienced users.

Density and discoverability should support each other. Retain useful information and shortcuts, with visible controls for the same important actions. Row click and double-click are accelerators, not substitutes for selection checkboxes and explicit links. Default fields and filters should reflect the application's tasks; demo screens intentionally show a wider set of controls. Respect user column and density preferences when evaluating a screen.

Keep recurring action locations and state feedback consistent across classic, Dynamic and Vue screens. Standard bulk actions are hidden when no rows are selected and show a count when a selection exists. For a task that depends on returning to a list, verify filters, sorting, pagination and return context together. State the scope of any custom bulk action or export clearly, particularly if it differs from the selected rows or current filtered results.

Create forms and manual-save forms use explicit Save/Cancel. Existing records may use autosave where configured; keep save progress/failure feedback and unsaved-change protection consistent with the actual persistence behavior. An application must choose its save behavior around its business operation. Reuse the established behavior rather than changing button meanings for visual uniformity.

For multi-entity work such as approvals or reconciliation, compose a task-specific screen from shared pieces when the entity screens would cause unnecessary navigation. Do not add a wizard, split view or custom grid solely to make a screen appear newer. Validate changes with representative tasks, including repeated work, read-only access and recovery from errors.

## Layout Primitives

The framework organizes pages with a small set of reusable primitives so dashboard, CRUD, and generated screens stay predictable.

- **App shell**
  - `layout.html`, `layout_public.html`, and `layout_vue.html` set the document shell, `data-fw-theme`, `data-bs-theme`, sidebar, and main content region.
  - Shared shell fragments live under `osafw-app/App_Data/template/layout/`.
- **Page header**
  - Standard area for breadcrumbs, title, record navigation, metadata, and actions.
  - CRUD headers are built from shared partials under `osafw-app/App_Data/template/common/form/` and `osafw-app/App_Data/template/common/list/`.
  - Vue screens mirror the same structure through `osafw-app/App_Data/template/common/vue/*-header.html`.
- **Content region**
  - Dashboard screens use panes/cards from `osafw-app/App_Data/template/main/index/`.
  - List screens use filters plus `.fw-list-card` table wrappers, especially `common/list/filter_compact.html` and `common/list/form_list.html`.
  - View/edit screens use `.fw-card`, form rows, fieldsets, tabs, and shared form fragments under `common/form/show/` and `common/form/showform/`.
- **Panels and cards**
  - Use `.fw-card` for forms, filters, and detail panels. Cards supply padding on all four sides; do not add bottom spacing just to keep content away from the border. Shared form layouts trim only their terminal row spacing, including responsive action footers, while retaining gaps between rows and sections.
  - Use `.fw-list-card` for list-table wrappers. Its separate `--fw-list-card-padding` token keeps list spacing independent of form cards.
  - Dashboard cards use Bootstrap `.card` plus `.dashboard-card`.

## Screen Guidance

- **Dashboard screens**
  - Put overview metrics above supporting detail.
  - Use the dashboard pane templates and visual rules in [design_system.html](design_system.html#components).
- **List screens**
  - Lead with filters, search, and bulk/list actions.
  - Keep tables inside the primary content region so sticky headers and horizontal scrolling helpers work.
- **View screens**
  - Keep aligned values visually distinct from editable controls. Shared values use transparent surfaces by default; `--fw-view-value-bg` and `--fw-view-value-border` allow deliberate application overrides.
  - Put identity fields, status, and ownership near the top.
  - Use panels for related records, attachments, or activity.
- **Edit screens**
  - Keep save/cancel actions in shared header/action slots.
  - Put advanced or secondary fields in fieldsets or tabs instead of adding local spacing one-offs.

## Forms

Use the demo controller templates as the starting point for new forms, including custom subforms. Use `.row.form-row`, a `.col-form-label.col-md-3` label with `for` pointing to the control ID, and a `.col` control container. Existing framework styles right-align labels at desktop widths and stack them above controls on small screens. Keep help and validation text inside the control container. Vue generated forms assign an instance-specific control ID and associate the visible label with it; grouped choices retain individual option labels and a named group. Reuse these components for repeated forms so a label cannot target a control in another row or pane. Custom controls must supply the equivalent accessible naming without relying on placeholder text.

For edit screens with several fields, use a Bootstrap `.row` with two `.col-lg-6` columns. Put the main business fields on the left, ordered from most important to secondary. Put ID, status, ownership and added/updated metadata on the right. Reuse `common/form/id`, `added`, `updated`, and shared action fragments where applicable; retain module-specific status choices. Small forms need not create an empty second column.

Follow `admin/demos/showform/form.html` and its `form_left.html` / `form_right.html` partials, or the dynamic demo's configured equivalents. Reuse this structure rather than introducing stacked desktop labels, custom alignment CSS, or a new layout component.

## CRUD Page Header

CRUD screens share a standard header structure to make actions and navigation consistent.

1. **Breadcrumbs**
   - Show the navigation path for list to view/edit transitions.
   - Use `common/form/breadcrumbs` and the `page_header_breadcrumbs` slot.
2. **Page title and record context**
   - Use one primary page title.
   - Put counts, record status, or other compact metadata beside the title or in the metadata slot.
3. **Primary actions**
   - Keep Save, Add New, Edit, and similar primary actions in the shared action row.
4. **Secondary actions**
   - Put Delete, Archive, export, or custom workflow actions in the secondary/right action area or in menus.

Standard existing-record headings use `View [record name]` or `Edit [record name]` in the primary title itself. Shared headers and the dashboard use `--fw-page-title-size` for a compact title scale. Keep the header compact: do not add a separate identity row or append the internal database ID by default. An application can use a meaningful business reference, such as an order number, when users recognize records by it. Long names may wrap within the title area.

Classic headers (`page_header` and `page_header_edit`) use page state `record_title` when supplied, otherwise `i[iname]`. Names are escaped as text. New records and unnamed records retain the existing `title`. Set `is_hide_record_identity` to retain a specialized application title, and supply `record_title` from an authorized public display value for models that do not use `iname`. Knowledge Base Article views set this opt-out to retain the article title on a reading screen and demonstrate an application-owned heading. Scheduled Tasks use the standard `View [record name]` heading. The fully custom `page_header_custom` retains its application-owned title for screens such as My Profile and Send Email. When upgrading copied applications, review custom standard-header title templates and set the opt-out on routes that must retain them; see the [upgrade note](CHANGELOG.md#2026-11-14).

Vue view/edit headers use the equivalent `record_title` and `is_hide_record_identity` values on the item response (`fwStore.edit_data`), with `i.iname` as the fallback. They retain `view_title` / `edit_title` for unnamed records or an explicit opt-out and `add_new_title` for creation. The canonical response `id` must match the requested record (falling back to `i.id` for older custom responses) before the name is used; this prevents stale names while navigating and supports custom primary-key fields. Status labels remain application-owned in existing metadata slots; numeric status codes are not guessed into labels.

When adding custom actions, keep them inside shared header slots such as `page_header_actions`, `page_header_actions_right`, or `page_header_custom.html` so screens remain aligned.

## CSS And Theming

Active global styles and theme files live under:

- `osafw-app/wwwroot/assets/css/site.css`
- `osafw-app/wwwroot/assets/css/theme10.css`
- `osafw-app/wwwroot/assets/css/theme20.css`
- `osafw-app/wwwroot/assets/css/theme30.css`

The load order is Bootstrap CSS, Bootstrap Icons, `site.css`, and then the optional `themeXX.css`. Layout templates include the optional theme through `layout/theme_link.html` when `GLOBAL[ui_theme]` is set.

Static template icons should be rendered through `common/icons/*` partials. Each icon partial includes its own `me-1` spacing, so layout and screen templates should place labels immediately after the include instead of adding manual whitespace.

Use [design_system.html](design_system.html#tokens) for token categories and [design_system.html](design_system.html#customizing) for customization rules. In short:

- Prefer Bootstrap utilities for local layout adjustments.
- Prefer framework CSS variables for shared color, spacing, sizing, and component behavior. Use `--fw-control-border-color` and `--fw-control-focus-color` for interactive boundaries, keeping decorative `--bs-border-color` lines subtle; preserve validation and checked states. Use `--fw-table-sort-bg` for the active sorted heading without changing other highlights.
- Prefer theme files for branded visual changes.
- Add selector-specific CSS only when the token layer cannot express the needed behavior.

## Narrow-screen behavior

Standard list search/reset buttons use content-sized widths. Below the small Bootstrap breakpoint, Reset and Print show icons with accessible names; wider screens retain their text. On narrow screens, standard and Vue search groups take a full row so Export/Print actions cannot squeeze the search input. Sorting headers show a focus outline for keyboard navigation without adding button chrome.

The demo dashboard keeps four metric cards across at extra-large widths and two across below that. Chart and event panels stack below the extra-large breakpoint so the sidebar does not leave them in narrow columns. Pane definitions and application-specific labels remain unchanged.

## Extension Points

- **Custom header actions**
  - Add module actions through shared header slots rather than local header markup.
- **Dashboard widgets**
  - Add `type_NAME.html` under `osafw-app/App_Data/template/main/index/` and register it in `std_pane.html`.
- **List/table enhancements**
  - Start from `common/list/filter_compact.html`, `common/list/filter_std.html`, and `common/list/form_list.html`.
- **Detail view panels**
  - Use `.fw-card`, shared form fragments, fieldsets, and tabs before creating local layout structures.
- **Theme overrides**
  - Override Bootstrap and framework custom properties in a theme file while keeping shared markup intact.

The shared view header keeps Edit on the left and Delete on the right. Set page state `is_hide_delete` to hide Delete when a record cannot be deleted; other callers keep the existing default.
