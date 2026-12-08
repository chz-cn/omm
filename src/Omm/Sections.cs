// Copyright (c) 2026 chz-cn
// SPDX-License-Identifier: Apache-2.0

using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;

namespace Omm;

/// <summary>
/// An ordered collection of named sections, keyed case-insensitively.
/// </summary>
/// <remarks>
/// This is a mutable value type. Pass it by <see langword="ref"/> when
/// mutating, otherwise the caller works on a copy.
/// <para>
/// It deliberately implements no collection interface: a boxed copy would
/// silently detach from the original, which is the failure this shape is
/// meant to avoid.
/// </para>
/// <para>
/// The backing fields are initialized on first use, so
/// <see langword="default"/> is a valid empty collection. That
/// initialization writes to the instance, so a mutation reached through a
/// property that copies the value is lost. Hold a variable, or reach the
/// collection through a <see langword="ref"/> property.
/// </para>
/// </remarks>
public struct Sections {
  private List<string>? _names;
  private Dictionary<string, string>? _entries;

  /// <summary>
  /// Gets the section names in file order.
  /// </summary>
  /// <value>The stored names, or an empty list for a default value.</value>
  public readonly List<string> Keys => this._names ?? [];

  /// <summary>
  /// Gets the number of sections.
  /// </summary>
  /// <value>A non-negative count.</value>
  public readonly int Count => this._names?.Count ?? 0;

  /// <summary>
  /// Gets a value indicating whether any section is present.
  /// </summary>
  /// <value><see langword="true"/> when at least one section exists.</value>
  public readonly bool IsEmpty => this.Count == 0;

  /// <summary>
  /// Gets the body of a section.
  /// </summary>
  /// <param name="key">The section name.</param>
  /// <value>
  /// The section body, or <see langword="null"/> when no section is named
  /// <paramref name="key"/>.
  /// </value>
  public readonly string? this[string? key] {
    get {
      if (key is null || this._entries is null) {
        return null;
      }

      return this._entries.GetValueOrDefault (key);
    }
  }

  /// <summary>
  /// Adds a section, or replaces one with a matching name.
  /// </summary>
  /// <param name="name">The section name.</param>
  /// <param name="content">The section body.</param>
  /// <returns>
  /// <see cref="OmmError.None"/> on success;
  /// <see cref="OmmError.SectionNameInvalid"/> when <paramref name="name"/>
  /// is blank or holds a line break;
  /// <see cref="OmmError.ContentNull"/> when <paramref name="content"/> is
  /// <see langword="null"/>.
  /// </returns>
  public OmmError Set (string? name, string? content) {
    if (name is null || !IsNameValid (name)) {
      return OmmError.SectionNameInvalid;
    }

    if (content is null) {
      return OmmError.ContentNull;
    }

    this._names ??= [];
    this._entries ??= new Dictionary<string, string> (
      StringComparer.OrdinalIgnoreCase);

    if (this._entries.TryAdd (name, content)) {
      this._names.Add (name);
      return OmmError.None;
    }

    this._entries[name] = content;

    int index = this._names.FindIndex (
      (existing) => string.Equals (
        existing, name, StringComparison.OrdinalIgnoreCase)
    );

    if (index >= 0) {
      this._names[index] = name;
    }

    return OmmError.None;
  }

  /// <summary>
  /// Removes a section when present.
  /// </summary>
  /// <param name="name">The section name.</param>
  /// <returns>
  /// <see cref="OmmError.None"/> on success, including when no section is
  /// named <paramref name="name"/>;
  /// <see cref="OmmError.SectionNameInvalid"/> when <paramref name="name"/>
  /// is blank or holds a line break.
  /// </returns>
  public readonly OmmError Remove (string? name) {
    if (name is null || !IsNameValid (name)) {
      return OmmError.SectionNameInvalid;
    }

    if (this._entries?.Remove (name) != true) {
      return OmmError.None;
    }

    _ = this._names?.RemoveAll (
      (existing) => string.Equals (
        existing, name, StringComparison.OrdinalIgnoreCase)
    );

    return OmmError.None;
  }

  /// <summary>
  /// Determines whether a section is present.
  /// </summary>
  /// <param name="key">The section name.</param>
  /// <returns>
  /// <see langword="true"/> when a section is named
  /// <paramref name="key"/>; otherwise <see langword="false"/>.
  /// </returns>
  public readonly bool ContainsKey (string? key)
    => key is not null && this._entries?.ContainsKey (key) == true;

  /// <summary>
  /// Reads the body of a section.
  /// </summary>
  /// <param name="key">The section name.</param>
  /// <param name="value">Receives the body when present.</param>
  /// <returns>
  /// <see langword="true"/> when the section exists; otherwise
  /// <see langword="false"/>.
  /// </returns>
  public readonly bool TryGetValue (
    string? key,
    [MaybeNullWhen (false)] out string value) {
    if (key is null || this._entries is null) {
      value = null;
      return false;
    }

    return this._entries.TryGetValue (key, out value);
  }

  /// <summary>
  /// Copies the sections into a detached list of pairs.
  /// </summary>
  /// <returns>
  /// One entry per section, in file order. Unlike the collection itself,
  /// the list is safe to hold across mutations.
  /// </returns>
  public readonly List<KeyValuePair<string, string>> ToList () {
    var pairs = new List<KeyValuePair<string, string>> (this.Count);

    if (this._names is null || this._entries is null) {
      return pairs;
    }

    foreach (string name in this._names) {
      pairs.Add (new KeyValuePair<string, string> (
        name, this._entries[name]));
    }

    return pairs;
  }

  /// <summary>
  /// Determines whether a candidate can be written as a heading name.
  /// </summary>
  /// <param name="name">The candidate name.</param>
  /// <returns>
  /// <see langword="true"/> when the name is non-blank and holds no line
  /// break.
  /// </returns>
  internal static bool IsNameValid (string name)
    => !string.IsNullOrWhiteSpace (name) && !HasLineBreak (name);

  /// <summary>
  /// Determines whether text holds a line break.
  /// </summary>
  /// <param name="text">The candidate text.</param>
  /// <returns>
  /// <see langword="true"/> when the text holds a newline or carriage
  /// return.
  /// </returns>
  internal static bool HasLineBreak (string text)
    => text.Contains ('\n', StringComparison.Ordinal)
    || text.Contains ('\r', StringComparison.Ordinal);
}
