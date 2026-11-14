# Screen Layout

This document describes the structural layout used by dashboard, list, view, and edit screens. For visual rules, theme tokens, colors, spacing, and component examples, use [design_system.html](design_system.html).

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
  - Put identity fields, status, and ownership near the top.
  - Use panels for related records, attachments, or activity.
- **Edit screens**
  - Keep save/cancel actions in shared header/action slots.
  - Put advanced or secondary fields in fieldsets or tabs instead of adding local spacing one-offs.

## Forms

Use the demo controller templates as the starting point for new forms, including custom subforms. Use `.row.form-row`, a `.col-form-label.col-md-3` label with `for` pointing to the control ID, and a `.col` control container. Existing framework styles right-align labels at desktop widths and stack them above controls on small screens. Keep help and validation text inside the control container.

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
- Prefer framework CSS variables for shared color, spacing, sizing, and component behavior.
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
