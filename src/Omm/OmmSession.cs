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
/// <para>
/// Nothing here throws. Operations that produce a session return
/// <c>(SessionResult, OmmError)</c>; operations that produce a scalar
/// return <c>(T, OmmError)</c> or <c>TryX (out T)</c>.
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
  /// <value>
  /// An absolute directory path, or an empty string when the session was
  /// never bound, as <see langword="default"/> is.
  /// </value>
  /// <remarks>
  /// This is not an auto-property because <see langword="default"/> skips
  /// the constructor, so the unbound case must be normalized on read rather
  /// than on construction.
  /// </remarks>
  public string Root => this._root ?? "";

  /// <summary>
  /// Gets the directory that holds every session bucket.
  /// </summary>
  /// <value>
  /// An absolute directory path, or an empty string when unbound.
  /// </value>
  public string SessionsDirectory
    => this.Root.Length is 0
      ? ""
      : Path.Combine (this.Root, SessionsDirectoryName);

  /// <summary>
  /// The sections every new session starts with.
  /// </summary>
  /// <value>
  /// Four names, in the order they appear in a new file. Each access
  /// returns a fresh list, so a caller may reorder or extend its copy
  /// without affecting sessions created later.
  /// </value>
  public static List<string> DefaultSections
    => ["意图", "决策", "边界", "进展"];

  /// <summary>
  /// Opens the memory root named by the configuration file.
  /// </summary>
  /// <param name="session">Receives the session on success.</param>
  /// <returns>
  /// <see cref="OmmError.None"/> on success; otherwise the configuration
  /// error that prevented opening.
  /// </returns>
  public static OmmError TryOpen (out OmmSession session) {
    session = default;

    var error = OmmConfiguration.TryLoadRoot (out string root);

    if (error is not OmmError.None) {
      return error;
    }

    session = new OmmSession (root, OmmConfiguration.GetConfigPath ());
    return OmmError.None;
  }

  /// <summary>
  /// Opens a specific memory root without reading a configuration file.
  /// </summary>
  /// <param name="root">An existing directory.</param>
  /// <param name="session">Receives the session on success.</param>
  /// <returns>
  /// <see cref="OmmError.None"/> on success;
  /// <see cref="OmmError.RootNotFound"/> when <paramref name="root"/> is
  /// blank or does not exist.
  /// </returns>
  public static OmmError TryOpen (string? root, out OmmSession session) {
    session = default;

    if (string.IsNullOrWhiteSpace (root) || !Directory.Exists (root)) {
      return OmmError.RootNotFound;
    }

    session = new OmmSession (Path.GetFullPath (root), null);
    return OmmError.None;
  }

  /// <summary>
  /// Gets the path of a session file.
  /// </summary>
  /// <param name="id">The session identifier.</param>
  /// <returns>
  /// The absolute path the identifier maps to, or an empty string when the
  /// session is unbound.
  /// </returns>
  public string GetPath (SessionId id) {
    if (this.Root.Length is 0) {
      return "";
    }

    string text = id.ToString ();

    return Path.Combine (
      Path.Combine (this.SessionsDirectory, text[..2]),
      text[2..] + ".md"
    );
  }

  /// <summary>
  /// Lists every session, including archived ones.
  /// </summary>
  /// <returns>
  /// The metadata of every readable session, and
  /// <see cref="OmmError.None"/>. A root with no sessions yields an empty
  /// list; a session file that cannot be read or parsed is skipped rather
  /// than failing the whole listing.
  /// </returns>
  public (List<SessionMeta> Sessions, OmmError Error) List () {
    var results = new List<SessionMeta> ();

    if (this.Root.Length is 0) {
      return (results, OmmError.Unbound);
    }

    if (!Directory.Exists (this.SessionsDirectory)) {
      return (results, OmmError.None);
    }

    string[] buckets;
    string[] paths;

    try {
      buckets = Directory.GetDirectories (this.SessionsDirectory);
    }
    catch (IOException) {
      return (results, OmmError.IoFailure);
    }
    catch (UnauthorizedAccessException) {
      return (results, OmmError.IoFailure);
    }

    foreach (string bucket in buckets) {
      try {
        paths = Directory.GetFiles (bucket, "*.md");
      }
      catch (IOException) {
        continue;
      }
      catch (UnauthorizedAccessException) {
        continue;
      }

      foreach (string path in paths) {
        if (!SessionId.TryParse (GetIdText (path), out var id)) {
          continue;
        }

        var (document, readError) = SessionDocument.Read (path, id);

        if (document is null || readError is not OmmError.None) {
          continue;
        }

        if (SessionMetaFactory.Create (document, out var meta)
          is not OmmError.None) {
          continue;
        }

        results.Add (meta);
      }
    }

    return (results, OmmError.None);
  }

  /// <summary>
  /// Reads one session with every section.
  /// </summary>
  /// <param name="id">The session to read.</param>
  /// <returns>
  /// The session and <see cref="OmmError.None"/>, or a default result and
  /// the reason it could not be read.
  /// </returns>
  public (SessionResult Result, OmmError Error) Get (SessionId id)
    => this.Get (id, null);

  /// <summary>
  /// Reads one session, optionally restricted to a single section.
  /// </summary>
  /// <param name="id">The session to read.</param>
  /// <param name="section">
  /// The section to return, or <see langword="null"/> for every section.
  /// </param>
  /// <returns>
  /// The session and <see cref="OmmError.None"/>; otherwise a default
  /// result and the reason. <see cref="OmmError.SectionNotFound"/> means the
  /// session exists but has no such section.
  /// </returns>
  public (SessionResult Result, OmmError Error) Get (
    SessionId id, string? section) {
    if (section is not null && !Sections.IsNameValid (section)) {
      return (default, OmmError.SectionNameInvalid);
    }

    var (document, error) = this.ReadDocument (id);

    if (document is null) {
      return (default, error);
    }

    if (SessionMetaFactory.Create (document, out var meta)
      is not OmmError.None) {
      return (default, OmmError.FrontMatterMissing);
    }

    if (section is null) {
      return (
        new SessionResult (OmmError.None, meta, document.Sections),
        OmmError.None
      );
    }

    if (!document.Sections.TryGetValue (section, out string? body)) {
      return (default, OmmError.SectionNotFound);
    }

    var only = new Sections ();
    var setError = only.Set (section, body ?? "");

    if (setError is not OmmError.None) {
      return (default, setError);
    }

    return (
      new SessionResult (OmmError.None, meta, only),
      OmmError.None
    );
  }

  /// <summary>
  /// Creates a session.
  /// </summary>
  /// <param name="title">The session title; must not be blank.</param>
  /// <param name="identity">The owning identity; must not be blank.</param>
  /// <returns>
  /// The new session and <see cref="OmmError.None"/>, or a default result
  /// and the reason it could not be created.
  /// </returns>
  public (SessionResult Result, OmmError Error) Create (
    string? title, string? identity)
    => this.Create (title, identity, null, "");

  /// <summary>
  /// Creates a session and writes one section.
  /// </summary>
  /// <param name="title">The session title; must not be blank.</param>
  /// <param name="identity">The owning identity; must not be blank.</param>
  /// <param name="section">
  /// The section to populate, or <see langword="null"/> to leave every
  /// section empty.
  /// </param>
  /// <param name="content">The section body.</param>
  /// <returns>
  /// The new session and <see cref="OmmError.None"/>, or a default result
  /// and the reason it could not be created.
  /// </returns>
  public (SessionResult Result, OmmError Error) Create (
    string? title,
    string? identity,
    string? section,
    string? content
  ) {
    if (title is null || !Sections.IsNameValid (title)) {
      return (default, OmmError.TitleInvalid);
    }

    if (identity is null || !Sections.IsNameValid (identity)) {
      return (default, OmmError.IdentityInvalid);
    }

    if (section is not null && !Sections.IsNameValid (section)) {
      return (default, OmmError.SectionNameInvalid);
    }

    if (content is null) {
      return (default, OmmError.ContentNull);
    }

    if (this.Root.Length is 0) {
      return (default, OmmError.Unbound);
    }

    if (section is not null && SessionDocument.HasHeadingLine (content)) {
      return (default, OmmError.ContentHasHeading);
    }

    var id = SessionId.New ();
    string path = this.GetPath (id);
    string? directory = Path.GetDirectoryName (path);

    if (directory is not null) {
      try {
        _ = Directory.CreateDirectory (directory);
      }
      catch (IOException) {
        return (default, OmmError.IoFailure);
      }
      catch (UnauthorizedAccessException) {
        return (default, OmmError.IoFailure);
      }
    }

    var document = SessionDocument.Create (
      path, id, title, identity, DefaultSections
    );

    if (section is not null) {
      var setError = document.Sections.Set (section, Normalize (content));

      if (setError is not OmmError.None) {
        return (default, setError);
      }
    }

    var writeError = document.Write ();

    if (writeError is not OmmError.None) {
      return (default, writeError);
    }

    return FromDocument (document);
  }

  /// <summary>
  /// Appends content to a section, creating the section when absent.
  /// </summary>
  /// <param name="id">The session to modify.</param>
  /// <param name="section">The section name; must not be blank.</param>
  /// <param name="content">The content to append; must not be null.</param>
  /// <returns>
  /// The updated session and <see cref="OmmError.None"/>, or a default
  /// result and the reason it could not be modified.
  /// </returns>
  public (SessionResult Result, OmmError Error) Append (
    SessionId id,
    string? section,
    string? content
  ) {
    if (section is null || !Sections.IsNameValid (section)) {
      return (default, OmmError.SectionNameInvalid);
    }

    if (content is null) {
      return (default, OmmError.ContentNull);
    }

    if (SessionDocument.HasHeadingLine (content)) {
      return (default, OmmError.ContentHasHeading);
    }

    var (document, error) = this.ReadActive (id);

    if (document is null) {
      return (default, error);
    }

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

    var setError = document.Sections.Set (section, merged);

    if (setError is not OmmError.None) {
      return (default, setError);
    }

    var saveError = document.Save ();

    if (saveError is not OmmError.None) {
      return (default, saveError);
    }

    return FromDocument (document);
  }

  /// <summary>
  /// Replaces the session title.
  /// </summary>
  /// <param name="id">The session to modify.</param>
  /// <param name="title">The new title; must not be blank.</param>
  /// <returns>
  /// The updated session and <see cref="OmmError.None"/>, or a default
  /// result and the reason it could not be modified.
  /// </returns>
  public (SessionResult Result, OmmError Error) Retitle (
    SessionId id, string? title) {
    if (title is null || !Sections.IsNameValid (title)) {
      return (default, OmmError.TitleInvalid);
    }

    var (document, error) = this.ReadActive (id);

    if (document is null) {
      return (default, error);
    }

    document.SetTitle (title);

    var saveError = document.Save ();

    if (saveError is not OmmError.None) {
      return (default, saveError);
    }

    return FromDocument (document);
  }

  /// <summary>
  /// Sets the archive state.
  /// </summary>
  /// <param name="id">The session to modify.</param>
  /// <param name="archived">
  /// <see langword="true"/> to archive the session;
  /// <see langword="false"/> to clear the archive.
  /// </param>
  /// <returns>
  /// The updated session and <see cref="OmmError.None"/>, or a default
  /// result and the reason it could not be modified.
  /// <see cref="OmmError.SessionAlreadyArchived"/> means the archive stamp
  /// is already present.
  /// </returns>
  public (SessionResult Result, OmmError Error) SetArchived (
    SessionId id, bool archived) {
    var (document, error) = this.ReadDocument (id);

    if (document is null) {
      return (default, error);
    }

    if (archived) {
      if (document.IsArchived) {
        return (default, OmmError.SessionAlreadyArchived);
      }

      document.FrontMatter["archived"] = OmmTimestamp.Now ();
    }
    else {
      _ = document.FrontMatter.Remove ("archived");
    }

    var saveError = document.Save ();

    if (saveError is not OmmError.None) {
      return (default, saveError);
    }

    return FromDocument (document);
  }

  /// <summary>
  /// Replaces a section body.
  /// </summary>
  /// <param name="id">The session to modify.</param>
  /// <param name="section">The section name; must not be blank.</param>
  /// <param name="content">The new body.</param>
  /// <returns>
  /// The updated session and <see cref="OmmError.None"/>, or a default
  /// result and the reason it could not be modified.
  /// </returns>
  public (SessionResult Result, OmmError Error) SetSection (
    SessionId id,
    string? section,
    string? content
  ) {
    if (section is null || !Sections.IsNameValid (section)) {
      return (default, OmmError.SectionNameInvalid);
    }

    if (content is null) {
      return (default, OmmError.ContentNull);
    }

    if (SessionDocument.HasHeadingLine (content)) {
      return (default, OmmError.ContentHasHeading);
    }

    var (document, error) = this.ReadActive (id);

    if (document is null) {
      return (default, error);
    }

    var setError = document.Sections.Set (section, Normalize (content));

    if (setError is not OmmError.None) {
      return (default, setError);
    }

    var saveError = document.Save ();

    if (saveError is not OmmError.None) {
      return (default, saveError);
    }

    return FromDocument (document);
  }

  /// <summary>
  /// Removes a section entirely, including its heading.
  /// </summary>
  /// <param name="id">The session to modify.</param>
  /// <param name="section">The section name; must not be blank.</param>
  /// <returns>
  /// The updated session and <see cref="OmmError.None"/>, or a default
  /// result and the reason it could not be modified. Removing a section that
  /// does not exist succeeds.
  /// </returns>
  public (SessionResult Result, OmmError Error) RemoveSection (
    SessionId id, string? section) {
    if (section is null || !Sections.IsNameValid (section)) {
      return (default, OmmError.SectionNameInvalid);
    }

    var (document, error) = this.ReadActive (id);

    if (document is null) {
      return (default, error);
    }

    var removeError = document.Sections.Remove (section);

    if (removeError is not OmmError.None) {
      return (default, removeError);
    }

    var saveError = document.Save ();

    if (saveError is not OmmError.None) {
      return (default, saveError);
    }

    return FromDocument (document);
  }

  /// <summary>
  /// Reports the memory root and the session counts.
  /// </summary>
  /// <param name="status">Receives the current status on success.</param>
  /// <returns>
  /// <see cref="OmmError.None"/> on success; otherwise the reason the counts
  /// could not be produced.
  /// </returns>
  public OmmError TryGetStatus (out SessionStatus status) {
    status = default;

    if (this.Root.Length is 0) {
      return OmmError.Unbound;
    }

    var (sessions, error) = this.List ();

    if (error is not OmmError.None) {
      return error;
    }

    int active = 0;

    foreach (var meta in sessions) {
      if (!meta.IsArchived) {
        active++;
      }
    }

    status = new SessionStatus (
      this.Root,
      this._config_path ?? "",
      sessions.Count,
      active,
      this.SessionsDirectory
    );

    return OmmError.None;
  }

  /// <summary>
  /// Returns a description of the bound root.
  /// </summary>
  /// <returns>The root path, or a note when unbound.</returns>
  public override string ToString ()
    => this.Root.Length is 0
      ? "{unbound}"
      : string.Create (CultureInfo.InvariantCulture, $"{this.Root}");

  private static (SessionResult Result, OmmError Error) FromDocument (
    SessionDocument document) {
    if (SessionMetaFactory.Create (document, out var meta)
      is not OmmError.None) {
      return (default, OmmError.FrontMatterMissing);
    }

    return (
      new SessionResult (OmmError.None, meta, document.Sections),
      OmmError.None
    );
  }

  private (SessionDocument? Document, OmmError Error) ReadDocument (
    SessionId id) {
    if (this.Root.Length is 0) {
      return (null, OmmError.Unbound);
    }

    return SessionDocument.Read (this.GetPath (id), id);
  }

  private (SessionDocument? Document, OmmError Error) ReadActive (
    SessionId id) {
    var (document, error) = this.ReadDocument (id);

    if (document is null) {
      return (null, error);
    }

    if (document.IsArchived) {
      return (null, OmmError.SessionArchived);
    }

    return (document, OmmError.None);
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
}
