# Configuration and paths

English | [中文](../../zh/api/configuration-and-paths.md)

Namespaces: `Omm.Configuration` (`ConfigFile`) and `Omm.Paths`
(`PathRules`).

## ConfigFile

`static class` that resolves the configuration path and loads the
default append style.

- `static (SliceAppend Append, CreateSliceError Error)
  TryLoadDefaultAppend ()` — resolves the path with
  `PathRules.TryGetFullPath (GetConfigPath ())`; a null result returns
  `(default, ConfigPathInvalid)`. Opens the file with `FileMode.Open`,
  `FileAccess.Read`, and `FileShare.ReadWrite`. A missing file or
  directory returns `(default, None)`, meaning no configured style. A
  file of at least 2 MiB returns `(default, ConfigTooLarge)`. Reads the
  file as strict UTF-8 `\n`-separated lines. Blank lines are allowed; a
  non-blank line must be a syntactically valid `key: value` line in the
  shared YAML subset, otherwise the result is `ConfigMalformed`. Only
  the exact lowercase `append` key is used; other syntactically valid
  keys are ignored (their values are not checked). `append` must appear
  at most once and its value must be exactly `None`, `divider`, or
  `timestamp` (case-sensitive, within the value buffer); otherwise the
  result is `ConfigMalformed`. A missing `append` key returns
  `(default, None)`. `IOException`, `UnauthorizedAccessException`, and
  `SecurityException` return `IoFailure`;
  `PathTooLongException` and `NotSupportedException` return
  `ConfigPathInvalid`.
- `static string GetConfigPath ()` — returns the `OMM_CONFIG`
  environment variable when it is non-empty; otherwise returns
  `<profile>/.config/omm/config.yml`, choosing `<profile>` from the
  first non-whitespace of `HOME`, `USERPROFILE`, and the user profile
  folder. Does not validate or resolve the path.

## PathRules

`static class` for path validation and normalization.

- `static string? TryGetFullPath (string path)` — returns `null` when
  `IsUsablePath (path)` is false, when `Path.GetFullPath` throws
  `NotSupportedException`, `PathTooLongException`, `SecurityException`,
  or `IOException`, or when the resolved path fails the platform limits.
  On Windows the full path must be at most 32767 characters, each
  component at most 255 characters, and `:` is allowed only as a drive
  separator (`X:\` or `X:/`). On other systems the UTF-8 byte length must
  be under 4096 and each component at most 255 UTF-8 bytes. Returns the
  absolute path otherwise.
- `static bool IsUsablePath (string path)` — true when `path` is not
  null or whitespace and contains no invalid path character. In addition
  to `Path.GetInvalidPathChars`, on Windows it rejects `:` except as a
  drive separator and rejects `Path.GetInvalidFileNameChars` other than
  `\` and `/`. It does not check existence, length, or component limits.
