// Copyright (c) 2026 chz-cn
// SPDX-License-Identifier: Apache-2.0

using System;
using System.IO;
using System.Text.Json;

namespace Omm.Sections;

/// <summary>
/// Locates and reads the configuration that names the memory root.
/// </summary>
/// <remarks>
/// The root is a directory that holds <c>sessions/</c>, <c>identities/</c>
/// and <c>public/</c>. It is deliberately independent of the working
/// directory and of any particular agent host.
/// <para>
/// Nothing here keeps state, so this is a static class rather than a value
/// with instance fields.
/// </para>
/// </remarks>
public static class OmmConfiguration {
  private const string ConfigDirectory = ".config";
  private const string ProductDirectory = "omm";
  private const string ConfigFileName = "config.json";

  private const string RootPropertyName = "root";

  private static readonly JsonDocumentOptions _document_options = new () {
    CommentHandling = JsonCommentHandling.Skip,
    AllowTrailingCommas = true,
  };

  /// <summary>
  /// Gets the configuration file path for the current environment.
  /// </summary>
  /// <returns>
  /// The value of the <c>OMM_CONFIG</c> environment variable when set;
  /// otherwise <c>.config/omm/config.json</c> under the user profile.
  /// </returns>
  public static string GetConfigPath () {
    string? configured = Environment.GetEnvironmentVariable ("OMM_CONFIG");

    if (!string.IsNullOrEmpty (configured)) {
      return configured;
    }

    string profile = Environment.GetFolderPath (
      Environment.SpecialFolder.UserProfile
    );

    return Path.Combine (
      profile, ConfigDirectory, ProductDirectory, ConfigFileName
    );
  }

  /// <summary>
  /// Reads the configuration and resolves the memory root.
  /// </summary>
  /// <param name="root">Receives the absolute root path on success.</param>
  /// <returns>
  /// <see cref="OmmError.None"/> on success;
  /// <see cref="OmmError.ConfigNotFound"/> when the file is absent;
  /// <see cref="OmmError.ConfigEmpty"/> when it holds no text;
  /// <see cref="OmmError.ConfigMalformed"/> when it is not JSON or lacks a
  /// string <c>root</c>;
  /// <see cref="OmmError.ConfigRootMissing"/> when the named directory does
  /// not exist;
  /// <see cref="OmmError.IoFailure"/> when the file cannot be read.
  /// </returns>
  public static OmmError TryLoadRoot (out string root) {
    root = "";

    string configPath = GetConfigPath ();

    if (!File.Exists (configPath)) {
      return OmmError.ConfigNotFound;
    }

    string raw;

    try {
      raw = File.ReadAllText (configPath);
    }
    catch (IOException) {
      return OmmError.IoFailure;
    }
    catch (UnauthorizedAccessException) {
      return OmmError.IoFailure;
    }

    if (string.IsNullOrWhiteSpace (raw)) {
      return OmmError.ConfigEmpty;
    }

    var (resolved, error) = ReadRoot (raw);

    if (error is not OmmError.None) {
      return error;
    }

    if (!Directory.Exists (resolved)) {
      return OmmError.ConfigRootMissing;
    }

    root = Path.GetFullPath (resolved);
    return OmmError.None;
  }

  private static (string Root, OmmError Error) ReadRoot (string raw) {
    JsonDocument document;

    try {
      document = JsonDocument.Parse (raw, _document_options);
    }
    catch (JsonException) {
      return ("", OmmError.ConfigMalformed);
    }

    using (document) {
      bool missing = !document.RootElement.TryGetProperty (
        RootPropertyName, out var element
      );

      if (missing || element.ValueKind != JsonValueKind.String) {
        return ("", OmmError.ConfigMalformed);
      }

      string value = element.GetString () ?? "";

      return value.Length is 0
        ? ("", OmmError.ConfigMalformed)
        : (value, OmmError.None);
    }
  }
}
