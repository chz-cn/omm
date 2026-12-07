// Copyright (c) 2026 chz-cn
// SPDX-License-Identifier: Apache-2.0

using System;
using System.Collections.Generic;

namespace Omm;

/// <summary>
/// Creates sessions and appends sections to existing ones.
/// </summary>
/// <remarks>
/// This type carries the two overloads that the reference implementation
/// exposed as separate parameter sets. Creation requires an explicit
/// identity because "who I am" is never inferred from configuration.
/// </remarks>
public sealed class SessionWriter {
  /// <summary>
  /// The sections every new session starts with.
  /// </summary>
  /// <value>Four names, in the order they appear in a new file.</value>
  public static IReadOnlyList<string> DefaultSections { get; } =
    ["意图", "决策", "边界", "进展"];

  private readonly SessionStore _store;

  /// <summary>
  /// Initializes a new instance of the <see cref="SessionWriter"/> class.
  /// </summary>
  /// <param name="store">The store that owns the sessions.</param>
  /// <exception cref="ArgumentNullException">
  /// <paramref name="store"/> is <see langword="null"/>.
  /// </exception>
  public SessionWriter (SessionStore store) {
    ArgumentNullException.ThrowIfNull (store);

    this._store = store;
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
    string content) {
    ArgumentNullException.ThrowIfNull (content);

    if (string.IsNullOrWhiteSpace (title)) {
      throw new ArgumentException ("标题不能为空。", nameof (title));
    }

    if (string.IsNullOrWhiteSpace (identity)) {
      throw new ArgumentException (
        "-Identity 不能为空。", nameof (identity));
    }

    if (section is not null && string.IsNullOrWhiteSpace (section)) {
      throw new ArgumentException (
        "-Section 不能为空字符串。", nameof (section));
    }

    var id = SessionId.New ();
    string path = this._store.GetPath (id);

    var document = SessionDocument.Create (
      path,
      id,
      title,
      identity,
      DefaultSections);

    if (section is not null) {
      document.Sections.Set (
        section, Normalize (content));
    }

    string? directory = System.IO.Path.GetDirectoryName (path);

    if (directory is not null) {
      _ = System.IO.Directory.CreateDirectory (directory);
    }

    document.Write ();

    return ToResult (document);
  }

  /// <summary>
  /// Appends content to a section, creating the section when absent.
  /// </summary>
  /// <param name="id">The session to modify.</param>
  /// <param name="section">The section name; must not be empty.</param>
  /// <param name="content">The content to append; must not be
  /// <see langword="null"/>.</param>
  /// <returns>The updated session.</returns>
  /// <exception cref="ArgumentNullException">
  /// <paramref name="content"/> is <see langword="null"/>.
  /// </exception>
  /// <exception cref="ArgumentNullException">
  /// <paramref name="content"/> is <see langword="null"/>.
  /// </exception>
  /// <exception cref="ArgumentException">
  /// <paramref name="section"/> is empty.
  /// </exception>
  /// <exception cref="InvalidOperationException">
  /// The session is archived.
  /// </exception>
  public SessionResult Append (
    SessionId id,
    string section,
    string content) {
    ArgumentNullException.ThrowIfNull (content);

    if (string.IsNullOrWhiteSpace (section)) {
      throw new ArgumentException (
        "-Section 不能为空字符串。", nameof (section));
    }

    var document = this.ReadActive (id);
    string added = Normalize (content);

    if (document.Sections.TryGetValue (section, out string? existing)) {
      string head = existing ?? "";
      string merged = head.Length > 0 && added.Length > 0
        ? head + "\n\n" + added
        : head + added;

      document.Sections.Set (section, merged);
    }
    else {
      document.Sections.Set (section, added);
    }

    document.Save ();

    return ToResult (document);
  }

  private SessionDocument ReadActive (SessionId id) {
    var document = SessionDocument.Read (
      this._store.GetPath (id), id);

    return document.IsArchived
      ? throw new InvalidOperationException (
        $"会话 {id} 已归档（{document.FrontMatter["archived"]}），"
        + "不再接受追加。要取消归档请使用 "
        + $"SetArchived(\"{id}\", false)。")
      : document;
  }

  private static string Normalize (string content)
    => string.Join (
      "\n", Trim (content.Split ('\n')));

  private static List<string> Trim (string[] lines) {
    int start = 0;
    int end = lines.Length - 1;

    while (start <= end && string.IsNullOrWhiteSpace (lines[start])) {
      start++;
    }

    while (end >= start && string.IsNullOrWhiteSpace (lines[end])) {
      end--;
    }

    return start > end ? [] : [.. lines[start..(end + 1)]];
  }

  private static SessionResult ToResult (SessionDocument document)
    => new (
      SessionMetaFactory.Create (document), document.Sections);
}
