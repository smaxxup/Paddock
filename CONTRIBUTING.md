# Contributing to Paddock

Thanks for your interest! Bug reports, ideas, documentation fixes, translations, widgets and code are all welcome.

## Reporting bugs and ideas

- Search the existing issues first.
- Use the issue templates. For bugs, the Windows version, display scaling, monitor setup and an excerpt of
  `%APPDATA%\Paddock\paddock.log` help enormously.
- Remove personal data (file names, paths, host names, tokens, ICS links) from logs and configs before posting.
- Security problems: please do **not** open a public issue, see [SECURITY.md](SECURITY.md).

## Development setup

- Windows 10/11
- [.NET 10 SDK](https://dotnet.microsoft.com/download)
- A recent Visual Studio, Rider or VS Code with the C# Dev Kit

```powershell
dotnet build -c Release
dotnet test tests\Paddock.Core.Tests
powershell -ExecutionPolicy Bypass -File tests\integration.ps1
```

While developing, run Paddock with a separate config so your own desktop layout stays untouched:

```powershell
.\src\Paddock.App\bin\Debug\net10.0-windows\Paddock.exe --config "$env:TEMP\paddock-dev" --keep-explorer-icons
```

Only one instance per user runs at a time – quit your regular Paddock first, or use the render-test mode
(`--render-test <dir>`), which may run beside it.

## Project principles

Please keep these in mind; pull requests that break them will not be merged.

1. **No code in other processes.** No DLL injection, no hooks that load into other processes, no patching or
   subclassing of Explorer windows. Paddock talks to the desktop only through public window and shell APIs from its own
   process (see [docs/architecture.md](docs/architecture.md)).
2. **The desktop must always come back.** Anything that hides or changes Explorer state must be undone on exit, on
   crash and on Explorer restart.
3. **Never lose user data.** Config changes go through `ConfigStore` (atomic writes + backups). File operations go
   through `FileOps` (shell dialogs, recycle bin, never overwrite).
4. **No telemetry, no network access by Paddock itself.** Only widgets the user configures may access the network.
5. **Do not block the UI thread.** I/O is async or on a worker; icons load on the STA icon thread.
6. **Logic belongs in `Paddock.Core`** when it can be tested without UI – and then it gets unit tests.
7. **Plugin API stability.** `Paddock.Plugins.Abstractions` is a public contract. Additive changes only, with default
   interface implementations; breaking changes need a major version bump and discussion first.

## Coding guidelines

- C# with nullable reference types enabled; follow the existing style (file-scoped namespaces, `var`, expression-bodied
  members where they help readability).
- Comments explain *why*, not *what*.
- Keep P/Invoke declarations in `Interop/Native.cs` (or next to the single caller if very specific).
- Config changes: add properties with sensible defaults; if the meaning of existing data changes, bump
  `AppConfig.CurrentSchemaVersion` and add a migration in `ConfigStore.Migrate` plus a test. New enum values need a new schema
  version, too: older versions cannot read them and would take the file for damaged.
- Update the docs (`docs/configuration.md`, user guides) when you add or change settings or interactions.
- UI texts and log messages exist in German and English, side by side: `L.T("Einstellungen", "Settings")` in C#,
  `{l:T 'Einstellungen', 'Settings'}` in XAML. Always add both, keep them short, and do not store them in `static` fields
  (the language can change while Paddock runs).

## Pull requests

1. Fork, create a branch (`feature/…`, `fix/…`).
2. Keep PRs focused – one topic per PR.
3. Make sure `dotnet build` has no warnings you introduced, and that unit tests pass. Run `tests\integration.ps1`
   locally for changes to the app; CI cannot run it.
4. Add an entry under *Unreleased* in [CHANGELOG.md](CHANGELOG.md).
5. Describe what you changed and how you tested it (Windows version, scaling, monitors).
6. Screenshots: use a clean test desktop without personal files.

## Writing widgets

New widgets can usually be built as plugins without touching Paddock itself – see [docs/plugins.md](docs/plugins.md).
Built-in widgets must have no heavy dependencies, respect `SetPaused`, and document their settings in
[docs/builtin-plugins.md](docs/builtin-plugins.md).

## License

By contributing you agree that your contributions are licensed under the [MIT License](LICENSE).
