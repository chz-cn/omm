// Copyright (c) 2026 chz-cn
// SPDX-License-Identifier: Apache-2.0

using System;
using System.IO;
using System.Text.Json;

namespace Omm;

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
      Environment.SpecialFolder.UserProfile);

    return Path.Combine (
      profile, ConfigDirectory, ProductDirectory, ConfigFileName);
  }

  /// <summary>
  /// Reads the configuration and resolves the memory root.
  /// </summary>
  /// <returns>An absolute directory path that exists.</returns>
  /// <exception cref="InvalidOperationException">
  /// The configuration file is missing, empty, malformed, or names a root
  /// directory that does not exist.
  /// </exception>
  public static string LoadRoot () {
    string configPath = GetConfigPath ();

    if (!File.Exists (configPath)) {
      throw new InvalidOperationException (
        $"omm 找不到配置：{configPath}{Environment.NewLine}"
        + "请创建，内容形如："
        + $"{Environment.NewLine}{{"
        + $"{Environment.NewLine}  \"root\": \"C:/Users/you/.agents\""
        + $"{Environment.NewLine}}}"
      );
    }

    string raw = File.ReadAllText (configPath);

    if (string.IsNullOrWhiteSpace (raw)) {
      throw new InvalidOperationException (
        $"omm 配置文件为空：{configPath}");
    }

    string root = ReadRoot (raw, configPath);

    if (!Directory.Exists (root)) {
      throw new InvalidOperationException ($"omm root 不存在：{root}");
    }

    return Path.GetFullPath (root);
  }

  private static string ReadRoot (string raw, string configPath) {
    JsonDocument document;

    try {
      document = JsonDocument.Parse (raw, _document_options);
    }
    catch (JsonException ex) {
      throw new InvalidOperationException (
        $"omm 配置不是合法 JSON：{configPath}", ex
      );
    }

    using (document) {
      bool missing = !document.RootElement.TryGetProperty (
        RootPropertyName, out var element
      );

      if (missing || element.ValueKind != JsonValueKind.String) {
        throw new InvalidOperationException ($"配置缺少 root：{configPath}");
      }

      return element.GetString () ?? "";
    }
  }
}
