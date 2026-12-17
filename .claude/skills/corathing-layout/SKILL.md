---
name: corathing-layout
description: Build or change a Corathing dashboard (projects, workflows, widgets, shared data sources and their options) by writing a layout manifest (YAML) and applying it with the Corathing app's command line. Use when the user asks to create, rearrange, add or remove Corathing widgets or dashboards, or to export/inspect their current Corathing layout.
---

# Corathing layout skill

Corathing stores dashboards in an internal JSON file that is hard to edit by hand. Do **not** edit
`cora-organizer-settings.json` directly. Work through the layout manifest (YAML) and the app's command line instead.
Why it works this way: `docs/whitepaper.md` chapter 7. Exact behavior: the code under `src/Shared/Corathing.Contracts.Utils/Manifests/` (code is the spec). Example: `docs/examples/developer-dashboard.yaml`.

## Tools

The app executable doubles as the CLI (Windows only). Find it in the install folder or a build output such as
`src/Apps/Corathing.Organizer.WPF/bin/<Debug|Release>/net10.0-windows10.0.19041.0/Corathing.Organizer.WPF.exe`.
Use `-` instead of a file path to read standard input / write YAML to standard output.

```powershell
$exe = "<path>\Corathing.Organizer.WPF.exe"
& $exe --export-widget-catalog - | Out-String                    # widget + data source types, sizes, option schemas
& $exe --export-layout current.yaml | Out-String                 # current dashboards as a manifest
& $exe --validate-layout layout.yaml | Out-String                # diagnostics + grid preview, writes nothing
& $exe --import-layout layout.yaml --mode merge | Out-String     # apply (the app must be closed)
& $exe --export-layout-schema corathing-layout.schema.json       # optional: JSON Schema for editors
```

Exit codes: 0 ok, 1 manifest errors (printed), 2 usage / file not found, 3 app is running (import only), 4 unexpected error.
Piping through `Out-String` makes PowerShell wait for the GUI-subsystem exe and capture its output.

## Procedure

1. **Read the catalog first.** Use only `type` values listed under `widgets` and `dataSources`, respect `size`
   (a missing min/max means no limit) and fill `options` according to `optionsSchema` (`defaultOptions` shows the defaults).
   Never assume a widget, data source or option exists because of these instructions or memory; the catalog is the source of truth.
2. **Start from the current layout when changing something.** For "add/move/remove/rename …" requests run
   `--export-layout current.yaml`, edit that file, and keep the `id` fields so existing widgets and data keep their identity.
   For a brand-new dashboard, write a new manifest without ids.
3. **Write the manifest** (`apiVersion: corathing.layout/v1`):
   - Nesting is `projects → workflows → widgets`. Names are required for projects and workflows.
   - Grid is `columns` wide (default 16) with `rows` visible (default 8). `column`/`row` are 0-based cells,
     `width`/`height` are cells. Give both `column` and `row`, or neither to let the app auto-place the widget.
   - Keys are camelCase; unknown keys are errors. Enums are written by name (`openerType: Folders`).
   - Shared data (a to-do list, a web login session, …) is declared once under top-level `dataSources` with a `key`
     and referenced from the widget options listed in the catalog's `dataSourceReferences` as `"@key"`
     (for example `toDoDataSourceId: "@work"`). Two widgets that should show the same list point to the same key;
     separate lists need separate keys. Omit the option to let the widget use the first data source of that type.
   - Quote strings that look like numbers, booleans, colors or references: `name: "2026"`, `background: "#112233"`, `"@work"`.
   - **Live data sources** (types whose class extends `LiveDataSourceContext`, e.g. `SystemMetrics`, `Metric`, `Variables`, `Socket`, `SerialPort`, `HttpDevice`, `Obs`) expose
     named *points* (values) and *actions* (things to do). Generic widgets such as `ValueTile`, `ActionButton`, `Toggle`, `Slider` and `TextInput`
     accept any of them (the catalog lists every allowed type) and name the point or action by id
     (`point: cpu`, `action: refresh`). The catalog does not list point/action ids yet: read them from the data source
     class comment (for example `src/Widgets/Corathing.Widgets.Basics/DataSources/SystemMetrics/SystemMetricsDataSourceContext.cs`).
     If the id is wrong the widget shows the available ids; the validator does not check them.
   - For switches and settings with no outside device, use a `Variables` data source: list `variables`
     (`id`, `name`, `kind: Boolean|Number|Text`, `value`, `unit`, `minimum`, `maximum`); each variable becomes a
     writable point with the same id. A `Toggle` widget flips a Boolean point (`point: lights`); `ValueTile` shows any
     of them; `ActionButton` can call `set` with `arguments: { point: fan, value: "3" }`. Variable ids start with a letter
     and use letters, digits, `_ - .` only; invalid or duplicate ones are dropped without a validator error.
     A `Slider` widget sets a Number point (`point: volume`, optional `minimum`/`maximum`/`step`).
   - A `Socket` data source (`protocol: Tcp|Udp`, `host`, `port`, `format: Text|Hex`, `lineEnding: None|Lf|CrLf`) talks to a
     device or server. Points: `connected` (writable, so a `Toggle` on it connects/disconnects), `received`, `sent`, `status`.
     Send with an `ActionButton`: `action: send`, `arguments: { value: "PING" }`, or let the user type with a `TextInput`
     widget (shows received/sent as a log). It connects automatically while a widget shows it; only add one for an
     address the user gave you. A `SerialPort` data source is the same with `portName: COM3`, `baudRate`, `dataBits`,
     `parity`, `stopBits`, `handshake`, `dtrEnable`, `rtsEnable` instead of host/port.
   - For text-command devices, define **device points** on a `Socket`/`SerialPort` (Text format) under `points`:
     `id`, `kind`, `set` (text to send, `{value}` replaced; Boolean uses `onText`/`offText`, default `1`/`0`),
     `query` (text that asks for the value), `read` (regex finding the value in a reply: group `value` or the first group).
     Then point `Toggle`/`Slider`/`ValueTile` at them like any other point. Take the commands from the device's manual;
     do not guess them. Example: `{ id: power, kind: Boolean, set: "PWR {value}", query: "PWR?", read: "^PWR=(\\d)$" }`.
   - An `HttpDevice` data source (`baseUrl`, `headers`, `points`, `pollSeconds`, `timeoutSeconds`) controls devices over HTTP
     (Shelly, Tasmota, Home Assistant REST). Its device points use the same fields, but `set`/`query` are request lines
     `[METHOD] path-or-URL [body]` (GET if no method; no spaces in the path, use `%20`) and `read` is a regex over the
     response body. `{value}` is URL-encoded in the path and JSON-escaped in a JSON body. Points: `online`, `status`,
     `response` + device points; actions: `send` (a request line), `set`, `toggle`, `refresh`.
     Example: `{ id: power, kind: Boolean, set: "/cm?cmnd=Power%20{value}", query: "/cm?cmnd=State", read: '"POWER\d?":"(ON|OFF)"', onText: "ON", offText: "OFF" }`.
     Put tokens in `headers` only when the user gives one. `headers` and the OBS `password` are secrets: the app stores
     them encrypted and `--export-layout` leaves them out. When you change an exported layout and import it again,
     leave them out too and the saved values are kept (same data source `id`).
   - An `Obs` data source (`host`, `port` 4455, `password`, `audioInputs: [{ id: mic, input: "Mic/Aux" }]`) controls OBS Studio
     through obs-websocket 5. Writable points: `scene` (scene name), `streaming`, `recording`, `connected` and each audio
     input id (true = muted); read-only: `scenes`, `streamTime`, `recordTime`, `status`. Switch scenes with an
     `ActionButton` (`action: set`, `arguments: { point: scene, value: "<exact OBS scene name>" }`); other requests with
     `action: request`, `arguments: { value: SaveReplayBuffer, data: '{"…":…}' }`.
   - A `Metric` data source with `kind: Command` runs a program on the user's PC every interval. Only write one when
     the user asked for that command, and show the command in your summary before importing.
4. **Validate until clean, then check the preview.** Run `--validate-layout`. Each problem is one line:
   `error: projects[0].workflows[1].widgets[2].width: must be between 1 and 8 …`. Fix exactly the reported path and
   validate again. When it passes, the output draws each workflow as a letter grid with a legend
   (`(auto)` marks auto-placed widgets). Check that it matches what the user asked for (for example "to-do list on the
   left, tall"); if not, set explicit `column`/`row`/`width`/`height` and validate again.
   Warnings (for example widgets below the visible rows) do not block importing; mention them.
5. **Confirm, then import.** Show the user the preview and a short summary, and ask before importing. Choose the mode deliberately:
   - `--mode replace` (default) replaces **all** projects/workflows/widgets with the manifest.
     Only use it when the manifest contains everything the user wants to keep, such as an edited full export.
   - `--mode merge` adds the manifest's projects and replaces only projects whose `id` matches.
   - In both modes declared data sources replace the ones with the same `id` (their options, such as to-do items,
     are overwritten) and undeclared data sources are left alone.
   If the import exits with code 3, ask the user to close Corathing and retry. The app writes a `.bak` copy of the
   state file before importing; tell the user its path from the output.

## Templates (gallery entries)

A template is a layout manifest with a top-level `template:` block. The app's template gallery lists them, fills them
in for the user's PC and applies them while the app runs. Rules and code: `src/Shared/Corathing.Contracts.Utils/Manifests/LayoutTemplate.cs`;
bundled examples: `src/Apps/Corathing.Organizer.WPF/Templates/*.yaml` (read one before writing a template).

- Start from a template when the user wants a common board ("a developer dashboard", "a control panel"): copy the
  closest bundled template, change it, validate it. A template file also works directly with `--validate-layout` / `--import-layout`.
- To make a board reusable, or when the user asks for a template, save it as a template in the user's template folder
  (the gallery's "Open my template folder" button shows it; it is `Templates` next to the state file). The gallery shows it after "Reload".
  A user template with the same `template.id` as a bundled one replaces it.
- `template:` holds `id` (lowercase, digits, `-`), `name`, `description`, `category`, `order`, and `translations`
  (`ko: { name, description, category, text: { "Original": "번역" } }`). `text` replaces names, titles and option texts
  that equal the original exactly; ids, point/action names and `@key` references are never translated, nor anything under
  `arguments`, `set`, `query`, `read` or `input` (values that go to a device or program, such as an OBS scene name).
- PC-dependent values are placeholders inside strings: `${folder:documents|downloads|desktop|pictures|music|videos|home|repos}`,
  `${app:<id>}` (ids are in `KnownApps` in LayoutTemplate.cs), `${serial:first}`, `${machine:name}`. A string whose
  placeholder is not found on this PC is left out (a list item or the option). Add `requires: [app:vscode]` to a widget
  that is useless without it, so it is left out instead. `$${` writes a literal `${`. Placeholders work only in templates.
- `--validate-layout` on a template prints what was left out on this PC as warnings.

## Not supported yet

- Applying a layout from the command line while the app is running (the in-app template gallery can).
- Data sources that belong to a single widget (`IsDependentOnWidget`); manifest data sources are always shared.
