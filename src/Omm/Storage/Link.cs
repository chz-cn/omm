// Copyright (c) 2026 chz-cn
// SPDX-License-Identifier: Apache-2.0

using System;
using System.Collections.Frozen;
using System.Collections.Generic;
using System.IO;
using System.Security;
using System.Text;

using Microsoft.Win32.SafeHandles;

using Omm.Paths;
using Omm.Slices;

using Dict = System.Collections.Frozen.FrozenDictionary<string, string>;

namespace Omm.Storage;

/// <summary>Reports the outcome of generating a slice link.</summary>
public enum GenerateLinkError : sbyte {
  /// <summary>The link was generated.</summary>
  None = 1,
  /// <summary>The repository identifier is not valid.</summary>
  RepositoryIdInvalid = 2,
  /// <summary>The slice identifier is not a valid version-4 UUID.</summary>
  InvalidUuid = 3,
}

/// <summary>Reports the outcome of reading a repository map.</summary>
public enum ReadMapError : sbyte {
  /// <summary>The map was read.</summary>
  None = 1,
  /// <summary>The repository root could not be found.</summary>
  RepositoryNotFound = 2,
  /// <summary>The map file does not exist.</summary>
  MapNotFound = 3,
  /// <summary>The map file is malformed.</summary>
  MapMalformed = 4,
  /// <summary>A repository identifier is not valid.</summary>
  RepositoryIdInvalid = 5,
  /// <summary>A repository identifier appears more than once.</summary>
  DuplicateRepositoryId = 6,
  /// <summary>The requested repository identifier is not in the map.</summary>
  RepositoryIdNotFound = 7,
  /// <summary>A file-system operation failed.</summary>
  IoFailure = 8,
}

/// <summary>Builds slice links and reads repository map files.</summary>
public static class Link {
  private const string MapFileName = "omm.map";
  private const int MaxRepositoryIdLength = 50;
  private const int MapBufferSize = 4096;

  private static readonly UTF8Encoding _strict_utf8 = new (false, true);

  /// <summary>Generates an Omm link for a slice in a repository.</summary>
  /// <param name="repository_id">The repository identifier.</param>
  /// <param name="id">The slice identifier.</param>
  /// <returns>The generated link and outcome.</returns>
  public static (string Link, GenerateLinkError Error) Generate (
    string? repository_id,
    SliceId id
  ) {
    if (repository_id is null || !IsValidRepositoryId (repository_id)) {
      return (null!, GenerateLinkError.RepositoryIdInvalid);
    }

    return id.IsValid switch {
      true => (BuildLink (repository_id, id), GenerateLinkError.None),
      false => (null!, GenerateLinkError.InvalidUuid),
    };
  }

  /// <summary>Reads repository map entries from a root directory.</summary>
  /// <param name="root">The repository root directory.</param>
  /// <returns>The map entries and read outcome.</returns>
  public static (Dict Entries, ReadMapError Error) ReadMap (string root)
    => ReadMapFile (root);

  /// <summary>Gets map information for one repository identifier.</summary>
  /// <param name="root">The repository root directory.</param>
  /// <param name="repository_id">The repository identifier to look up.</param>
  /// <returns>The map information and lookup outcome.</returns>
  public static (string MapInfo, ReadMapError Error) GetMapInfo (
    string root,
    string? repository_id
  ) {
    if (repository_id is null || !IsValidRepositoryId (repository_id)) {
      return (null!, ReadMapError.RepositoryIdInvalid);
    }

    var (entries, map_error) = ReadMapFile (root);

    if (map_error is not ReadMapError.None) {
      return (null!, map_error);
    }

    return entries.TryGetValue (repository_id, out string? map_info) switch {
      true => (map_info, ReadMapError.None),
      false => (null!, ReadMapError.RepositoryIdNotFound),
    };
  }

  private static string BuildLink (string repository_id, SliceId id) {
    Span<char> chars = stackalloc char[36];

    _ = id.TryFormat (chars);

    return $"omm://{repository_id}/s/{chars}";
  }

  private static (Dict Entries, ReadMapError Error) ReadMapFile (string root) {
    if (!PathRules.IsUsablePath (root)) {
      return (null!, ReadMapError.RepositoryNotFound);
    }

    try {
      string map_path = Path.Combine (root, MapFileName);

      using var handle = File.OpenHandle (
        map_path,
        FileMode.Open,
        FileAccess.Read,
        FileShare.ReadWrite
      );

      return ParseMapStream (handle);
    }
    catch (FileNotFoundException) {
      return (null!, ReadMapError.MapNotFound);
    }
    catch (DirectoryNotFoundException) {
      return (Directory.Exists (root) || File.Exists (root)) switch {
        true => (null!, ReadMapError.IoFailure),
        false => (null!, ReadMapError.RepositoryNotFound),
      };
    }
    catch (PathTooLongException) {
      return (null!, ReadMapError.IoFailure);
    }
    catch (IOException) {
      return (null!, ReadMapError.IoFailure);
    }
    catch (UnauthorizedAccessException) {
      return (null!, ReadMapError.IoFailure);
    }
    catch (NotSupportedException) {
      return (null!, ReadMapError.IoFailure);
    }
    catch (SecurityException) {
      return (null!, ReadMapError.IoFailure);
    }
  }

  private static bool IsValidRepositoryId (string id) {
    if (string.IsNullOrEmpty (id) || id.Length > MaxRepositoryIdLength) {
      return false;
    }

    foreach (char value in id) {
      if (value is not (
        (>= 'a' and <= 'z') or (>= '0' and <= '9') or '-' or '.' or ':'
      )) {
        return false;
      }
    }

    return true;
  }

  private static (Dict Entries, ReadMapError Error) ParseMapStream (
    SafeFileHandle handle
  ) {
    var decoder = _strict_utf8.GetDecoder ();
    Span<byte> bytes = stackalloc byte[MapBufferSize];
    Span<char> chars = stackalloc char[MapBufferSize];
    StringBuilder line = new ();
    Dictionary<string, string> entries = new (StringComparer.Ordinal);
    bool is_first_char = true;
    long offset = 0;

    while (true) {
      int read = RandomAccess.Read (handle, bytes, offset);

      if (read is 0) {
        break;
      }

      offset += read;
      int char_count;

      try {
        char_count = decoder.GetChars (bytes[..read], chars, false);
      }
      catch (DecoderFallbackException) {
        return (null!, ReadMapError.MapMalformed);
      }

      for (int index = 0; index < char_count; index += 1) {
        char value = chars[index];

        if (is_first_char) {
          is_first_char = false;

          if (value is '\uFEFF') {
            return (null!, ReadMapError.MapMalformed);
          }
        }

        if (value is '\r') {
          return (null!, ReadMapError.MapMalformed);
        }

        if (value is '\n') {
          var line_error = AddMapLine (line, entries);

          if (line_error is not ReadMapError.None) {
            return (null!, line_error);
          }

          _ = line.Clear ();
          continue;
        }

        _ = line.Append (value);
      }
    }

    try {
      int tail = decoder.GetChars ([], chars, true);

      for (int index = 0; index < tail; index += 1) {
        char value = chars[index];

        if (value is '\r') {
          return (null!, ReadMapError.MapMalformed);
        }

        if (value is '\n') {
          var line_error = AddMapLine (line, entries);

          if (line_error is not ReadMapError.None) {
            return (null!, line_error);
          }

          _ = line.Clear ();
          continue;
        }

        _ = line.Append (value);
      }
    }
    catch (DecoderFallbackException) {
      return (null!, ReadMapError.MapMalformed);
    }

    if (line.Length > 0) {
      var line_error = AddMapLine (line, entries);

      if (line_error is not ReadMapError.None) {
        return (null!, line_error);
      }
    }

    return (
      entries.ToFrozenDictionary (StringComparer.Ordinal),
      ReadMapError.None
    );
  }

  private static ReadMapError AddMapLine (
    StringBuilder line,
    Dictionary<string, string> entries
  ) {
    if (line.Length is 0) {
      return ReadMapError.None;
    }

    if (line[^1] is ' ') {
      return ReadMapError.MapMalformed;
    }

    int separator = -1;

    for (int index = 0; index < line.Length; index += 1) {
      if (line[index] is ' ') {
        separator = index;
        break;
      }
    }

    if (separator <= 0 || separator == line.Length - 1) {
      return ReadMapError.MapMalformed;
    }

    string id = line.ToString (0, separator);

    if (!IsValidRepositoryId (id)) {
      return ReadMapError.RepositoryIdInvalid;
    }

    string map_info = line.ToString (
      separator + 1,
      line.Length - separator - 1
    );

    return entries.TryAdd (id, map_info) switch {
      true => ReadMapError.None,
      false => ReadMapError.DuplicateRepositoryId,
    };
  }
}
