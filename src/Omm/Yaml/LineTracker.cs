// Copyright (c) 2026 chz-cn
// SPDX-License-Identifier: Apache-2.0

namespace Omm.Yaml;

/// <summary>Represents a half-open byte range.</summary>
/// <param name="start">The inclusive start offset.</param>
/// <param name="end">The exclusive end offset.</param>
public readonly struct LineRange (uint start, uint end) {
  /// <summary>Gets the inclusive start offset.</summary>
  public uint Start { get; } = start;

  /// <summary>Gets the exclusive end offset.</summary>
  public uint End { get; } = end;

  /// <summary>Gets a value indicating whether the range is empty.</summary>
  public bool IsEmpty => this.Start == this.End;
}

/// <summary>Tracks byte position and line start while reading.</summary>
public struct LineTracker {
  private bool _at_line_start;

  /// <summary>Gets the current byte position.</summary>
  public uint Position { get; private set; }

  /// <summary>Gets the byte position where the current line begins.</summary>
  public uint LineStart { get; private set; }

  /// <summary>Advances the position by one byte.</summary>
  public void Advance () => this.Position += 1;

  /// <summary>Requests that the next consumed byte begin a new line.</summary>
  public void StartNewLine () => this._at_line_start = true;

  /// <summary>Sets the line start when a new line is pending.</summary>
  public void BeginLine () {
    if (this._at_line_start) {
      this.LineStart = this.Position;
      this._at_line_start = false;
    }
  }

  /// <summary>Creates a range from line start to the given end.</summary>
  /// <param name="end_exclusive">Exclusive end offset of the range.</param>
  /// <returns>The range from LineStart to end_exclusive.</returns>
  public readonly LineRange LineRange (uint end_exclusive)
    => new (this.LineStart, end_exclusive);
}
