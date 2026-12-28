// Copyright (c) 2026 chz-cn
// SPDX-License-Identifier: Apache-2.0

using System;
using System.IO;
using System.Security;
using System.Text;

namespace Omm.Paths;

/// <summary>Provides path validation and normalization helpers.</summary>
public static class PathRules {
  private static readonly char[] _invalid_path_chars
    = Path.GetInvalidPathChars ();
  private static readonly char[] _invalid_file_name_chars
    = Path.GetInvalidFileNameChars ();

  /// <summary>Resolves a usable path to its absolute form.</summary>
  /// <param name="path">The path to resolve.</param>
  public static string? TryGetFullPath (string path) {
    if (!IsUsablePath (path)) {
      return null;
    }

    string full_path;

    try {
      full_path = Path.GetFullPath (path);
    }
    catch (NotSupportedException) {
      return null;
    }
    catch (PathTooLongException) {
      return null;
    }
    catch (SecurityException) {
      return null;
    }
    catch (IOException) {
      return null;
    }

    return IsValidFullPath (full_path) switch {
      true => full_path,
      false => null,
    };
  }

  /// <summary>Determines whether a path is non-blank and valid.</summary>
  /// <param name="path">The path to check.</param>
  public static bool IsUsablePath (string path)
    => !string.IsNullOrWhiteSpace (path)
      && !ContainsInvalidChar (path);

  private static bool IsValidFullPath (string path)
    => OperatingSystem.IsWindows () switch {
      true => path.Length <= 32767
        && !ContainsInvalidChar (path)
        && !HasOverlongComponent (path),
      false => Encoding.UTF8.GetByteCount (path) < 4096
        && !ContainsInvalidChar (path)
        && !HasOverlongComponent (path),
    };

  private static bool HasOverlongComponent (string path) {
    int start = 0;

    for (int index = 0; index <= path.Length; index += 1) {
      bool is_separator = index == path.Length
        || path[index] == Path.DirectorySeparatorChar
        || path[index] == Path.AltDirectorySeparatorChar;

      if (!is_separator) {
        continue;
      }

      var component = path.AsSpan (start, index - start);

      if (component.Length > 0) {
        if (OperatingSystem.IsWindows ()) {
          if (component.Length > 255) {
            return true;
          }
        }
        else if (Encoding.UTF8.GetByteCount (component) > 255) {
          return true;
        }
      }

      start = index + 1;
    }

    return false;
  }

  private static bool ContainsInvalidChar (string path) {
    ReadOnlySpan<char> invalid_path = _invalid_path_chars;
    ReadOnlySpan<char> invalid_name = _invalid_file_name_chars;

    for (int index = 0; index < path.Length; index += 1) {
      char value = path[index];

      if (invalid_path.IndexOf (value) >= 0) {
        return true;
      }

      if (!OperatingSystem.IsWindows ()) {
        continue;
      }

      if (value is ':') {
        bool invalid_drive_colon = index is not 1
          || path.Length < 3
          || !char.IsAsciiLetter (path[0])
          || path[2] is not ('\\' or '/');

        if (invalid_drive_colon) {
          return true;
        }

        continue;
      }

      if (value is not ('\\' or '/') && invalid_name.IndexOf (value) >= 0) {
        return true;
      }
    }

    return false;
  }
}
