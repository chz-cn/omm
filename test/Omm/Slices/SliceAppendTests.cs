// Copyright (c) 2026 chz-cn
// SPDX-License-Identifier: Apache-2.0

using System;
using System.Text;

using Omm.Slices;

using Xunit;

namespace Test.Slices;

public sealed class SliceAppendTests {
  private static readonly DateTime _valid_timestamp = new (
    2026,
    12,
    7,
    5,
    43,
    14,
    DateTimeKind.Utc
  );

  [Fact]
  public void IsDefined_AcceptsOnlyKnownValues () {
    Assert.True (SliceAppendText.IsDefined (SliceAppend.None));
    Assert.True (SliceAppendText.IsDefined (SliceAppend.Divider));
    Assert.True (SliceAppendText.IsDefined (SliceAppend.Timestamp));
    Assert.False (SliceAppendText.IsDefined (default));
    Assert.False (SliceAppendText.IsDefined ((SliceAppend)99));
  }

  [Fact]
  public void TryParse_AcceptsExactCaseSensitiveValues () {
    Assert.Equal (SliceAppend.None, SliceAppendText.TryParse ("None"u8));
    Assert.Equal (SliceAppend.Divider, SliceAppendText.TryParse ("divider"u8));
    Assert.Equal (
      SliceAppend.Timestamp,
      SliceAppendText.TryParse ("timestamp"u8)
    );
    Assert.Equal (default, SliceAppendText.TryParse ("none"u8));
    Assert.Equal (default, SliceAppendText.TryParse ("NONE"u8));
    Assert.Equal (default, SliceAppendText.TryParse ("DIVIDER"u8));
    Assert.Equal (default, SliceAppendText.TryParse ("None "u8));
    Assert.Equal (default, SliceAppendText.TryParse (""u8));
  }

  [Fact]
  public void TryFormatTo_WritesKnownValuesAndRejectsUnknownOrShortBuffer () {
    Span<byte> buffer = stackalloc byte[SliceAppendText.MaxLength];

    Assert.Equal (4, SliceAppendText.TryFormatTo (SliceAppend.None, buffer));
    Assert.Equal ("None"u8, buffer[..4]);
    Assert.Equal (
      7,
      SliceAppendText.TryFormatTo (SliceAppend.Divider, buffer)
    );
    Assert.Equal ("divider"u8, buffer[..7]);
    Assert.Equal (
      9,
      SliceAppendText.TryFormatTo (SliceAppend.Timestamp, buffer)
    );
    Assert.Equal ("timestamp"u8, buffer[..9]);
    Assert.Equal (0, SliceAppendText.TryFormatTo (default, buffer));
    Assert.Equal (0, SliceAppendText.TryFormatTo ((SliceAppend)99, buffer));
    Assert.Equal (
      0,
      SliceAppendText.TryFormatTo (SliceAppend.Timestamp, buffer[..8])
    );
  }

  [Fact]
  public void TryFormatSuffix_FormatsKnownModesAndValidatesBuffers () {
    Span<byte> buffer = stackalloc byte[SliceAppendText.MaxSuffixLength];

    Assert.Equal (
      0,
      SliceAppendText.TryFormatSuffix (SliceAppend.None, default, buffer)
    );
    Assert.Equal (
      5,
      SliceAppendText.TryFormatSuffix (SliceAppend.Divider, default, buffer)
    );
    Assert.Equal ("\n\n---"u8, buffer[..5]);
    Assert.Equal (
      0,
      SliceAppendText.TryFormatSuffix (
        SliceAppend.Divider,
        default,
        buffer[..4]
      )
    );

    int length = SliceAppendText.TryFormatSuffix (
      SliceAppend.Timestamp,
      _valid_timestamp,
      buffer
    );
    const string expected = "\n\n> 2026-12-07T05:43:14Z\n\n---";

    Assert.Equal (expected.Length, length);
    Assert.Equal (expected, Encoding.UTF8.GetString (buffer[..length]));
    Assert.Equal (
      0,
      SliceAppendText.TryFormatSuffix (
        SliceAppend.Timestamp,
        _valid_timestamp,
        buffer[..(SliceAppendText.MaxSuffixLength - 1)]
      )
    );
    Assert.Equal (
      0,
      SliceAppendText.TryFormatSuffix (
        SliceAppend.Timestamp,
        default,
        buffer
      )
    );
    Assert.Equal (
      0,
      SliceAppendText.TryFormatSuffix (
        (SliceAppend)99,
        _valid_timestamp,
        buffer
      )
    );
  }
}
