
# Omm

Omm is a .NET 10 class library that builds to a standalone assembly for use by other projects.

## Quick start

Add the built assembly to the consuming project:

```xml
<ItemGroup>
  <ProjectReference Include="../omm/src/Omm/x.csproj" />
</ItemGroup>
```

Or reference the produced `Omm.dll` directly. Build output is written to the artifacts directory described in `Directory.Build.props`.

Build the library:

```shell
dotnet build
```
