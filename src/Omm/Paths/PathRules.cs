// Copyright (c) 2026 chz-cn
// SPDX-License-Identifier: Apache-2.0

using System;
using System.Collections.Generic;
using System.IO;
using System.Security;
using System.Text;

namespace Omm.Paths;

public enum PathEntryStatus {
  Missing = 0,
  File = 1,
  Directory = 2,
  InvalidComponent = 3,
  IoFailure = 4,
}

public static class PathRules {
  public static PathEntryStatus ProbeEntry (string path) {
    try {
      FileAttributes attributes = File.GetAttributes (path);

      return (attributes & FileAttributes.Directory) != 0
        ? PathEntryStatus.Directory
        : PathEntryStatus.File;
    }
    catch (FileNotFoundException) {
      return ClassifyNotFound (path);
    }
    catch (DirectoryNotFoundException) {
      return ClassifyNotFound (path);
    }
    catch (UnauthorizedAccessException) {
      return PathEntryStatus.IoFailure;
    }
    catch (PathTooLongException) {
      return PathEntryStatus.IoFailure;
    }
    catch (IOException exception) when (IsNotDirectoryError (exception)) {
      return PathEntryStatus.InvalidComponent;
    }
    catch (IOException) {
      return PathEntryStatus.IoFailure;
    }
    catch (ArgumentException) {
      return PathEntryStatus.IoFailure;
    }
    catch (NotSupportedException) {
      return PathEntryStatus.IoFailure;
    }
    catch (SecurityException) {
      return PathEntryStatus.IoFailure;
    }
  }

  public static PathEntryStatus ProbeDirectory (
    string path, bool verifyAccess) {
    PathEntryStatus status = ProbeEntry (path);

    if (status is not PathEntryStatus.Directory || !verifyAccess) {
      return status;
    }

    return VerifyDirectoryAccess (path);
  }

  public static PathEntryStatus ClassifyNotFound (string path) {
    try {
      string? directory = Path.GetDirectoryName (path);

      while (!string.IsNullOrEmpty (directory)) {
        try {
          FileAttributes attributes = File.GetAttributes (directory);

          if ((attributes & FileAttributes.Directory) == 0) {
            return PathEntryStatus.InvalidComponent;
          }

          PathEntryStatus access = VerifyDirectoryAccess (directory);

          return access is PathEntryStatus.Directory or PathEntryStatus.Missing
            ? PathEntryStatus.Missing
            : PathEntryStatus.IoFailure;
        }
        catch (FileNotFoundException) {
          // Continue with the next ancestor.
        }
        catch (DirectoryNotFoundException) {
          // Continue with the next ancestor.
        }
        catch (UnauthorizedAccessException) {
          return PathEntryStatus.IoFailure;
        }
        catch (PathTooLongException) {
          return PathEntryStatus.IoFailure;
        }
        catch (IOException) {
          return PathEntryStatus.IoFailure;
        }
        catch (ArgumentException) {
          return PathEntryStatus.IoFailure;
        }
        catch (NotSupportedException) {
          return PathEntryStatus.IoFailure;
        }
        catch (SecurityException) {
          return PathEntryStatus.IoFailure;
        }

        string? parent = Path.GetDirectoryName (directory);

        if (parent is null || string.Equals (
          parent, directory, StringComparison.OrdinalIgnoreCase
        )) {
          break;
        }

        directory = parent;
      }
    }
    catch (PathTooLongException) {
      return PathEntryStatus.IoFailure;
    }
    catch (IOException) {
      return PathEntryStatus.IoFailure;
    }
    catch (ArgumentException) {
      return PathEntryStatus.IoFailure;
    }
    catch (NotSupportedException) {
      return PathEntryStatus.IoFailure;
    }
    catch (SecurityException) {
      return PathEntryStatus.IoFailure;
    }

    return PathEntryStatus.Missing;
  }

  private static PathEntryStatus VerifyDirectoryAccess (string path) {
    try {
      using IEnumerator<string> entries =
        Directory.EnumerateFileSystemEntries (path).GetEnumerator ();

      _ = entries.MoveNext ();
      return PathEntryStatus.Directory;
    }
    catch (FileNotFoundException) {
      return PathEntryStatus.Missing;
    }
    catch (DirectoryNotFoundException) {
      return PathEntryStatus.Missing;
    }
    catch (UnauthorizedAccessException) {
      return PathEntryStatus.IoFailure;
    }
    catch (PathTooLongException) {
      return PathEntryStatus.IoFailure;
    }
    catch (IOException) {
      return PathEntryStatus.IoFailure;
    }
    catch (ArgumentException) {
      return PathEntryStatus.IoFailure;
    }
    catch (NotSupportedException) {
      return PathEntryStatus.IoFailure;
    }
    catch (SecurityException) {
      return PathEntryStatus.IoFailure;
    }
  }

  private static bool IsNotDirectoryError (IOException exception) {
    int code = exception.HResult & 0xFFFF;

    return OperatingSystem.IsWindows () ? code is 267 : code is 20;
  }

  public static bool TryGetFullPath (string? path, out string fullPath) {
    fullPath = "";

    if (string.IsNullOrWhiteSpace (path)) {
      return false;
    }

    try {
      fullPath = Path.GetFullPath (path);
    }
    catch (ArgumentException) {
      return false;
    }
    catch (NotSupportedException) {
      return false;
    }
    catch (PathTooLongException) {
      return false;
    }
    catch (SecurityException) {
      return false;
    }
    catch (IOException) {
      return false;
    }

    return IsValidFullPath (fullPath);
  }

  private static bool IsValidFullPath (string path) {
    if (OperatingSystem.IsWindows ()) {
      return path.Length <= 32767
        && !ContainsInvalidChar (path)
        && !HasOverlongComponent (path);
    }

    return Encoding.UTF8.GetByteCount (path) < 4096
      && !ContainsInvalidChar (path)
      && !HasOverlongComponent (path);
  }

  private static bool HasOverlongComponent (string path) {
    int start = 0;

    for (int index = 0; index <= path.Length; index++) {
      bool isSeparator = index == path.Length
        || path[index] == Path.DirectorySeparatorChar
        || path[index] == Path.AltDirectorySeparatorChar;

      if (!isSeparator) {
        continue;
      }

      ReadOnlySpan<char> component = path.AsSpan (
        start, index - start
      );

      if (component.Length > 0) {
        if (OperatingSystem.IsWindows ()) {
          if (component.Length > 255) {
            return true;
          }
        } else if (Encoding.UTF8.GetByteCount (component) > 255) {
          return true;
        }
      }

      start = index + 1;
    }

    return false;
  }

  private static bool ContainsInvalidChar (string path) {
    ReadOnlySpan<char> invalidPath = Path.GetInvalidPathChars ();
    ReadOnlySpan<char> invalidName = Path.GetInvalidFileNameChars ();

    for (int index = 0; index < path.Length; index++) {
      char value = path[index];

      if (invalidPath.IndexOf (value) >= 0) {
        return true;
      }

      if (!OperatingSystem.IsWindows ()) {
        continue;
      }

      if (value is ':') {
        if (index is not 1
          || path.Length < 3
          || !char.IsAsciiLetter (path[0])
          || path[2] is not ('\\' or '/')) {
          return true;
        }

        continue;
      }

      if (value is not ('\\' or '/')
        && invalidName.IndexOf (value) >= 0) {
        return true;
      }
    }

    return false;
  }
}
