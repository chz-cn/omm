// Copyright (c) 2026 chz-cn
// SPDX-License-Identifier: Apache-2.0

using System;
using System.IO;
using System.Security;

using Microsoft.Win32.SafeHandles;

using Omm.Paths;
using Omm.Slices;
using Omm.Yaml;

namespace Omm.Configuration;

public static class ConfigFile {
  private const string ConfigDirectory = ".config";
  private const string ProductDirectory = "omm";
  private const string ConfigFileName = "config.yml";
  private const int ConfigBufferSize = 4096;
  private const int MaxKeyLength = 6;
  private const int MaxAppendValueLength = 9;
  private const long MaxConfigFileLength = 2 * 1024 * 1024;

  public static (
    SliceAppend Append,
    CreateSliceError Error
  ) TryLoadDefaultAppend () {
    var (path, err) = TryGetConfigPath ();

    if (err is not CreateSliceError.None) {
      return ((SliceAppend)(-1), err);
    }

    var status = PathRules.ProbeEntry (path);

    if (status is PathEntryStatus.Missing) {
      return ((SliceAppend)(-1), CreateSliceError.None);
    }

    if (status is PathEntryStatus.InvalidComponent) {
      return ((SliceAppend)(-1), CreateSliceError.ConfigPathInvalid);
    }

    if (status is not PathEntryStatus.File) {
      return ((SliceAppend)(-1), CreateSliceError.IoFailure);
    }

    try {
      using var handle = File.OpenHandle (
        path,
        FileMode.Open,
        FileAccess.Read,
        FileShare.ReadWrite
      );
      long length = RandomAccess.GetLength (handle);

      if (length >= MaxConfigFileLength) {
        return ((SliceAppend)(-1), CreateSliceError.ConfigTooLarge);
      }

      return ReadAppend (handle, length);
    }
    catch (FileNotFoundException) {
      return ((SliceAppend)(-1), ClassifyMissingConfigPath (path));
    }
    catch (DirectoryNotFoundException) {
      return ((SliceAppend)(-1), ClassifyMissingConfigPath (path));
    }
    catch (PathTooLongException) {
      return ((SliceAppend)(-1), CreateSliceError.ConfigPathInvalid);
    }
    catch (IOException) {
      return ((SliceAppend)(-1), CreateSliceError.IoFailure);
    }
    catch (UnauthorizedAccessException) {
      return ((SliceAppend)(-1), CreateSliceError.IoFailure);
    }
    catch (ArgumentException) {
      return ((SliceAppend)(-1), CreateSliceError.ConfigPathInvalid);
    }
    catch (NotSupportedException) {
      return ((SliceAppend)(-1), CreateSliceError.ConfigPathInvalid);
    }
    catch (SecurityException) {
      return ((SliceAppend)(-1), CreateSliceError.IoFailure);
    }
  }

  private static (SliceAppend Append, CreateSliceError Error) ReadAppend (
    SafeFileHandle handle, long length) {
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
        return ((SliceAppend)(-1), parser.Error);
      }
    }

    var error = parser.Finish ();

    if (error is not CreateSliceError.None) {
      return ((SliceAppend)(-1), error);
    }

    return (parser.Append, CreateSliceError.None);
  }

  private static CreateSliceError ClassifyMissingConfigPath (string path)
    => PathRules.ClassifyNotFound (path) switch {
      PathEntryStatus.Missing => CreateSliceError.None,
      PathEntryStatus.InvalidComponent => CreateSliceError.ConfigPathInvalid,
      PathEntryStatus.File => CreateSliceError.IoFailure,
      PathEntryStatus.Directory => CreateSliceError.IoFailure,
      PathEntryStatus.IoFailure => CreateSliceError.IoFailure,
      _ => CreateSliceError.IoFailure,
    };

  public static string GetConfigPath () {
    string? configured = Environment.GetEnvironmentVariable ("OMM_CONFIG");

    if (!string.IsNullOrEmpty (configured)) {
      return configured;
    }

    return GetDefaultConfigPath ();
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

  private static (string Path, CreateSliceError Error) TryGetConfigPath ()
    => PathRules.TryGetFullPath (GetConfigPath (), out string path) switch {
      true => (path, CreateSliceError.None),
      false => ("", CreateSliceError.ConfigPathInvalid),
    };

  private ref struct ConfigParser {
    private Utf8Decoder _decoder;
    private KeyParser _key;
    private ValueParser _value;
    private bool _in_value;
    private bool _is_append;
    private bool _append_seen;
    private bool _has_append;
    private SliceAppend _append;
    private CreateSliceError _error;

    public ConfigParser (Span<byte> key_buffer, Span<byte> value_buffer) {
      this._decoder = default;
      this._key = new (key_buffer);
      this._value = new (value_buffer);
      this._in_value = false;
      this._is_append = false;
      this._append_seen = false;
      this._has_append = false;
      this._append = default;
      this._error = CreateSliceError.None;
    }

    public readonly SliceAppend Append
      => this._has_append switch {
        true => this._append,
        false => (SliceAppend)(-1)
      };

    public readonly CreateSliceError Error => this._error;

    public void Feed (ReadOnlySpan<byte> bytes) {
      for (int index = 0;
        index < bytes.Length && this._error is CreateSliceError.None;
        index++) {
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
        default:
          this.Fail ();
          return;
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
          bool isAppend = this._key.TryGetKey (
            out var key
          ) && key.SequenceEqual ("append"u8);

          if (isAppend) {
            if (this._append_seen) {
              this.Fail ();
              return;
            }

            this._append_seen = true;
          }

          this._is_append = isAppend;
          this._value.Reset ();
          this._in_value = true;
          this.ProcessValueUnit (unit);
          return;
        case KeyFeedOutcome.BlankLine:
          this.EndLine ();
          return;
        default:
          this.Fail ();
          return;
      }
    }

    private void ProcessValueUnit (int unit) {
      if (!this._value.Feed (unit)) {
        return;
      }

      if (this._is_append) {
        if (this._value.IsOverflowed
          || !SliceAppendText.TryParse (
            this._value.Value, out var append
          )) {
          this.Fail ();
          return;
        }

        this._append = append;
        this._has_append = true;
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
