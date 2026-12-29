# Site maintenance

This folder holds the sources for Omm's documentation site. This
`README.md` holds maintenance notes and is not published: `docfx.json`
excludes the top-level `README.md` and `_site/**`, and scans
`**/*.{md,yml}` for every other page and `toc.yml`.

## Layout

- `index.md` is the language landing page. It links English and lists
  shared entry points; it does not list every site page.
- `en/` holds the English site.
  - `en/index.md` is the overview with the guide and API map.
  - `en/guide/` holds the tutorial, usage, and directory map.
  - `en/api/` holds the hand-written API reference: an index page plus
    one page per area.
- `format/` holds the shared format rules.
- `practice/` holds the shared implementation practice notes.
- `zh/` is reserved for the Chinese translation. It does not exist
  until a translation is ready; do not add it or list it in navigation
  before then.

There is no API metadata extraction; every API page is hand-written.

## Build and preview

Run DocFX from the repository root with the `docfx` CLI (`docfx`, not
`dotnet docfx`). Delete the previous output before building, because
DocFX does not remove stale files from `_site/`:

```sh
rm -rf doc/_site
docfx build doc/docfx.json
```

To build and serve the site locally, add `--serve` to the same command:

```sh
rm -rf doc/_site
docfx build doc/docfx.json --serve
```

The output is written to `doc/_site/`. For a stricter check, add
`--warningsAsErrors` to the build command.

## Toc conventions

- A `toc.yml` lives in each folder it navigates. Entry `href` values are
  relative to that `toc.yml`: a page in the same folder uses its file
  name, and a subfolder uses a trailing slash (`guide/`) to include that
  subfolder's `toc.yml`.
- A folder linked by a directory `href` must contain a `toc.yml`. In
  the language tree (`en/`, `en/api/`, and later `zh/`, `zh/api/`) its
  first entry must be `index.md`, so the folder opens on its overview
  page. The shared `format/` and `practice/` trees keep their existing
  `toc.yml` files.
- Add, remove, or rename a page and update the `toc.yml` in its folder.
- `docfx` does not warn about orphan pages: a Markdown page that no
  `toc.yml` lists and no listed page links to builds without an error.
  Check that every new page is listed in a `toc.yml` or linked from a
  page that is.

## Adding a Chinese translation

Add `zh/` only when the translation is ready to publish. Do these steps
together so the site never links to missing pages:

1. Create `zh/index.md`, the Chinese overview mirroring
   `en/index.md`.
2. Create `zh/toc.yml` with `index.md` first, then the guide and API
   folders. Create `zh/guide/toc.yml` and `zh/api/toc.yml`, starting
   `zh/api/toc.yml` with `index.md`.
3. Add the Chinese entry to `doc/toc.yml`.
4. Change the "Chinese — planned" item in `doc/index.md` into a link
   to `zh/index.md`.
5. Link the homepages to each other: `en/index.md` links to
   `../zh/index.md`, and `zh/index.md` links to `../en/index.md`.
6. Translated pages link to their English counterparts, for example
   `../../en/guide/usage.md` from `zh/guide/usage.md`, and update the
   English pages to link back the same way.

Do not copy `format/` or `practice/` into a language folder. They have
one shared copy at `doc/format/` and `doc/practice/`.

## Relative paths

Links are relative to the page or `toc.yml` that contains them. From a
page in a language folder, use as many `../` steps as needed to reach
the `doc/` root, then write the target path from there: for example
`../../practice/csharp/type-design.md` from `en/api/`, or
`../format/markdown.md` from `en/index.md`. Use the same relative-path
style for `format/` and `practice/` in every language; do not introduce
a second form.
