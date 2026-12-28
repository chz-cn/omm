# Documentation

This directory contains the sources for Omm's documentation site, the
user guide, the API reference, and the contributor format rules. Start
with the [homepage](index.md).

## Pages

- `index.md` is the site homepage and links every section.
- `guide/start.md` is the end-to-end tutorial.
- `usage.md` explains concepts, file formats, and limits.
- `api.md` is the hand-written API reference for all public types.
- `directory-map.md` describes the repository layout.
- `format/` holds the documentation, Markdown, README, and C# rules.
- `practice/` holds implementation practice notes.

## DocFX notes

`doc/docfx.json` scans `**/*.{md,yml}` relative to `doc/` and excludes
`_site/**` and `**/README.md`, so contributor README files do not become
published pages. There is no API metadata extraction: `api.md` is authored
like every other page. `_site/` is generated output and is ignored by
git.

Update `doc/toc.yml` (or the nearest `toc.yml` under a section folder)
when adding, removing, or renaming a page.
