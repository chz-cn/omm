// Copyright (c) 2026 chz-cn
// SPDX-License-Identifier: Apache-2.0

namespace Omm.Yaml;

public readonly struct LineRange (uint start, uint end) {
  public uint Start { get; } = start;

  public uint End { get; } = end;

  public bool IsEmpty => this.Start == this.End;
}

public struct LineTracker {
  private bool _at_line_start;

  public uint Position { get; private set; }

  public uint LineStart { get; private set; }

  public void Advance () => this.Position += 1;

  public void StartNewLine () => this._at_line_start = true;

  public void BeginLine () {
    if (this._at_line_start) {
      this.LineStart = this.Position;
      this._at_line_start = false;
    }
  }

  public readonly LineRange LineRange (uint end_exclusive)
    => new (this.LineStart, end_exclusive);
}
