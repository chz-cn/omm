// Copyright (c) 2026 chz-cn
// SPDX-License-Identifier: Apache-2.0

using System;
using System.Globalization;
using System.Text.RegularExpressions;

namespace Omm;

/// <summary>
/// Identifies a session. Only lowercase UUIDv4 values are valid.
/// </summary>
/// <remarks>
/// The version and variant positions are pinned because this type is only
/// ever populated from <see cref="New"/>. Accepting other versions would
/// admit values this library never produces.
/// </remarks>
public readonly partial struct SessionId : IEquatable<SessionId> {
  private const string PatternV4 =
    "^[0-9a-f]{8}-[0-9a-f]{4}-4[0-9a-f]{3}"
    + "-[89ab][0-9a-f]{3}-[0-9a-f]{12}$";

  private readonly Guid _value;

  private SessionId (Guid value) {
    this._value = value;
  }

  /// <summary>
  /// Gets the underlying value.
  /// </summary>
  /// <value>The identifier as a <see cref="Guid"/>.</value>
  public Guid Value => this._value;

  /// <summary>
  /// Creates a new identifier.
  /// </summary>
  /// <returns>A lowercase UUIDv4 identifier.</returns>
  public static SessionId New () => new (Guid.NewGuid ());

  /// <summary>
  /// Converts the text representation of an identifier.
  /// </summary>
  /// <param name="text">A lowercase UUIDv4 string.</param>
  /// <returns>The parsed identifier.</returns>
  /// <exception cref="ArgumentException">
  /// <paramref name="text"/> is not a lowercase UUIDv4 string.
  /// </exception>
  public static SessionId Parse (string? text) {
    if (!TryParse (text, out var id)) {
      throw new ArgumentException (
        string.Create (
          CultureInfo.InvariantCulture,
          $"会话 id 必须是 UUIDv4：{text}"),
        nameof (text)
      );
    }

    return id;
  }

  /// <summary>
  /// Tries to convert the text representation of an identifier.
  /// </summary>
  /// <param name="text">A candidate string.</param>
  /// <param name="id">
  /// Receives the parsed identifier, or <see langword="default"/> on failure.
  /// </param>
  /// <returns>
  /// <see langword="true"/> when <paramref name="text"/> is a lowercase
  /// UUIDv4 string; otherwise <see langword="false"/>.
  /// </returns>
  public static bool TryParse (string? text, out SessionId id) {
    id = default;

    if (text is null || !Pattern ().IsMatch (text)) {
      return false;
    }

    if (!Guid.TryParseExact (text, "D", out var value)) {
      return false;
    }

    id = new SessionId (value);
    return true;
  }

  /// <inheritdoc/>
  public bool Equals (SessionId other) => this._value.Equals (other._value);

  /// <inheritdoc/>
  public override bool Equals (object? obj)
    => obj is SessionId other && this.Equals (other);

  /// <inheritdoc/>
  public override int GetHashCode () => this._value.GetHashCode ();

  /// <summary>
  /// Returns the lowercase UUIDv4 text.
  /// </summary>
  /// <returns>A hyphenated lowercase identifier.</returns>
  public override string ToString ()
    => this._value.ToString ("D", CultureInfo.InvariantCulture);

  /// <summary>
  /// Compares two identifiers for equality.
  /// </summary>
  /// <param name="left">The left operand.</param>
  /// <param name="right">The right operand.</param>
  /// <returns><see langword="true"/> when both hold the same value.</returns>
  public static bool operator == (SessionId left, SessionId right)
    => left.Equals (right);

  /// <summary>
  /// Compares two identifiers for inequality.
  /// </summary>
  /// <param name="left">The left operand.</param>
  /// <param name="right">The right operand.</param>
  /// <returns><see langword="true"/> when the values differ.</returns>
  public static bool operator != (SessionId left, SessionId right)
    => !left.Equals (right);

  [GeneratedRegex (PatternV4, RegexOptions.CultureInvariant)]
  private static partial Regex Pattern ();
}
