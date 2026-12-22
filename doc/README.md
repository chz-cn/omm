# Documentation

This directory contains the sources for Omm's documentation website and the
usage and format guides. Start with the [homepage](index.md).

- `usage.md` describes what the library does and how to use it.
- `directory-map.md` describes the repository layout.
- `format/` holds the Markdown and C# formatting rules.
- `practice/` holds implementation practices, currently including C# guides.
- `docfx.json` configures the DocFX site, `index.md` is its homepage,
  `guide/` holds authored step-by-step pages, and `api/` and `_site/` are
  generated output.

## DocFX pitfall

`doc/docfx.json` scans `**/*.{md,yml}` relative to `doc/`, so any
`README.md` or other contributor-facing Markdown file placed here becomes a
published page and enters site search. The `exclude` list prevents this.

Do not exclude `api/**`: the generated metadata enters the site through
the same content glob, so excluding it removes the whole API reference.
