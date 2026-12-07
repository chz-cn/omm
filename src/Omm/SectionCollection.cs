// Copyright (c) 2026 chz-cn
// SPDX-License-Identifier: Apache-2.0

using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;

namespace Omm;

/// <summary>
/// An ordered collection of named sections, keyed case-insensitively.
/// </summary>
/// <remarks>
/// Order is preserved because it is the order the sections appear in the
/// backing Markdown file. Lookups ignore case to match the reference
/// implementation, while the stored name keeps the spelling it was given.
/// </remarks>
public sealed class SectionCollection : IReadOnlyDictionary<string, string> {
  private readonly List<string> _names = [];
  private readonly Dictionary<string, string> _entries =
    new (StringComparer.OrdinalIgnoreCase);

  /// <summary>
  /// Initializes a new instance of the <see cref="SectionCollection"/> class.
  /// </summary>
  public SectionCollection () { }

  /// <summary>
  /// Gets the section names in file order.
  /// </summary>
  /// <value>A read-only view of the stored names.</value>
  public IEnumerable<string> Keys => this._names;

  /// <summary>
  /// Gets the section bodies in file order.
  /// </summary>
  /// <value>A sequence of section bodies.</value>
  public IEnumerable<string> Values {
    get {
      foreach (string name in this._names) {
        yield return this._entries[name];
      }
    }
  }

  /// <summary>
  /// Gets the number of sections.
  /// </summary>
  /// <value>A non-negative count.</value>
  public int Count => this._names.Count;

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
  public string this[string key] => this._entries[key];

  /// <summary>
  /// Adds a section, or replaces one with a matching name.
  /// </summary>
  /// <param name="name">The section name.</param>
  /// <param name="content">The section body.</param>
  internal void Set (string name, string content) {
    if (!this._entries.TryAdd (name, content)) {
      this._entries[name] = content;
      int index = this._names.FindIndex (
        (existing) => string.Equals (
          existing, name, StringComparison.OrdinalIgnoreCase));

      if (index >= 0) {
        this._names[index] = name;
      }

      return;
    }

    this._names.Add (name);
  }

  /// <summary>
  /// Removes a section when present.
  /// </summary>
  /// <param name="name">The section name.</param>
  internal void Remove (string name) {
    if (!this._entries.Remove (name)) {
      return;
    }

    _ = this._names.RemoveAll (
      (existing) => string.Equals (
        existing, name, StringComparison.OrdinalIgnoreCase));
  }

  /// <inheritdoc/>
  public bool ContainsKey (string key) => this._entries.ContainsKey (key);

  /// <inheritdoc/>
  public bool TryGetValue (
    string key,
    [MaybeNullWhen (false)] out string value)
    => this._entries.TryGetValue (key, out value);

  /// <inheritdoc/>
  public IEnumerator<KeyValuePair<string, string>> GetEnumerator () {
    foreach (string name in this._names) {
      yield return new KeyValuePair<string, string> (
        name, this._entries[name]);
    }
  }

  /// <inheritdoc/>
  IEnumerator IEnumerable.GetEnumerator () => this.GetEnumerator ();
}
