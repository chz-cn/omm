---
title: Markdown conventions
---

These conventions apply to every Markdown file in the repository, including
`README.md`, the guides under `doc/`, and the notes under `.agents/`. Use
standard Markdown that remains readable and valid without a specific website
generator. Follow the repository's `.editorconfig` for encoding,
indentation, line endings, and final newlines (two-space indentation, LF,
UTF-8, and a final newline). Do not leave trailing whitespace.

## Structure and readability

Documentation site pages put their title in the `title:` field of YAML front
matter at the top of the file, do not write an H1 in the body, and start body
headings at H2. Other standalone documents, such as README files, use one H1.
Add H2 sections when they help readers navigate the content. Keep headings in
sentence case; preserve exact spelling for code, paths, and identifiers.

Prefer short paragraphs. Use lists when the content is a set of parallel
items or steps. Do not force prose into a list. Do not use tables in README
or AGENTS-style files. Use a table elsewhere only when it makes a real
comparison easier to understand.

Leave a blank line around headings, paragraphs, lists, and fenced code blocks.
Do not add blank lines inside a list unless its structure requires them.

## Line length and code

Wrap prose lines at 79 columns. The formatter does not enforce this limit, so
check it when editing prose-heavy files. Follow the relevant language guide
for code inside fenced blocks.

Use fenced code blocks and name the language when it is known. Keep examples
consistent with the documented behavior.

## Links and paths

Use forward slashes in paths. Use links relative to the page that contains
them, because DocFX resolves references from the source page's directory,
and verify that each target exists. A page in a language folder reaches a
shared page by going up to the `doc/` root first, for example
`../../practice/tests.md` from `en/api/`; do not keep a second copy of
`format/` or `practice/` under the language folder. When a file is
referenced inline, link it with its full path relative to the working
directory, or an absolute path, so the destination is unambiguous. Use
standard Markdown links; do not depend on generator-specific link syntax.

## Site pages

Update the `toc.yml` that lists the page you add, remove, or rename.
Entry hrefs in a `toc.yml` are relative to that file: a page in the same
folder uses its file name, and a subfolder uses a trailing slash (`en/`,
`guide/`) to include that folder's `toc.yml`; paths with `../` can reach
pages in other folders. A language folder linked by a directory href
(`en/`, `en/api/`, later `zh/`, `zh/api/`) must have a `toc.yml` whose
first entry is its `index.md`.
