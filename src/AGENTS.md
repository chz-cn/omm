# Source Agent Guide

## Directory map

- `Omm/x.csproj` builds the .NET 10 library assembly `Omm.dll`; it declares the package analyzers and the assembly identity.
- `Omm/` holds the library source files; namespace `Omm` maps to this folder.
- The library is delivered as an assembly, not a NuGet package: `IsPackable` stays `false` and no publishing metadata belongs here.

## Coordination

- None

## Working rules

- Treat every public type as part of the consumable assembly surface; renaming or removing one is a breaking change for downstream projects.
- Keep the analyzer package set aligned with `test/Omm/x.csproj` so source and tests report the same diagnostics.

## Special file standards

- `Omm/x.csproj` carries `AssemblyName` and `RootNamespace`; both must stay `Omm` because consumers reference the assembly by that name.
- `Omm/x.csproj` declares `InternalsVisibleTo` for the test assembly `x`, so tests can reach `SessionDocument` and the mutators on `SectionCollection`. Keep that entry aligned with the test project; removing it breaks the tests that cover file parsing.
- Version bumps in `Omm/x.csproj` change the produced assembly version; update the root `README.md` and `docfx/` content when the change is user-visible.

## Common tasks

- Library build: `dotnet build src/Omm/x.csproj`
- Library release build: `dotnet build src/Omm/x.csproj -c Release`
- Locate the produced assembly: `dotnet build src/Omm/x.csproj -c Release -v n` prints the output path under the artifacts directory configured in `Directory.Build.props`.
