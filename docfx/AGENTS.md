# docfx Agent Guide

## Directory map

- Architecture map:
  - Project XML documentation supplies the API reference, while `guide/` supplies authored user pages.
  - DocFX combines both sources according to `docfx.json` and writes the generated site to `_site/`.
- `docfx.json` configures API metadata inputs, Markdown/YAML scanning, and `_site` output; these paths determine the generated site content.
- `index.md` is the site homepage and includes the root `README.md`; keep relative references valid.
- `toc.yml` links the guide and API sections; keep both target paths valid.
- `guide/` contains authored pages; see `guide/AGENTS.md` for directory-specific rules.

## Coordination

- Coordinate public API documentation changes with the agent editing `src/Omm` because documentation must match the produced assembly.

## Working rules

- Keep authored pages, navigation, and DocFX configuration in sync because the site scans Markdown and YAML files according to `docfx.json`.
- Use links relative to the source page because DocFX resolves paths from the page's directory.
- Edit project XML documentation, Markdown, or DocFX configuration rather than generated API metadata or site files, then regenerate the output to avoid losing manual changes.

## Special file standards

- `docfx.json` selects project metadata inputs and `_site` output; check `src` and output paths when editing because these settings control the entire site build.
- `index.md` is the site homepage and includes the root `README.md`; references are relative to this directory and must remain valid.
- `toc.yml` defines top-level navigation for the guide and API; every target must exist to keep navigation working.
- `guide/` contains authored user documentation; see `guide/AGENTS.md` for page-specific rules.
- `api/` and `_site/` are Git-ignored generated output; their sources are project XML comments and DocFX configuration.

## Common tasks

- Minimum documentation check: `docfx docfx/docfx.json` generates the site and checks navigation and metadata.
- Install or update DocFX: use `dotnet tool install -g docfx` for a first-time installation and `dotnet tool update -g docfx` to update it.
- Full source validation: run `dotnet build Omm.slnx --no-restore`, then `dotnet test test/Omm/x.csproj --no-restore`.
