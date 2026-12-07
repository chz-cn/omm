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
/// <see langword="default"/> is a valid empty collection.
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
  /// <value>The section body.</value>
  /// <exception cref="ArgumentNullException">
  /// <paramref name="key"/> is <see langword="null"/>.
  /// </exception>
  /// <exception cref="KeyNotFoundException">
  /// No section is named <paramref name="key"/>.
  /// </exception>
  public readonly string this[string key] {
    get {
      ArgumentNullException.ThrowIfNull (key);

      if (this._entries is null) {
        throw new KeyNotFoundException (key);
      }

      return this._entries[key];
    }
  }

  /// <summary>
  /// Adds a section, or replaces one with a matching name.
  /// </summary>
  /// <param name="name">The section name.</param>
  /// <param name="content">The section body.</param>
  public void Set (string name, string content) {
    ArgumentNullException.ThrowIfNull (name);
    ArgumentNullException.ThrowIfNull (content);

    this._names ??= [];
    this._entries ??= new Dictionary<string, string> (
      StringComparer.OrdinalIgnoreCase);

    if (this._entries.TryAdd (name, content)) {
      this._names.Add (name);
      return;
    }

    this._entries[name] = content;

    int index = this._names.FindIndex (
      (existing) => string.Equals (
        existing, name, StringComparison.OrdinalIgnoreCase)
    );

    if (index >= 0) {
      this._names[index] = name;
    }
  }

  /// <summary>
  /// Removes a section when present.
  /// </summary>
  /// <param name="name">The section name.</param>
  public readonly void Remove (string name) {
    ArgumentNullException.ThrowIfNull (name);

    if (this._entries?.Remove (name) != true) {
      return;
    }

    _ = this._names?.RemoveAll (
      (existing) => string.Equals (
        existing, name, StringComparison.OrdinalIgnoreCase)
    );
  }

  /// <summary>
  /// Determines whether a section is present.
  /// </summary>
  /// <param name="key">The section name.</param>
  /// <returns>
  /// <see langword="true"/> when a section is named
  /// <paramref name="key"/>; otherwise <see langword="false"/>.
  /// </returns>
  public readonly bool ContainsKey (string key)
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
    string key,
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
}
