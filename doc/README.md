# Site maintenance

This folder holds the sources for Omm's documentation site. This
`README.md` holds maintenance notes and is not published: `docfx.json`
excludes the top-level `README.md` and `_site/**`, and scans
`**/*.{md,yml}` for every other page and `toc.yml`.

## Layout

- `index.md` is the language landing page. It links English and Chinese
  and lists shared entry points; it does not list every site page.
- `en/` holds the English site.
  - `en/index.md` is the overview with the guide and API map.
  - `en/guide/` holds the tutorial, usage, PowerShell module, and
    directory map.
  - `en/api/` holds the hand-written API reference: an index page plus
    one page per area.
- `zh/` holds the Chinese translation of the English site.
  - `zh/index.md` mirrors `en/index.md`.
  - `zh/guide/` holds the translated tutorial, usage, PowerShell
    module, and directory map.
  - `zh/api/` holds the translated API reference: an index page plus
    one page per area.
- `format/` holds the shared format rules.
- `practice/` holds the shared implementation practice notes.

There is no API metadata extraction; every API page is hand-written.

Every published page starts with YAML front matter whose `title:` field
holds the page title; do not write an H1 in the page body, and start
body headings at H2.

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
  the language tree (`en/`, `en/api/`, `zh/`, `zh/api/`) its first
  entry must be `index.md`, so the folder opens on its overview page.
  The shared `format/` and `practice/` trees keep their existing
  `toc.yml` files.
- Add, remove, or rename a page and update the `toc.yml` in its folder.
- `docfx` does not warn about orphan pages: a Markdown page that no
  `toc.yml` lists and no listed page links to builds without an error.
  Check that every new page is listed in a `toc.yml` or linked from a
  page that is.

## Chinese translation

The Chinese site under `zh/` mirrors the English site under `en/`. Keep
both trees in sync when adding, changing, or removing pages:

1. `doc/index.md` is the language entry: it links `en/index.md` and
   `zh/index.md`. Do not add a Chinese entry to the root `doc/toc.yml`;
   it lists only `format/` and `practice/`.
2. The language entry is `doc/index.md` and its Languages section; do
   not add a per-page language switch line (`English | 中文`) to pages
   in `en/` or `zh/`. Readers switch languages through that landing
   page, site search, or direct URLs.
3. Each language tree has its own `toc.yml` files: `en/toc.yml`,
   `en/guide/toc.yml`, `en/api/toc.yml`, `zh/toc.yml`,
   `zh/guide/toc.yml`, and `zh/api/toc.yml`. The `toc.yml` files for
   `zh/` and `zh/api/` start with `index.md`, and they list the same
   pages as their English counterparts.
4. A translated page links to the other translated pages under `zh/`
   with the same relative paths, such as `../api/repository.md` from
   `zh/guide/usage.md`. Links to shared `format/` and `practice/` pages
   go through the `doc/` root, such as
   `../../practice/tests.md` from `zh/guide/usage.md`.
5. Keep code blocks, identifiers, paths, and error names unchanged.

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
