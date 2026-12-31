---
title: Link
---

Namespace: `Omm.Storage`.

`static class` that builds slice links and reads `omm.map` files from a
repository root.

- `static (string Link, GenerateLinkError Error) Generate (
  string? repository_id, SliceId id)` — validates `repository_id` first,
  then `id`, and returns `omm://{repository_id}/s/{uuid}` with the
  lowercase hyphenated UUID and no newline. A repository id must be 1 to
  50 characters, each a lowercase ASCII letter, digit `0-9`, `-`, `.`, or
  `:`. Returns `(null!, RepositoryIdInvalid)` for a null or invalid
  repository id and `(null!, InvalidUuid)` for an invalid slice id.
- `static (FrozenDictionary<string, string> Entries, ReadMapError Error)
  ReadMap (string root)` — reads `<root>/omm.map` with `FileShare.ReadWrite`
  and returns an ordinal `FrozenDictionary`. The map is streamed in
  4 KiB chunks with 64-bit file offsets and has no size limit. Lines end
  with `\n`; blank lines are skipped and the final line may omit its
  newline. A non-blank line is `repository_id`, one space, then non-empty
  map info; the map info may contain spaces and is kept verbatim after
  the first space. Content is strict UTF-8; a BOM as the first character,
  a `\r`, invalid UTF-8, a trailing space, or a line without a valid
  separator returns `MapMalformed`. A repository id that is not 1 to 50
  characters of lowercase letters, digits `0-9`, `-`, `.`, and `:` returns
  `RepositoryIdInvalid`; a repeated id returns `DuplicateRepositoryId`.
  An unusable root or a missing root directory returns `RepositoryNotFound`;
  a root directory without `omm.map` returns `MapNotFound`; a root that
  exists as a file and other I/O failures (`PathTooLongException`,
  `IOException`, `UnauthorizedAccessException`, `NotSupportedException`,
  `SecurityException`) return `IoFailure`.
- `static (string MapInfo, ReadMapError Error) GetMapInfo (
  string root, string? repository_id)` — validates `repository_id`
  first (`RepositoryIdInvalid`), reads the map, passes map errors
  through, and returns the matching map info or
  `(null!, RepositoryIdNotFound)` when the id is absent.

On failure the value slot is `null!`.

## GenerateLinkError

`: sbyte` error enum for `Link.Generate`.

- `None = 1` — the link was generated.
- `RepositoryIdInvalid = 2` — `repository_id` is null or does not match
  1 to 50 characters from `a-z`, `0-9`, `-`, `.`, and `:`.
- `InvalidUuid = 3` — `id.IsValid` is false (version or variant bits are
  wrong).

## ReadMapError

`: sbyte` error enum for `Link.ReadMap` and `Link.GetMapInfo`.

- `None = 1` — the map was read, or the requested entry was found.
- `RepositoryNotFound = 2` — `root` is null, blank, or contains invalid
  path characters, or the root directory does not exist.
- `MapNotFound = 3` — the root directory exists but `omm.map` does not.
- `MapMalformed = 4` — the map contains invalid UTF-8, a leading BOM, a
  `\r`, a trailing space on a line, or a non-blank line without a
  repository id and a non-empty map info separated by one space.
- `RepositoryIdInvalid = 5` — a map line's repository id, or the
  `repository_id` argument of `GetMapInfo`, fails the repository-id
  syntax.
- `DuplicateRepositoryId = 6` — the map contains the same repository id
  more than once (ordinal comparison).
- `RepositoryIdNotFound = 7` — the requested id is not in a valid map;
  returned only by `Link.GetMapInfo`.
- `IoFailure = 8` — an I/O failure other than the cases above, including
  a root that exists as a file, a path that is too long, access denied,
  an unsupported path, or another file-system error.
