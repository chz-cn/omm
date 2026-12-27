// Copyright (c) 2026 chz-cn
// SPDX-License-Identifier: Apache-2.0

using System;
using System.Collections.Frozen;
using System.Collections.Generic;
using System.IO;
using System.Security;
using System.Text;

using Omm.Slices;

using Dict = System.Collections.Frozen.FrozenDictionary<string, string>;

namespace Omm.Storage;

public enum GenerateLinkError {
  None = 1,
  RepositoryIdInvalid = 2,
  InvalidUuid = 3,
}

public enum ReadMapError {
  None = 1,
  RepositoryNotFound = 2,
  MapNotFound = 3,
  MapMalformed = 4,
  RepositoryIdInvalid = 5,
  DuplicateRepositoryId = 6,
  RepositoryIdNotFound = 7,
  IoFailure = 8,
}

public static class Link {
  private const string MapFileName = "omm.map";
  private const int MaxRepositoryIdLength = 50;
  private const int MapBufferSize = 4096;

  private static readonly UTF8Encoding _strict_utf8 = new (false, true);

  public static (string Link, GenerateLinkError Error) Generate (
    string? repository_id, SliceId id) {
    if (repository_id is null || !IsValidRepositoryId (repository_id)) {
      return ("", GenerateLinkError.RepositoryIdInvalid);
    }

    if (!id.IsValid) {
      return ("", GenerateLinkError.InvalidUuid);
    }

    return (BuildLink (repository_id, id), GenerateLinkError.None);
  }

  public static (Dict Entries, ReadMapError Error) ReadMap (string root) {
    var rootStatus = CheckRoot (root);

    if (rootStatus is not ReadMapError.None) {
      return (null!, rootStatus);
    }

    return ReadMapFile (root);
  }

  public static (string MapInfo, ReadMapError Error) GetMapInfo (
    string root, string? repositoryId) {
    var rootStatus = CheckRoot (root);

    if (rootStatus is not ReadMapError.None) {
      return ("", rootStatus);
    }

    if (repositoryId is null || !IsValidRepositoryId (repositoryId)) {
      return ("", ReadMapError.RepositoryIdInvalid);
    }

    var (entries, mapError) = ReadMapFile (root);

    if (mapError is not ReadMapError.None) {
      return ("", mapError);
    }

    if (!entries.TryGetValue (repositoryId, out string? mapInfo)) {
      return ("", ReadMapError.RepositoryIdNotFound);
    }

    return (mapInfo, ReadMapError.None);
  }

  private static string BuildLink (string repository_id, SliceId id) {
    Span<char> chars = stackalloc char[36];

    _ = id.TryFormat (chars);

    return $"omm://{repository_id}/s/{chars}";
  }

  private static ReadMapError CheckRoot (string root)
    => Directory.Exists (root) switch {
      true => ReadMapError.None,
      false => ReadMapError.RepositoryNotFound,
    };

  private static (Dict Entries, ReadMapError Error) ReadMapFile (
    string root) {
    string mapPath = Path.Combine (root, MapFileName);

    try {
      using FileStream stream = new (
        mapPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite
      );

      return ParseMapStream (stream);
    }
    catch (FileNotFoundException) {
      return (null!, ReadMapError.MapNotFound);
    }
    catch (DirectoryNotFoundException) {
      return (null!, ReadMapError.MapNotFound);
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
    catch (ArgumentException) {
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
      if (value is not ((>= 'a' and <= 'z') or '-'
        or '.'
        or ':')) {
        return false;
      }
    }

    return true;
  }

  private static (Dict Entries, ReadMapError Error)
    ParseMapStream (FileStream stream) {
    var decoder = _strict_utf8.GetDecoder ();
    Span<byte> bytes = stackalloc byte[MapBufferSize];
    Span<char> chars = stackalloc char[MapBufferSize];
    StringBuilder line = new ();
    Dictionary<string, string> entries = new (
      StringComparer.Ordinal
    );
    bool isFirstChar = true;
    int read;

    while ((read = stream.Read (bytes)) > 0) {
      int charCount;

      try {
        charCount = decoder.GetChars (bytes[..read], chars, false);
      }
      catch (DecoderFallbackException) {
        return (null!, ReadMapError.MapMalformed);
      }

      for (int index = 0; index < charCount; index++) {
        char value = chars[index];

        if (isFirstChar) {
          isFirstChar = false;

          if (value is '\uFEFF') {
            return (null!, ReadMapError.MapMalformed);
          }
        }

        if (value is '\r') {
          return (null!, ReadMapError.MapMalformed);
        }

        if (value is '\n') {
          var lineError = AddMapLine (line, entries);

          if (lineError is not ReadMapError.None) {
            return (null!, lineError);
          }

          line.Clear ();
          continue;
        }

        line.Append (value);
      }
    }

    try {
      int tail = decoder.GetChars (
        ReadOnlySpan<byte>.Empty, chars, true
      );

      for (int index = 0; index < tail; index++) {
        char value = chars[index];

        if (value is '\r') {
          return (null!, ReadMapError.MapMalformed);
        }

        if (value is '\n') {
          var lineError = AddMapLine (line, entries);

          if (lineError is not ReadMapError.None) {
            return (null!, lineError);
          }

          line.Clear ();
          continue;
        }

        line.Append (value);
      }
    }
    catch (DecoderFallbackException) {
      return (null!, ReadMapError.MapMalformed);
    }

    if (line.Length > 0) {
      var lineError = AddMapLine (line, entries);

      if (lineError is not ReadMapError.None) {
        return (null!, lineError);
      }
    }

    return (
      entries.ToFrozenDictionary (StringComparer.Ordinal),
      ReadMapError.None
    );
  }

  private static ReadMapError AddMapLine (
    StringBuilder line, Dictionary<string, string> entries) {
    if (line.Length is 0) {
      return ReadMapError.None;
    }

    if (line[^1] is ' ') {
      return ReadMapError.MapMalformed;
    }

    int separator = -1;

    for (int index = 0; index < line.Length; index++) {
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

    string mapInfo = line.ToString (
      separator + 1, line.Length - separator - 1
    );

    return entries.TryAdd (id, mapInfo) switch {
      true => ReadMapError.None,
      false => ReadMapError.DuplicateRepositoryId,
    };
  }
}
