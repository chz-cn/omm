// Copyright (c) 2026 chz-cn
// SPDX-License-Identifier: Apache-2.0

using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;

using Omm.Sections;

namespace Omm;

/// <summary>
/// The bodies of a session's sections, in file order.
/// </summary>
/// <remarks>
/// This is a mutable value type. Pass it by <see langword="ref"/> when
/// mutating, otherwise the caller works on a copy.
/// <para>
/// Names are compared ordinally, so <c>Notes</c> and <c>notes</c> are two
/// sections. A name that differs only in case would produce two headings
/// that read like one, so the caller is expected to keep one spelling.
/// </para>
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
public struct Section {
  private const int InitialCapacity = 8;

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
  public readonly bool IsEmpty => this.Count is 0;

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
  /// Adds a section, or replaces the one with an identical name.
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
    if (!IsNameValid (name)) {
      return OmmError.SectionNameInvalid;
    }

    if (content is null) {
      return OmmError.ContentNull;
    }

    this._names ??= new List<string> (InitialCapacity);
    this._entries ??= new Dictionary<string, string> (
      InitialCapacity,
      StringComparer.Ordinal
    );

    if (this._entries.TryAdd (name, content)) {
      this._names.Add (name);
      return OmmError.None;
    }

    this._entries[name] = content;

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
    if (!IsNameValid (name)) {
      return OmmError.SectionNameInvalid;
    }

    if (this._entries?.Remove (name) is not true) {
      return OmmError.None;
    }

    _ = this._names?.RemoveAll (
      (existing) => existing.AsSpan ().SequenceEqual (name.AsSpan ())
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
    => key is not null && this._entries?.ContainsKey (key) is true;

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
    [MaybeNullWhen (false)] out string value
  ) {
    if (key is null || this._entries is null) {
      value = null;
      return false;
    }

    return this._entries.TryGetValue (key, out value);
  }

  /// <summary>
  /// Determines whether a candidate can be written as a heading name.
  /// </summary>
  /// <param name="name">The candidate name.</param>
  /// <returns>
  /// <see langword="true"/> when the name is non-blank and holds no line
  /// break; <see langword="false"/> when it is
  /// <see langword="null"/>.
  /// </returns>
  public static bool IsNameValid ([NotNullWhen (true)] string? name)
    => !string.IsNullOrWhiteSpace (name) && !HasLineBreak (name);

  /// <summary>
  /// Determines whether text holds a line break.
  /// </summary>
  /// <param name="text">The candidate text.</param>
  /// <returns>
  /// <see langword="true"/> when the text holds a newline or carriage
  /// return; <see langword="false"/> when it is <see langword="null"/>.
  /// </returns>
  public static bool HasLineBreak (string? text)
    => text is not null
    && (text.Contains ('\n', StringComparison.Ordinal)
      || text.Contains ('\r', StringComparison.Ordinal));
}
