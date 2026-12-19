// Copyright (c) 2026 chz-cn
// SPDX-License-Identifier: Apache-2.0

using System;
using System.Buffers;
using System.IO;
using System.Security;
using System.Text.Json;

using Omm.Paths;
using Omm.Slices;

namespace Omm.Configuration;

public static class ConfigFile {
  private const string ConfigDirectory = ".config";
  private const string ProductDirectory = "omm";
  private const string ConfigFileName = "config.json";
  private const string AppendPropertyName = "append";
  private const int ConfigBufferSize = 4096;

  private static readonly JsonReaderOptions _readerOptions = new () {
    CommentHandling = JsonCommentHandling.Skip,
    AllowTrailingCommas = true,
  };

  public static string GetConfigPath () {
    string? configured = Environment.GetEnvironmentVariable ("OMM_CONFIG");

    if (!string.IsNullOrEmpty (configured)) {
      return configured;
    }

    return GetDefaultConfigPath ();
  }

  public static (
    SliceAppend? Append,
    CreateSliceError Error
  ) TryLoadDefaultAppend () {
    var (path, pathError) = TryGetConfigPath ();

    if (pathError is not CreateSliceError.None || path is null) {
      return (null, pathError);
    }

    PathEntryStatus entryStatus = PathRules.ProbeEntry (path);

    if (entryStatus is PathEntryStatus.Missing) {
      return (null, CreateSliceError.None);
    }

    if (entryStatus is PathEntryStatus.InvalidComponent) {
      return (null, CreateSliceError.ConfigPathInvalid);
    }

    if (entryStatus is not PathEntryStatus.File) {
      return (null, CreateSliceError.IoFailure);
    }

    try {
      using FileStream stream = new (
        path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite
      );

      return ReadAppend (stream);
    }
    catch (FileNotFoundException) {
      return (null, ClassifyMissingConfigPath (path));
    }
    catch (DirectoryNotFoundException) {
      return (null, ClassifyMissingConfigPath (path));
    }
    catch (PathTooLongException) {
      return (null, CreateSliceError.ConfigPathInvalid);
    }
    catch (IOException) {
      return (null, CreateSliceError.IoFailure);
    }
    catch (UnauthorizedAccessException) {
      return (null, CreateSliceError.IoFailure);
    }
    catch (ArgumentException) {
      return (null, CreateSliceError.ConfigPathInvalid);
    }
    catch (NotSupportedException) {
      return (null, CreateSliceError.ConfigPathInvalid);
    }
    catch (SecurityException) {
      return (null, CreateSliceError.IoFailure);
    }
  }

  private static (SliceAppend? Append, CreateSliceError Error) ReadAppend (
    FileStream stream) {
    byte[] buffer = ArrayPool<byte>.Shared.Rent (ConfigBufferSize);
    int filled = 0;
    bool isFinal = false;
    JsonReaderState state = new (_readerOptions);
    bool rootStarted = false;
    bool rootClosed = false;
    int depth = 0;
    bool expectAppendValue = false;
    bool appendFound = false;
    bool appendInvalid = false;
    string? appendText = null;

    try {
      while (true) {
        if (!isFinal && filled < buffer.Length) {
          int read = stream.Read (buffer, filled, buffer.Length - filled);

          if (read is 0) {
            isFinal = true;
          } else {
            filled += read;
          }
        }

        Utf8JsonReader reader = new (
          buffer.AsSpan (0, filled), isFinal, state
        );
        bool madeProgress = false;

        try {
          while (reader.Read ()) {
            madeProgress = true;
            JsonTokenType token = reader.TokenType;

            if (rootClosed) {
              return (null, CreateSliceError.ConfigMalformed);
            }

            if (!rootStarted) {
              if (token is not JsonTokenType.StartObject) {
                return (null, CreateSliceError.ConfigMalformed);
              }

              rootStarted = true;
              depth = 1;
              continue;
            }

            if (token is JsonTokenType.StartObject
              or JsonTokenType.StartArray) {
              if (expectAppendValue) {
                appendFound = true;
                appendInvalid = true;
                expectAppendValue = false;
              }

              depth++;
              continue;
            }

            if (token is JsonTokenType.EndObject
              or JsonTokenType.EndArray) {
              if (expectAppendValue) {
                expectAppendValue = false;
              }

              depth--;

              if (depth is 0) {
                if (token is not JsonTokenType.EndObject) {
                  return (null, CreateSliceError.ConfigMalformed);
                }

                rootClosed = true;
              }

              continue;
            }

            if (depth is 1 && token is JsonTokenType.PropertyName) {
              string? name = reader.GetString ();

              expectAppendValue = string.Equals (
                name,
                AppendPropertyName,
                StringComparison.OrdinalIgnoreCase
              );

              if (expectAppendValue) {
                appendFound = false;
                appendInvalid = false;
                appendText = null;
              }

              continue;
            }

            if (expectAppendValue) {
              expectAppendValue = false;
              appendFound = true;

              if (token is JsonTokenType.String) {
                appendText = reader.GetString ();
                appendInvalid = false;
              } else {
                appendInvalid = true;
              }
            }
          }
        }
        catch (JsonException) {
          return (null, CreateSliceError.ConfigMalformed);
        }
        catch (InvalidOperationException) {
          return (null, CreateSliceError.ConfigMalformed);
        }

        int consumed = checked((int)reader.BytesConsumed);
        state = reader.CurrentState;

        int remaining = filled - consumed;

        if (remaining > 0) {
          Buffer.BlockCopy (buffer, consumed, buffer, 0, remaining);
        }

        filled = remaining;

        if (isFinal) {
          if (filled > 0) {
            return (null, CreateSliceError.ConfigMalformed);
          }

          break;
        }

        if (!madeProgress && filled == buffer.Length) {
          byte[] larger = ArrayPool<byte>.Shared.Rent (buffer.Length * 2);
          Buffer.BlockCopy (buffer, 0, larger, 0, buffer.Length);
          ArrayPool<byte>.Shared.Return (buffer);
          buffer = larger;
        }
      }
    }
    finally {
      ArrayPool<byte>.Shared.Return (buffer);
    }

    if (!rootStarted || !rootClosed) {
      return (null, CreateSliceError.ConfigMalformed);
    }

    if (!appendFound) {
      return (null, CreateSliceError.None);
    }

    if (appendInvalid) {
      return (null, CreateSliceError.ConfigMalformed);
    }

    return SliceAppendText.TryParse (appendText, out SliceAppend append)
      ? (append, CreateSliceError.None)
      : (null, CreateSliceError.ConfigMalformed);
  }

  private static CreateSliceError ClassifyMissingConfigPath (string path) {
    PathEntryStatus status = PathRules.ClassifyNotFound (path);

    return status switch {
      PathEntryStatus.Missing => CreateSliceError.None,
      PathEntryStatus.InvalidComponent => CreateSliceError.ConfigPathInvalid,
      PathEntryStatus.File => CreateSliceError.IoFailure,
      PathEntryStatus.Directory => CreateSliceError.IoFailure,
      PathEntryStatus.IoFailure => CreateSliceError.IoFailure,
      _ => CreateSliceError.IoFailure,
    };
  }

  private static string GetDefaultConfigPath () {
    string? profile = Environment.GetEnvironmentVariable ("HOME");

    if (string.IsNullOrWhiteSpace (profile)) {
      profile = Environment.GetEnvironmentVariable ("USERPROFILE");
    }

    if (string.IsNullOrWhiteSpace (profile)) {
      profile = Environment.GetFolderPath (
        Environment.SpecialFolder.UserProfile
      );
    }

    return Path.Combine (
      profile, ConfigDirectory, ProductDirectory, ConfigFileName
    );
  }

  private static (
    string? Path, CreateSliceError Error
  ) TryGetConfigPath () {
    string? configured = Environment.GetEnvironmentVariable ("OMM_CONFIG");
    string candidate = string.IsNullOrEmpty (configured)
      ? GetDefaultConfigPath ()
      : configured;

    return PathRules.TryGetFullPath (candidate, out string fullPath)
      ? (fullPath, CreateSliceError.None)
      : (null, CreateSliceError.ConfigPathInvalid);
  }
}
