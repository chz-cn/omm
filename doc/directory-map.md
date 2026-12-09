# Directory map

This page describes the layout of the repository.

- `src/` holds the production projects.
  - `src/Omm/x.csproj` builds the .NET 10 `Omm` library assembly, a session
    memory manager that reads and writes Markdown session files under a
    configured root.
  - Within the library, `OmmSession` is the single entry point and is a value
    type holding only the root path; it creates, reads, edits, archives, and
    reports on sessions directly. `OmmConfiguration` resolves the root,
    `SessionDocument` parses and writes one file, `Section` is the ordered
    section map, `OmmError` is the error vocabulary every operation returns,
    and `SessionMeta`, `SessionResult`, and `SessionStatus` are the returned
    value types. The `Omm` namespace holds `Section` alone; every other type
    lives in `Omm.Sections`.
  - `src/Omm/Sections/` holds every type in namespace `Omm.Sections`.
  - Nothing in the library throws; failures come back as an `OmmError` value
    beside the result.
- `test/Omm/x.csproj` is the Microsoft Testing Platform test executable and
  references the library.
- `Omm.slnx` groups the library and test projects for root-level builds.
- Every project file is named `x.csproj`; repeating the directory name in the
  filename adds no useful information. Project identity comes from its
  directory and project metadata.
- Build artifacts go to the system temporary directory's `build/`
  subdirectory. `Directory.Build.props` derives each artifact name from the
  project-relative path so projects named `x.csproj` do not collide.
- `doc/` holds authored documentation and site-generation configuration.
  - `doc/` contains usage guides, this directory map, and `format/` rules.
    It is built into a site by DocFX.
  - `doc/index.md` is the site homepage and links to `doc/usage.md`.
  - `doc/docfx.json` configures API metadata inputs, Markdown/YAML scanning,
    `_site` output, and the `exclude` list.
  - `doc/toc.yml` links the usage, directory map, format, guide, and API
    sections.
  - `doc/guide/` holds authored step-by-step pages.
  - `doc/format/` holds the Markdown and C# formatting rules.
  - `api/` and `_site/` are generated output; their sources are project XML
    comments and DocFX configuration.
- `.agents/` holds agent-facing working notes and skills.
- Small root files: `.editorconfig` configures formatting and analyzers;
  `.gitattributes` sets line endings; `.gitignore` excludes generated and
  temporary content; `Directory.Build.props` sets shared build properties;
  `global.json` selects the SDK and test runner; `LICENSE` declares
  Apache-2.0.
