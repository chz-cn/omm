# Repository Agent Guide

## Directory map

- Architecture map:
  - `src/Omm/x.csproj` builds the .NET 10 `Omm` library assembly, a session memory manager that reads and writes Markdown session files under a configured root.
  - Within the library, `OmmSession` is the single entry point and is a value type holding only the root path; it creates, reads, edits, archives, and reports on sessions directly. `OmmConfiguration` resolves the root, `SessionDocument` parses and writes one file, `Section` is the ordered section map, `OmmError` is the error vocabulary every operation returns, and `SessionMeta`, `SessionResult`, and `SessionStatus` are the returned value types. The `Omm` namespace holds `Section` alone; every other type lives in `Omm.Sections`.
  - `src/Omm/Sections/` holds every type in namespace `Omm.Sections`; see `src/Omm/Sections/AGENTS.md`.
  - Nothing in the library throws; failures come back as an `OmmError` value beside the result.
  - `test/Omm/x.csproj` is the Microsoft Testing Platform test executable and references the library.
  - `Omm.slnx` groups the library and test projects for root-level builds.
  - Every project file is named `x.csproj`; repeating the directory name in the filename adds no useful information. Project identity comes from its directory and project metadata.
  - Build artifacts go to the system temporary directory's `build/` subdirectory. `Directory.Build.props` derives each artifact name from the project-relative path so projects named `x.csproj` do not collide.
  - `docfx/` builds the reader guides and API reference.
- `docfx/` contains authored documentation and site-generation configuration; see `docfx/AGENTS.md` for directory-specific rules.
- `src/` contains production projects; see `src/AGENTS.md` for directory-specific rules.
- `test/` contains test projects; see `test/AGENTS.md` for directory-specific rules.
- `GLOSSARY.md` defines the project vocabulary; read it before naming a type or writing documentation, because each entry also says what the term is not.
- `.agents/` holds agent-facing working notes; see `.agents/AGENTS.md` for the style decisions and mistakes that shaped this repository.
- Small root files: `.editorconfig` configures formatting and analyzers; `.gitattributes` sets line endings; `.gitignore` excludes generated and temporary content; `Directory.Build.props` sets shared build properties; `global.json` selects the SDK and test runner; `LICENSE` declares Apache-2.0.

## Coordination

- Before making changes, run `git status --short` and inspect staged and working-tree diffs to understand existing work.
- In a shared workspace, declare the files or module you own before editing to avoid simultaneous changes to the same area.
- Claim work by subsystem; coordinate cross-module changes with the relevant owners and clarify responsibilities.
- Leave other agents' changes untouched. Confirm ownership and coordinate with the owner before changing shared work.
- If changes overlap or conflict, pause the affected work and preserve both versions until ownership is clarified.

## Working rules

- Follow `Directory.Build.props` and `.editorconfig` because they define the repository's .NET, language, nullable, and analyzer settings.
- Add focused tests when behavior changes because existing tests are the primary safeguard against regressions.
- Keep the public API and documentation in sync because the DocFX site describes the library surface.
- The library targets consumers that reference `Omm.dll`, so avoid introducing project kinds or package metadata that only make sense for a published NuGet package.
- Make changes to generated output at its source—the relevant code or configuration—and regenerate it to keep outputs consistent with their inputs.

## Special file standards

- The root `README.md` is included by `docfx/index.md`; rebuild the site and review its landing page after changing it.
- Update `Omm.slnx` whenever a project is added or removed.
- Changes to `Directory.Build.props` affect every project; validate with a full build.
- Changes to `global.json` can alter test discovery and filters; verify the test runner after editing it.
- Changes to `.editorconfig` can affect formatting and analyzers across projects; run formatting and build validation.
- After changing `.gitattributes` or `.gitignore`, inspect `git status --short` and diffs for unintended line-ending or ignore changes.
- Keep license metadata consistent with `LICENSE`.
- Use standard Markdown headings and lists; do not use tables in README or AGENTS files.

### `README.md`

- Write README files for readers: describe the component's purpose, capabilities, and basic usage at a high level.
- Keep the root README focused on the public assembly; put directory-specific overviews in child README files.
- In code directories, list a few important or commonly used APIs declared in directly contained source files, with a brief explanation of each.
- Avoid file inventories and internal implementation details; point readers to source or API documentation for specifics.
- Include concise, copyable examples of public usage. Put repository build, test, formatting, and validation commands in `AGENTS.md`.

### `AGENTS.md`

- Write for coding agents: explain what the code does and how its components fit together, then document coordination, working constraints, special file handling, and validation tasks.
- Write all prose in English; retain proper nouns, paths, identifiers, commands, and code as written.
- Use an H1 title `{Directory} Agent Guide`, followed by these five H2 sections in order: `Directory map`, `Coordination`, `Working rules`, `Special file standards`, and `Common tasks`. The H1 title is not a section.
- In `Directory map`, list every maintained direct file and subdirectory with its responsibilities and key constraints; omit `README.md`, `AGENTS.md`, generated files, and build artifacts. For each subdirectory, point to its `AGENTS.md`.
- Include a compact architecture map that shows component responsibilities and dependencies or data flow; use nested lists, not a table.
- Use unordered lists and write `- None` for an empty section.
- State constraints in plain, direct English; include a practical alternative when it clarifies the rule.
- Use forward slashes (`/`) consistently in paths, including Windows command examples.
- Child `AGENTS.md` files inherit this root file; child rules take precedence in case of conflict. Children add only local rules, do not repeat rules already stated here, and keep common build, test, style, and workflow rules in this root file.
- In `Working rules`, include only rules specific to that directory or explicit overrides of this file.
- In `Special file standards`, identify files requiring special handling, explain why they are special, and state what to check when changing them.
- In `Common tasks`, provide copyable commands for relevant tools and scripts; use focused filters for minimum tests and unfiltered commands for full test suites.
- Keep guidance concise and actionable; avoid generic filler.

## Common tasks

- Minimum targeted test: `dotnet test test/Omm/x.csproj --no-restore --filter-class Test.SectionTests` runs only the section map test class.
- Full build: run `dotnet build` from the repository root to restore and build the solution.
- Full test suite: `dotnet test test/Omm/x.csproj --no-restore` runs all tests; the solution file itself is not a test project.
- Formatting check: `dotnet format Omm.slnx --verify-no-changes --no-restore` checks formatting against `.editorconfig` without writing changes.
- Strict code review check: `dotnet format --severity info --verify-no-changes` reports formatting and analyzer diagnostics down to informational severity without changing files.
- Documentation build: `docfx docfx/docfx.json` generates the site; on a new environment, install DocFX with `dotnet tool install -g docfx`, or update it with `dotnet tool update -g docfx`.
- Analyzer validation: solution builds run the configured .NET and third-party analyzers; the repository has no standalone lint script.
