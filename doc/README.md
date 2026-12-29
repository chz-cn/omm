# Documentation

This directory contains the sources for Omm's documentation site, the
user guide, the API reference, and the contributor format rules. Start
with the [homepage](index.md).

## Pages

- `index.md` is the site homepage and links every site page.
- `guide/start.md` is the end-to-end tutorial.
- `usage.md` explains concepts, file formats, and limits.
- `api.md` is the hand-written API reference for all public types.
- `directory-map.md` describes the repository layout.
- `format/` holds the documentation, Markdown, README, and C# rules.
- `practice/` holds implementation practice notes.

## DocFX notes

`doc/docfx.json` scans `**/*.{md,yml}` relative to `doc/` and excludes
`_site/**` and the top-level `README.md`, so `doc/README.md` is not a
published page. `format/readme.md` is a separate published page. There is
no API metadata extraction: `api.md` is authored like every other page.
`_site/` is generated output and is ignored by git.

Update the `toc.yml` in the same folder as the page you add, remove, or
rename; each folder's `toc.yml` lists the pages in that folder. For
example, top-level pages use `doc/toc.yml` and C# practice pages use
`doc/practice/csharp/toc.yml`.

## Build and preview

From the repository root, build the site with the DocFX CLI (`docfx`,
not `dotnet docfx`):

```sh
docfx build doc/docfx.json
```

The output is written to `doc/_site/`. Add `--serve` to host the generated
site locally:

```sh
docfx build doc/docfx.json --serve
```
