---
name: corathing-layout
description: Build or change a Corathing dashboard (projects, workflows, widgets and their options) by writing a layout manifest (YAML) and applying it with the Corathing app's command line. Use when the user asks to create, rearrange, add or remove Corathing widgets or dashboards, or to export/inspect their current Corathing layout.
---

# Corathing layout skill

Corathing stores dashboards in an internal JSON file that is hard to edit by hand. Do **not** edit
`cora-organizer-settings.json` directly. Work through the layout manifest and the app's command line instead.
Full design: `docs/design/ai-layout-manifest.md`. Example: `docs/design/examples/developer-dashboard.yaml`.

## Tools

The app executable doubles as the CLI (Windows only). Find it in the install folder or a build output such as
`src/Apps/Corathing.Organizer.WPF/bin/<Debug|Release>/net10.0-windows10.0.19041.0/Corathing.Organizer.WPF.exe`.

```powershell
$exe = "<path>\Corathing.Organizer.WPF.exe"
& $exe --export-widget-catalog catalog.json | Out-String   # what widgets/options exist
& $exe --export-layout current.yaml          | Out-String   # current dashboards as a manifest
& $exe --validate-layout layout.yaml         | Out-String   # check, writes nothing
& $exe --import-layout layout.yaml --mode merge | Out-String  # apply (app must be closed)
```

Exit codes: 0 ok, 1 manifest errors (printed), 2 usage / file not found, 3 app is running (import only), 4 unexpected error.
Piping through `Out-String` makes PowerShell wait for the GUI-subsystem exe and capture its output.

## Procedure

1. **Read the catalog first.** Run `--export-widget-catalog` and read `catalog.json`. Use only `type` values listed
   there, respect `size` (min/max/default width and height) and fill `options` according to `optionsSchema`.
   Never assume a widget or option exists because of these instructions or memory; the catalog is the source of truth.
2. **Start from the current layout when changing something.** For "add/move/remove/rename …" requests run
   `--export-layout current.yaml`, edit that file, and keep the `id` fields so existing widgets keep their data.
   For a brand-new dashboard, write a new manifest without ids.
3. **Write the manifest** (`apiVersion: corathing.layout/v1`):
   - Nesting is `projects → workflows → widgets`. Names are required for projects and workflows.
   - Grid is `columns` wide (default 16) with `rows` visible (default 8). `column`/`row` are 0-based cells,
     `width`/`height` are cells. Give both `column` and `row`, or neither to let the app auto-place the widget.
   - Keys are camelCase; unknown keys are errors. Enums are written by name (`openerType: Folders`).
   - Options that reference data sources (`dataSourceReferences` in the catalog) take an existing data source Guid
     from an exported layout, or can be omitted.
   - Quote strings that look like numbers, booleans or colors: `name: "2026"`, `background: "#112233"`.
4. **Validate until clean.** Run `--validate-layout`. Each problem is one line:
   `error: projects[0].workflows[1].widgets[2].width: must be between 1 and 8 …`. Fix exactly the reported path and
   validate again. Warnings (for example widgets below the visible rows) do not block importing; mention them.
5. **Confirm, then import.** Show the user a short summary (projects/workflows/widgets and where they go) and ask
   before importing. Choose the mode deliberately:
   - `--mode replace` (default) replaces **all** projects/workflows/widgets with the manifest (data sources are kept).
     Only use it when the manifest contains everything the user wants to keep, such as an edited full export.
   - `--mode merge` adds the manifest's projects and replaces only projects whose `id` matches.
   If the import exits with code 3, ask the user to close Corathing and retry. The app writes a `.bak` copy of the
   state file before importing; tell the user its path from the output.

## Not supported yet (v1)

- Declaring new data sources in the manifest (reference existing ones by Guid or omit).
- Applying a layout while the app is running.
- Widget options stored as public fields instead of properties cannot be set (they are not in `optionsSchema`).
