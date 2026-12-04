# uSync.Automate

[![uSync.Automate versions](https://releases.jumoo.co.uk/badges/versions/uSync.Automate.svg)](https://releases.jumoo.co.uk/package.html?name=uSync.Automate)
[![uSync.Automate downloads](https://releases.jumoo.co.uk/badges/downloads/uSync.Automate.svg)](https://www.nuget.org/packages/uSync.Automate)

[![uSync.Automate.Actions](https://img.shields.io/nuget/vpre/uSync.Automate.Actions?label=uSync.Automate.Actions)](https://www.nuget.org/packages/uSync.Automate.Actions)
[![uSync.Automate.Actions.Complete](https://img.shields.io/nuget/vpre/uSync.Automate.Actions.Complete?label=uSync.Automate.Actions.Complete)](https://www.nuget.org/packages/uSync.Automate.Actions.Complete)

uSync support for [Umbraco.Automate](https://jumoo.co.uk/) — sync Automate workspaces, groups and
automations between environments as XML files, and drive uSync from Automate workflows.

This repo contains three packages:

- **uSync.Automate** — uSync handlers and serializers for Automate's `Workspace`, `WorkspaceGroup`
  and `Automation` settings, so they export to disk and travel between servers the same way
  content types, data types and other uSync-managed settings do.
- **uSync.Automate.Actions** — Umbraco.Automate actions and triggers that run uSync import/export/report
  operations from a workflow, and fire workflows from uSync events.
- **uSync.Automate.Actions.Complete** — Umbraco.Automate actions and triggers for uSync.Complete's
  publisher: push/pull content, media and settings items to/from another server, create a restore
  point, and trigger workflows when a push/pull is received.

`Connection`s are deliberately **not** synced — see the design notes below. Automations and
workspaces reference connections by alias and report when one is missing on the target server.

## Status

Beta — published to NuGet, not yet stable.

## Building

```
dotnet restore
dotnet build
```

See `dist/build-package.ps1` for packaging.

## License

[MPL-2.0](LICENSE)
