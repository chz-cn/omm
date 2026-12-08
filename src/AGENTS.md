# Source Agent Guide

## Directory map

- `Omm/x.csproj` builds the .NET 10 library assembly `Omm.dll`; it declares the package analyzers and the assembly identity.
- `Omm/` holds the library sources; see `Omm/AGENTS.md` for file-level rules and local analyzer exceptions. The folder splits into two namespaces:
  - `Omm/Section.cs` is the only file in namespace `Omm`.
  - `Omm/Sections/` holds every other type in namespace `Omm.Sections`; see `Omm/Sections/AGENTS.md` for that folder's rules.
- The library is delivered as an assembly, not a NuGet package: `IsPackable` stays `false` and no publishing metadata belongs here.

## Coordination

- None

## Working rules

- Treat every public type as part of the consumable assembly surface; renaming or removing one is a breaking change for downstream projects.
- Keep the analyzer package set aligned with `test/Omm/x.csproj` so source and tests report the same diagnostics.
- Keep a folder and its namespace in step. `dotnet_style_namespace_match_folder` requires the namespace to match the folder path, so moving a file into a new subfolder also changes its namespace and its callers' `using` directives.

## Special file standards

- `Omm/x.csproj` carries `AssemblyName` and `RootNamespace`; both must stay `Omm` because consumers reference the assembly by that name.
- Do not add `InternalsVisibleTo`. Every behavior must be reachable through the public API; if a test needs an internal type, the API is missing a seam, so widen the public surface instead.
- Version bumps in `Omm/x.csproj` change the produced assembly version; update the root `README.md` and `docfx/` content when the change is user-visible.

## Common tasks

- Library build: `dotnet build src/Omm/x.csproj`
- Library release build: `dotnet build src/Omm/x.csproj -c Release`
- Locate the produced assembly: `dotnet build src/Omm/x.csproj -c Release -v n` prints the output path under the artifacts directory configured in `Directory.Build.props`.
