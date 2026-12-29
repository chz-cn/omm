# Directory map

This page describes how the repository is laid out.

## Source

- `src/` holds production projects.
  - `src/Omm/x.csproj` builds the .NET 10 `Omm` library. The library
    stores slices as Markdown files in a repository directory.
  - Source folders follow namespaces:
    - `Storage/` — `Repository` (repository operations), `Atomic`
      (temporary files, locks, commits, handle primitives), and `Link`
      (links and `omm.map`).
    - `Slices/` — `SliceId`, `SliceMeta`, `ArchivedSliceMeta`,
      `SliceAppend`, `SliceAppendText`, `SliceStyle`, `Timestamp`, and
      `Result.cs` with the error enums other than the two Link enums,
      `CreateSliceResult`, and `ReadSliceResult`.
    - `Format/` — `SliceFrontMatter` and its parser, plus the
      `SliceFrontMatterFields`, `SliceFrontMatterLines`, and
      `SliceFrontMatterLayout` value types.
    - `Configuration/` — `ConfigFile`, which resolves the config path and
      loads the default append style.
    - `Paths/` — `PathRules`, path validation and normalization.
    - `Yaml/` — low-level incremental parser protocol types used by the
      front matter and configuration parsers.
  - The library does not throw for expected failures; operations return
    error enums. All error enums live in `Slices/Result.cs`, except
    `GenerateLinkError` and `ReadMapError` in `Storage/Link.cs`.
- `test/` holds the test project.
  - `test/Omm/x.csproj` is a Microsoft Testing Platform executable using
    xUnit v3 and references the library project.
  - Test folders group the areas they cover: `Configuration/`, `Format/`,
    `Slices/`, and `Storage/`. The library's `Paths/` and `Yaml/` folders
    have no dedicated test folders. Shared helpers and assembly setup
    live at the project root.

## Build files

- `Omm.slnx` groups the library and test projects for root-level builds.
- Every project file is named `x.csproj`; the directory name identifies
  the project.
- `Directory.Build.props` sets the target framework, language version,
  analyzers, XML documentation generation, and artifact output. Build
  artifacts go to the system temporary directory's `build/` folder, with
  names derived from the project path so `x.csproj` projects do not
  collide.
- `global.json` selects the Microsoft Testing Platform runner for tests.

## Documentation

- `doc/` holds the authored documentation site sources.
  - `index.md` is the language landing page; it links English and lists
    shared format and practice entry points. It does not list every
    site page.
  - `en/` holds the English site.
    - `en/index.md` is the overview with the guide and API map.
    - `en/guide/start.md` is the end-to-end tutorial.
    - `en/guide/usage.md` covers concepts, formats, and behavior limits.
    - `en/guide/directory-map.md` is this page.
    - `en/api/index.md` is the hand-written API reference overview; the
      other `en/api/*.md` pages document the public types by area.
  - `README.md` holds site maintenance notes for this folder and is not
    published.
  - `format/` holds the documentation, Markdown, README, and C# format
    rules.
  - `practice/` holds implementation practice notes.
  - `toc.yml` files under `doc/`, `doc/en/`, `doc/en/guide/`,
    `doc/en/api/`, `doc/format/`, `doc/practice/`, and
    `doc/practice/csharp/` define site navigation.
  - `docfx.json` configures the DocFX site; build and preview commands
    are in `doc/README.md`. It does not extract API metadata; the API
    reference is authored under `doc/en/api/`.
  - `_site/` is generated output and is ignored by git.
- Every documentation page and `toc.yml` file is authored Markdown or
  YAML; there is no generated API output.

## Other files

- `.agents/` holds agent-facing skills and task notes.
- `.editorconfig` configures formatting and analyzer severities.
- `.gitattributes` sets line endings.
- `.gitignore` excludes generated output (`doc/_site/`, `**/obj/`,
  `TestResults/`).
- `LICENSE` declares Apache-2.0.
- `README.md` is the repository entry point.
