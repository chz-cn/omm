// Copyright (c) 2026 chz-cn
// SPDX-License-Identifier: Apache-2.0

using System;
using System.IO;
using System.Security;

using Microsoft.Win32.SafeHandles;

using Omm.Paths;
using Omm.Slices;
using Omm.Yaml;

using LoadAppendResult = (
  Omm.Slices.SliceAppend Append,
  Omm.Slices.CreateSliceError Error
);

namespace Omm.Configuration;

/// <summary>Gets config paths and loads the default append style.</summary>
public static class ConfigFile {
  private const string ConfigDirectory = ".config";
  private const string ProductDirectory = "omm";
  private const string ConfigFileName = "config.yml";
  private const int ConfigBufferSize = 4096;
  private const int MaxKeyLength = 6;
  private const int MaxAppendValueLength = 9;
  private const long MaxConfigFileLength = 2 * 1024 * 1024;

  /// <summary>Loads the default append style from the config file.</summary>
  /// <returns>The configured append style and load outcome.</returns>
  public static LoadAppendResult TryLoadDefaultAppend () {
    var (path, err) = TryGetConfigPath ();

    if (err is not CreateSliceError.None) {
      return (default, err);
    }

    try {
      using var handle = File.OpenHandle (
        path,
        FileMode.Open,
        FileAccess.Read,
        FileShare.ReadWrite
      );
      long length = RandomAccess.GetLength (handle);

      return (length >= MaxConfigFileLength) switch {
        true => (default, CreateSliceError.ConfigTooLarge),
        false => ReadAppend (handle, length),
      };
    }
    catch (FileNotFoundException) {
      return (default, CreateSliceError.None);
    }
    catch (DirectoryNotFoundException) {
      return (default, CreateSliceError.None);
    }
    catch (PathTooLongException) {
      return (default, CreateSliceError.ConfigPathInvalid);
    }
    catch (IOException) {
      return (default, CreateSliceError.IoFailure);
    }
    catch (UnauthorizedAccessException) {
      return (default, CreateSliceError.IoFailure);
    }
    catch (NotSupportedException) {
      return (default, CreateSliceError.ConfigPathInvalid);
    }
    catch (SecurityException) {
      return (default, CreateSliceError.IoFailure);
    }
  }

  private static LoadAppendResult ReadAppend (
    SafeFileHandle handle,
    long length
  ) {
    Span<byte> key_buffer = stackalloc byte[MaxKeyLength];
    Span<byte> value_buffer = stackalloc byte[MaxAppendValueLength];
    ConfigParser parser = new (key_buffer, value_buffer);
    Span<byte> buffer = stackalloc byte[ConfigBufferSize];
    long offset = 0;

    while (offset < length) {
      int read = RandomAccess.Read (handle, buffer, offset);

      if (read is 0) {
        break;
      }

      offset += read;
      parser.Feed (buffer[..read]);

      if (parser.Error is not CreateSliceError.None) {
        return (default, parser.Error);
      }
    }

    var error = parser.Finish ();
    bool finished = error is CreateSliceError.None;

    return finished switch {
      true => (parser.Append, CreateSliceError.None),
      false => (default, error),
    };
  }

  /// <summary>Returns the configuration path for the current user.</summary>
  public static string GetConfigPath () {
    string? configured = Environment.GetEnvironmentVariable ("OMM_CONFIG");

    return string.IsNullOrEmpty (configured) switch {
      true => GetDefaultConfigPath (),
      false => configured,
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
      profile,
      ConfigDirectory,
      ProductDirectory,
      ConfigFileName
    );
  }

  private static (string Path, CreateSliceError Error) TryGetConfigPath () {
    string? path = PathRules.TryGetFullPath (GetConfigPath ());

    return (path is null) switch {
      true => (null!, CreateSliceError.ConfigPathInvalid),
      false => (path, CreateSliceError.None),
    };
  }

  private ref struct ConfigParser {
    private Utf8Decoder _decoder;
    private KeyParser _key;
    private ValueParser _value;
    private bool _in_value;
    private bool _is_append;
    private bool _append_seen;
    private SliceAppend _append;
    private CreateSliceError _error;

    public ConfigParser (Span<byte> key_buffer, Span<byte> value_buffer) {
      this._decoder = default;
      this._key = new (key_buffer);
      this._value = new (value_buffer);
      this._in_value = false;
      this._is_append = false;
      this._append_seen = false;
      this._append = default;
      this._error = CreateSliceError.None;
    }

    public readonly SliceAppend Append => this._append;

    public readonly CreateSliceError Error => this._error;

    public void Feed (ReadOnlySpan<byte> bytes) {
      for (int index = 0; index < bytes.Length; index += 1) {
        if (this._error is not CreateSliceError.None) {
          break;
        }

        this.ProcessByte (bytes[index]);
      }
    }

    public CreateSliceError Finish () {
      if (this._error is not CreateSliceError.None) {
        return this._error;
      }

      if (this._decoder.IsPending) {
        this.Fail ();
        return this._error;
      }

      if (this._in_value) {
        this.ProcessValueUnit ('\n');
      }
      else {
        this.ProcessKeyUnit ('\n');
      }

      return this._error;
    }

    private void ProcessByte (byte value) {
      switch (this._decoder.Feed (value, out int unit)) {
        case Utf8FeedStatus.Ascii:
          if (value is (byte)'\r') {
            this.Fail ();
            return;
          }

          this.DispatchUnit (unit);
          return;
        case Utf8FeedStatus.Codepoint:
          this.DispatchUnit (unit);
          return;
        case Utf8FeedStatus.NeedMore:
          return;
        case Utf8FeedStatus.Invalid:
          this.Fail ();
          return;
        default:
          this.Fail ();
          break;
      }
    }

    private void DispatchUnit (int unit) {
      if (this._in_value) {
        this.ProcessValueUnit (unit);
        return;
      }

      this.ProcessKeyUnit (unit);
    }

    private void ProcessKeyUnit (int unit) {
      switch (this._key.Feed (unit)) {
        case KeyFeedOutcome.Continue:
          return;
        case KeyFeedOutcome.Complete:
          bool is_append = this._key.TryGetKey (out var key)
            && key.SequenceEqual ("append"u8);

          if (is_append) {
            if (this._append_seen) {
              this.Fail ();
              return;
            }

            this._append_seen = true;
          }

          this._is_append = is_append;
          this._value.Reset ();
          this._in_value = true;
          this.ProcessValueUnit (unit);
          return;
        case KeyFeedOutcome.BlankLine:
          this.EndLine ();
          return;
        case KeyFeedOutcome.Malformed:
          this.Fail ();
          return;
        default:
          this.Fail ();
          break;
      }
    }

    private void ProcessValueUnit (int unit) {
      if (!this._value.Feed (unit)) {
        return;
      }

      if (this._is_append) {
        if (this._value.IsOverflowed) {
          this.Fail ();
          return;
        }

        var append = SliceAppendText.TryParse (this._value.Value);

        if (append is 0) {
          this.Fail ();
          return;
        }

        this._append = append;
      }

      this.EndLine ();
    }

    private void EndLine () {
      this._key.Reset ();
      this._value.Reset ();
      this._in_value = false;
      this._is_append = false;
    }

    private void Fail () => this._error = CreateSliceError.ConfigMalformed;
  }
}
