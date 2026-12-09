# Markdown format

These rules apply to every Markdown file in this repository, including
`README.md`, the guides under `doc/`, and the notes under `.agents/`.

## Headings and lists

- Use standard Markdown headings and lists. Do not use tables in README or
  AGENTS-style files.
- Use an H1 title, then H2 sections in a deliberate order. A README opens
  with a short description before its first H2.
- Keep headings sentence case. Code, paths, and identifiers keep their exact
  spelling.

## Line length

- Wrap prose at 80 columns. The formatter does not enforce this limit, so
  check it by hand when editing prose-heavy files.
- Code blocks follow the line length rules of the language they contain; see
  the C# rules for C# samples.

## Whitespace

- Use two spaces for indentation, LF line endings, and UTF-8 with a final
  newline. These come from `.editorconfig` for `[*]`.
- Do not leave trailing whitespace.
- Put one blank line around headings, lists, fenced blocks, and paragraphs.

## Links and paths

- In prose, use forward slashes (`/`) for paths, including Windows examples.
- Use links relative to the page that contains them, because DocFX resolves
  references from the source page's directory.
- When a file is referenced inline, link it with its full path relative to
  the working directory, or an absolute path, so the destination is
  unambiguous.

## Site pages

- Update `doc/toc.yml` when adding, removing, or renaming a page under `doc/`.
