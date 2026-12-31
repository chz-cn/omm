# Omm

Omm is a small .NET 10 library that stores agent memory as plain Markdown
slice files in one repository directory. The files are the source of truth:
every slice can be read with a text editor, and Omm adds validated front
matter, safe writes, and links on top of them.

## Features

- A repository layout with slices under `src/`, identities under
  `identities/`, persistent lock files under `lock/`, and temporary files
  under `tmp/`.
- Slice files with a small front matter block (`identity`, `created`,
  optional `append`, optional `archived`) and an unparsed body.
- Append styles: `None`, `divider` (horizontal rule), and `timestamp`
  (UTC quote line plus rule).
- One-way archiving that keeps unknown front matter fields and the raw body.
- Atomic writes through a temporary file and `File.Move`, plus per-slice
  lock files with retries.
- Slice links in the form `omm://{repository_id}/s/{uuid}` and lookup in an
  `omm.map` file.
- Expected failures are returned instead of thrown: most operations
  return an error enum with `None = 1` beside their result, while parser
  and formatting helpers return `default`, `0`, or `false`.

## Requirements

- .NET 10 SDK

## Build and test

```sh
dotnet build Omm.slnx
dotnet test Omm.slnx
```

## Documentation

- [Getting started](doc/en/guide/start.md): a short end-to-end tutorial.
- [Usage](doc/en/guide/usage.md): concepts, file formats, and behavior
  limits.
- [API reference](doc/en/api/index.md): every public type and member.
- [Directory map](doc/en/guide/directory-map.md): how the repository is
  laid out.
- [Library README](src/Omm/README.md): library structure and constraints.
- [PowerShell module](src/psmodule/README.md): install and use Omm from
  PowerShell.
- [Test README](test/Omm/README.md): how the tests are organized.
- [Documentation home](doc/index.md): entry point for the site pages.

## License

Apache-2.0. See [LICENSE](LICENSE).
