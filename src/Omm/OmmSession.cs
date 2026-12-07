// Copyright (c) 2026 chz-cn
// SPDX-License-Identifier: Apache-2.0

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;

namespace Omm;

/// <summary>
/// Every session operation, bound to one memory root.
/// </summary>
/// <remarks>
/// This is the only entry point. It holds the root path and does the
/// reading, writing, and archiving itself; there are no per-operation
/// helper objects to allocate.
/// <para>
/// Pass it by value. It owns no mutable state beyond the root path, and
/// every mutation goes straight to disk.
/// </para>
/// </remarks>
public readonly struct OmmSession {
  private const string SessionsDirectoryName = "sessions";

  private readonly string? _root;

  private readonly string? _config_path;

  private OmmSession (string root, string? configPath) {
    this._root = root;
    this._config_path = configPath;
  }

  /// <summary>
  /// Gets the memory root directory.
  /// </summary>
  /// <value>An absolute directory path.</value>
  /// <exception cref="InvalidOperationException">
  /// The session was created without a root, as
  /// <see langword="default"/> does.
  /// </exception>
  public string Root => this._root
    ?? throw new InvalidOperationException (
      "OmmSession 未经初始化。请使用 Open。");

  /// <summary>
  /// Gets the directory that holds every session bucket.
  /// </summary>
  /// <value>An absolute directory path.</value>
  public string SessionsDirectory
    => Path.Combine (this.Root, SessionsDirectoryName);

  /// <summary>
  /// The sections every new session starts with.
  /// </summary>
  /// <value>Four names, in the order they appear in a new file.</value>
  public static IReadOnlyList<string> DefaultSections { get; } =
    ["意图", "决策", "边界", "进展"];

  /// <summary>
  /// Opens the memory root named by the configuration file.
  /// </summary>
  /// <returns>A session bound to the configured root.</returns>
  /// <exception cref="InvalidOperationException">
  /// The configuration is missing, empty, malformed, or names a root that
  /// does not exist.
  /// </exception>
  public static OmmSession Open ()
    => new (OmmConfiguration.LoadRoot (), OmmConfiguration.GetConfigPath ());

  /// <summary>
  /// Opens a specific memory root without reading a configuration file.
  /// </summary>
  /// <param name="root">An existing directory.</param>
  /// <returns>A session bound to <paramref name="root"/>.</returns>
  /// <exception cref="ArgumentNullException">
  /// <paramref name="root"/> is <see langword="null"/>.
  /// </exception>
  /// <exception cref="DirectoryNotFoundException">
  /// <paramref name="root"/> does not exist.
  /// </exception>
  public static OmmSession Open (string root) {
    ArgumentNullException.ThrowIfNull (root);

    if (!Directory.Exists (root)) {
      throw new DirectoryNotFoundException (
        $"omm root 不存在：{root}");
    }

    return new OmmSession (Path.GetFullPath (root), null);
  }

  /// <summary>
  /// Gets the path of a session file.
  /// </summary>
  /// <param name="id">The session identifier.</param>
  /// <returns>The absolute path the identifier maps to.</returns>
  public string GetPath (SessionId id) {
    string text = id.ToString ();

    return Path.Combine (
      Path.Combine (this.SessionsDirectory, text[..2]), text[2..] + ".md");
  }

  /// <summary>
  /// Lists every session, including archived ones.
  /// </summary>
  /// <returns>The metadata of every session found.</returns>
  public List<SessionMeta> List () {
    var results = new List<SessionMeta> ();

    if (!Directory.Exists (this.SessionsDirectory)) {
      return results;
    }

    foreach (string bucket in Directory.EnumerateDirectories (
      this.SessionsDirectory)) {
      foreach (string path in Directory.EnumerateFiles (bucket, "*.md")) {
        if (!SessionId.TryParse (GetIdText (path), out var id)) {
          continue;
        }

        results.Add (SessionMetaFactory.Create (
          SessionDocument.Read (path, id)));
      }
    }

    return results;
  }

  /// <summary>
  /// Reads one session with every section.
  /// </summary>
  /// <param name="id">The session to read.</param>
  /// <returns>The session.</returns>
  /// <exception cref="InvalidOperationException">
  /// The session file does not exist.
  /// </exception>
  public SessionResult Get (SessionId id) => this.Get (id, null);

  /// <summary>
  /// Reads one session, optionally restricted to a single section.
  /// </summary>
  /// <param name="id">The session to read.</param>
  /// <param name="section">
  /// The section to return, or <see langword="null"/> for every section.
  /// </param>
  /// <returns>The session.</returns>
  /// <exception cref="ArgumentException">
  /// <paramref name="section"/> is empty.
  /// </exception>
  /// <exception cref="InvalidOperationException">
  /// The session file does not exist, or has no section named
  /// <paramref name="section"/>.
  /// </exception>
  public SessionResult Get (SessionId id, string? section) {
    if (section is not null && string.IsNullOrWhiteSpace (section)) {
      throw new ArgumentException (
        "-Section 不能为空字符串。", nameof (section)
      );
    }

    var document = SessionDocument.Read (this.GetPath (id), id);
    var meta = SessionMetaFactory.Create (document);

    if (section is null) {
      return new SessionResult (meta, document.Sections);
    }

    if (!document.Sections.TryGetValue (section, out string? body)) {
      string available = string.Join (" / ", document.Sections.Keys);

      throw new InvalidOperationException (
        $"会话 {id} 没有节「{section}」。现有节：{available}");
    }

    var only = new Sections ();
    only.Set (section, body ?? "");

    return new SessionResult (meta, only);
  }

  /// <summary>
  /// Creates a session.
  /// </summary>
  /// <param name="title">The session title; must not be empty.</param>
  /// <param name="identity">The owning identity; must not be empty.</param>
  /// <returns>The new session.</returns>
  /// <exception cref="ArgumentException">
  /// <paramref name="title"/> or <paramref name="identity"/> is empty.
  /// </exception>
  public SessionResult Create (string title, string identity)
    => this.Create (title, identity, null, "");

  /// <summary>
  /// Creates a session and writes one section.
  /// </summary>
  /// <param name="title">The session title; must not be empty.</param>
  /// <param name="identity">The owning identity; must not be empty.</param>
  /// <param name="section">The section to populate; must not be empty.</param>
  /// <param name="content">The section body.</param>
  /// <returns>The new session.</returns>
  /// <exception cref="ArgumentNullException">
  /// <paramref name="content"/> is <see langword="null"/>.
  /// </exception>
  /// <exception cref="ArgumentException">
  /// <paramref name="title"/>, <paramref name="identity"/>, or
  /// <paramref name="section"/> is empty.
  /// </exception>
  public SessionResult Create (
    string title,
    string identity,
    string? section,
    string content
  ) {
    ArgumentNullException.ThrowIfNull (content);

    if (string.IsNullOrWhiteSpace (title)) {
      throw new ArgumentException ("标题不能为空。", nameof (title));
    }

    if (string.IsNullOrWhiteSpace (identity)) {
      throw new ArgumentException (
        "-Identity 不能为空。", nameof (identity)
      );
    }

    if (section is not null && string.IsNullOrWhiteSpace (section)) {
      throw new ArgumentException (
        "-Section 不能为空字符串。", nameof (section)
      );
    }

    var id = SessionId.New ();
    string path = this.GetPath (id);
    string? directory = Path.GetDirectoryName (path);

    if (directory is not null) {
      _ = Directory.CreateDirectory (directory);
    }

    var document = SessionDocument.Create (
      path, id, title, identity, DefaultSections
    );

    if (section is not null) {
      document.Sections.Set (section, Normalize (content));
    }

    document.Write ();

    return new SessionResult (
      SessionMetaFactory.Create (document), document.Sections
    );
  }

  /// <summary>
  /// Appends content to a section, creating the section when absent.
  /// </summary>
  /// <param name="id">The session to modify.</param>
  /// <param name="section">The section name; must not be empty.</param>
  /// <param name="content">
  /// The content to append; must not be <see langword="null"/>.
  /// </param>
  /// <returns>The updated session.</returns>
  /// <exception cref="ArgumentNullException">
  /// <paramref name="content"/> is <see langword="null"/>.
  /// </exception>
  /// <exception cref="ArgumentException">
  /// <paramref name="section"/> is empty.
  /// </exception>
  /// <exception cref="InvalidOperationException">
  /// The session file does not exist, or the session is archived.
  /// </exception>
  public SessionResult Append (
    SessionId id,
    string section,
    string content
  ) {
    ArgumentNullException.ThrowIfNull (content);

    if (string.IsNullOrWhiteSpace (section)) {
      throw new ArgumentException (
        "-Section 不能为空字符串。", nameof (section)
      );
    }

    var document = this.ReadActive (id);
    string added = Normalize (content);
    string merged;

    if (!document.Sections.TryGetValue (section, out string? existing)) {
      merged = added;
    }
    else if (existing.Length > 0 && added.Length > 0) {
      merged = existing + "\n\n" + added;
    }
    else {
      merged = existing + added;
    }

    document.Sections.Set (section, merged);
    document.Save ();

    return new SessionResult (
      SessionMetaFactory.Create (document), document.Sections
    );
  }

  /// <summary>
  /// Replaces the session title.
  /// </summary>
  /// <param name="id">The session to modify.</param>
  /// <param name="title">The new title; must not be empty.</param>
  /// <returns>The updated session.</returns>
  /// <exception cref="ArgumentException">
  /// <paramref name="title"/> is empty.
  /// </exception>
  /// <exception cref="InvalidOperationException">
  /// The session file does not exist, or the session is archived.
  /// </exception>
  public SessionResult Retitle (SessionId id, string title) {
    if (string.IsNullOrWhiteSpace (title)) {
      throw new ArgumentException ("-Title 不能为空字符串。", nameof (title));
    }

    var document = this.ReadActive (id);
    document.SetTitle (title);
    document.Save ();

    return new SessionResult (
      SessionMetaFactory.Create (document), document.Sections
    );
  }

  /// <summary>
  /// Sets the archive state.
  /// </summary>
  /// <param name="id">The session to modify.</param>
  /// <param name="archived">
  /// <see langword="true"/> to archive the session;
  /// <see langword="false"/> to clear the archive.
  /// </param>
  /// <returns>The updated session.</returns>
  /// <exception cref="InvalidOperationException">
  /// The session file does not exist, or is already archived.
  /// </exception>
  public SessionResult SetArchived (SessionId id, bool archived) {
    var document = SessionDocument.Read (this.GetPath (id), id);

    if (archived) {
      if (document.IsArchived) {
        string stamp = document.FrontMatter["archived"];

        throw new InvalidOperationException (
          $"会话 {id} 已归档（{stamp}），不能再归档。");
      }

      document.FrontMatter["archived"] = OmmTimestamp.Now ();
    }
    else {
      _ = document.FrontMatter.Remove ("archived");
    }

    document.Save ();

    return new SessionResult (
      SessionMetaFactory.Create (document), document.Sections
    );
  }

  /// <summary>
  /// Replaces a section body.
  /// </summary>
  /// <param name="id">The session to modify.</param>
  /// <param name="section">The section name; must not be empty.</param>
  /// <param name="content">The new body.</param>
  /// <returns>The updated session.</returns>
  /// <exception cref="ArgumentNullException">
  /// <paramref name="content"/> is <see langword="null"/>.
  /// </exception>
  /// <exception cref="ArgumentException">
  /// <paramref name="section"/> is empty.
  /// </exception>
  /// <exception cref="InvalidOperationException">
  /// The session file does not exist, or the session is archived.
  /// </exception>
  public SessionResult SetSection (
    SessionId id,
    string section,
    string content
  ) {
    ArgumentNullException.ThrowIfNull (content);

    if (string.IsNullOrWhiteSpace (section)) {
      throw new ArgumentException (
        "-Section 不能为空字符串。", nameof (section)
      );
    }

    var document = this.ReadActive (id);
    document.Sections.Set (section, Normalize (content));
    document.Save ();

    return new SessionResult (
      SessionMetaFactory.Create (document), document.Sections
    );
  }

  /// <summary>
  /// Removes a section entirely, including its heading.
  /// </summary>
  /// <param name="id">The session to modify.</param>
  /// <param name="section">The section name; must not be empty.</param>
  /// <returns>The updated session.</returns>
  /// <remarks>
  /// Removing a section that does not exist succeeds without error.
  /// </remarks>
  /// <exception cref="ArgumentException">
  /// <paramref name="section"/> is empty.
  /// </exception>
  /// <exception cref="InvalidOperationException">
  /// The session file does not exist, or the session is archived.
  /// </exception>
  public SessionResult RemoveSection (SessionId id, string section) {
    if (string.IsNullOrWhiteSpace (section)) {
      throw new ArgumentException (
        "-Section 不能为空字符串。", nameof (section)
      );
    }

    var document = this.ReadActive (id);
    document.Sections.Remove (section);
    document.Save ();

    return new SessionResult (
      SessionMetaFactory.Create (document), document.Sections
    );
  }

  /// <summary>
  /// Reports the memory root and the session counts.
  /// </summary>
  /// <returns>The current status.</returns>
  public SessionStatus GetStatus () {
    var sessions = this.List ();
    int active = 0;

    foreach (var meta in sessions) {
      if (!meta.IsArchived) {
        active++;
      }
    }

    return new SessionStatus (
      this.Root,
      this._config_path ?? "",
      sessions.Count,
      active,
      this.SessionsDirectory
    );
  }

  private SessionDocument ReadActive (SessionId id) {
    var document = SessionDocument.Read (this.GetPath (id), id);

    if (document.IsArchived) {
      string stamp = document.FrontMatter["archived"];

      throw new InvalidOperationException (
        $"会话 {id} 已归档（{stamp}），内容不可修改。"
        + $"要解冻请使用 SetArchived(\"{id}\", false)。"
      );
    }

    return document;
  }

  private static string GetIdText (string path) {
    string leaf = Path.GetFileNameWithoutExtension (path);
    string? bucket = Path.GetFileName (Path.GetDirectoryName (path));

    return (bucket ?? "") + leaf;
  }

  private static string Normalize (string content) {
    string[] lines = content.Split ('\n');
    int start = 0;
    int end = lines.Length - 1;

    while (start <= end && string.IsNullOrWhiteSpace (lines[start])) {
      start++;
    }

    while (end >= start && string.IsNullOrWhiteSpace (lines[end])) {
      end--;
    }

    if (start > end) {
      return "";
    }

    return string.Join ("\n", lines[start..(end + 1)]);
  }

  /// <summary>
  /// Returns a description of the bound root.
  /// </summary>
  /// <returns>The root path, or a note when unbound.</returns>
  public override string ToString ()
    => this._root is null
      ? "{unbound}"
      : string.Create (CultureInfo.InvariantCulture, $"{this._root}");
}
