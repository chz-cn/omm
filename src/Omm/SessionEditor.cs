// Copyright (c) 2026 chz-cn
// SPDX-License-Identifier: Apache-2.0

using System;

namespace Omm;

/// <summary>
/// Modifies an existing session: its title, its archive state, or one
/// section body.
/// </summary>
/// <remarks>
/// An archived session is frozen. Only clearing the archive is allowed,
/// so a rejected write can never leave the file half-modified.
/// </remarks>
public sealed class SessionEditor {
  private readonly SessionStore _store;

  /// <summary>
  /// Initializes a new instance of the <see cref="SessionEditor"/> class.
  /// </summary>
  /// <param name="store">The store that owns the sessions.</param>
  /// <exception cref="ArgumentNullException">
  /// <paramref name="store"/> is <see langword="null"/>.
  /// </exception>
  public SessionEditor (SessionStore store) {
    ArgumentNullException.ThrowIfNull (store);

    this._store = store;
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
  /// The session is archived.
  /// </exception>
  public SessionResult Retitle (SessionId id, string title) {
    if (string.IsNullOrWhiteSpace (title)) {
      throw new ArgumentException (
        "-Title 不能为空字符串。", nameof (title));
    }

    var document = this.ReadActive (id);
    document.SetTitle (title);
    document.Save ();

    return ToResult (document);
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
  /// The session is already archived.
  /// </exception>
  public SessionResult SetArchived (SessionId id, bool archived) {
    var document = SessionDocument.Read (
      this._store.GetPath (id), id);

    if (archived) {
      if (document.IsArchived) {
        throw new InvalidOperationException (
          $"会话 {id} 已归档"
          + $"（{document.FrontMatter["archived"]}），"
          + "不能再归档。");
      }

      document.FrontMatter["archived"] = OmmTimestamp.Now ();
    }
    else {
      _ = document.FrontMatter.Remove ("archived");
    }

    document.Save ();

    return ToResult (document);
  }

  /// <summary>
  /// Replaces a section body.
  /// </summary>
  /// <param name="id">The session to modify.</param>
  /// <param name="section">The section name; must not be empty.</param>
  /// <param name="content">The new body.</param>
  /// <returns>The updated session.</returns>
  /// <exception cref="ArgumentException">
  /// <paramref name="section"/> is empty.
  /// </exception>
  /// <exception cref="InvalidOperationException">
  /// The session is archived.
  /// </exception>
  public SessionResult SetSection (
    SessionId id,
    string section,
    string content) {
    ArgumentNullException.ThrowIfNull (content);

    if (string.IsNullOrWhiteSpace (section)) {
      throw new ArgumentException (
        "-Section 不能为空字符串。", nameof (section));
    }

    var document = this.ReadActive (id);
    document.Sections.Set (section, Normalize (content));
    document.Save ();

    return ToResult (document);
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
  /// The session is archived.
  /// </exception>
  public SessionResult RemoveSection (SessionId id, string section) {
    if (string.IsNullOrWhiteSpace (section)) {
      throw new ArgumentException (
        "-Section 不能为空字符串。", nameof (section));
    }

    var document = this.ReadActive (id);
    document.Sections.Remove (section);
    document.Save ();

    return ToResult (document);
  }

  private SessionDocument ReadActive (SessionId id) {
    var document = SessionDocument.Read (
      this._store.GetPath (id), id);

    return document.IsArchived
      ? throw new InvalidOperationException (
        $"会话 {id} 已归档（{document.FrontMatter["archived"]}），"
        + "内容不可修改。要解冻请使用 "
        + $"SetArchived(\"{id}\", false)。")
      : document;
  }

  private static string Normalize (string content)
    => string.Join ("\n", Trim (content.Split ('\n')));

  private static string[] Trim (string[] lines) {
    int start = 0;
    int end = lines.Length - 1;

    while (start <= end && string.IsNullOrWhiteSpace (lines[start])) {
      start++;
    }

    while (end >= start && string.IsNullOrWhiteSpace (lines[end])) {
      end--;
    }

    return start > end ? [] : lines[start..(end + 1)];
  }

  private static SessionResult ToResult (SessionDocument document)
    => new (SessionMetaFactory.Create (document), document.Sections);
}
