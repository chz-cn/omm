// Copyright (c) 2026 chz-cn
// SPDX-License-Identifier: Apache-2.0

using System;
using System.Collections.Generic;

namespace Omm;

/// <summary>
/// Reads sessions and lists them.
/// </summary>
/// <remarks>
/// Listing returns metadata only. Detail returns the metadata together
/// with the section bodies, either all of them or a single named one.
/// </remarks>
public sealed class SessionReader {
  private readonly SessionStore _store;

  /// <summary>
  /// Initializes a new instance of the <see cref="SessionReader"/> class.
  /// </summary>
  /// <param name="store">The store that owns the sessions.</param>
  /// <exception cref="ArgumentNullException">
  /// <paramref name="store"/> is <see langword="null"/>.
  /// </exception>
  public SessionReader (SessionStore store) {
    ArgumentNullException.ThrowIfNull (store);

    this._store = store;
  }

  /// <summary>
  /// Lists every session, including archived ones.
  /// </summary>
  /// <returns>The metadata of every session found.</returns>
  public IReadOnlyList<SessionMeta> List () {
    List<SessionMeta> results = [];

    foreach (string path in this._store.EnumeratePaths ()) {
      var id = SessionStore.GetIdFromPath (path);
      var document = SessionDocument.Read (path, id);
      results.Add (SessionMetaFactory.Create (document));
    }

    return results;
  }

  /// <summary>
  /// Reads one session with every section.
  /// </summary>
  /// <param name="id">The session to read.</param>
  /// <returns>The session.</returns>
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
  /// The session has no section named <paramref name="section"/>.
  /// </exception>
  public SessionResult Get (SessionId id, string? section) {
    if (section is not null && string.IsNullOrWhiteSpace (section)) {
      throw new ArgumentException (
        "-Section 不能为空字符串。", nameof (section));
    }

    var document = SessionDocument.Read (
      this._store.GetPath (id), id);

    SectionCollection sections;

    if (section is null) {
      sections = document.Sections;
    }
    else {
      if (!document.Sections.TryGetValue (section, out string? body)) {
        string available = string.Join (" / ", document.Sections.Keys);

        throw new InvalidOperationException (
          $"会话 {id} 没有节「{section}」。现有节：{available}");
      }

      sections = new SectionCollection ();
      sections.Set (section, body ?? "");
    }

    return new SessionResult (
      SessionMetaFactory.Create (document), sections);
  }
}
