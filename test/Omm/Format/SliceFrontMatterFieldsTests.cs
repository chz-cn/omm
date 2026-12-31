// Copyright (c) 2026 chz-cn
// SPDX-License-Identifier: Apache-2.0

using System;
using System.Text;

using Omm.Format;
using Omm.Slices;

using Xunit;

namespace Test.Format;

public sealed class SliceFrontMatterFieldsTests {
  private static readonly DateTime _valid_created = new (
    2026,
    12,
    7,
    5,
    43,
    14,
    DateTimeKind.Utc
  );
  private static readonly DateTime _valid_archived = new (
    2026,
    12,
    8,
    5,
    43,
    14,
    DateTimeKind.Utc
  );

  [Fact]
  public void Validate_ReturnsStyleForEachSliceShape () {
    var (default_style, default_error) = Fields (append: default).Validate ();

    Assert.Equal (SliceStyle.Default, default_style);
    Assert.Equal (ReadSliceError.None, default_error);

    SliceAppend[] appends = [
      SliceAppend.None,
      SliceAppend.Divider,
      SliceAppend.Timestamp,
    ];

    foreach (var append in appends) {
      var (style, error) = Fields (append: append).Validate ();

      Assert.Equal (SliceStyle.Append, style);
      Assert.Equal (ReadSliceError.None, error);
    }

    var archived_fields = Fields (archived: _valid_archived);
    var (archived_style, archived_error) = archived_fields.Validate ();

    Assert.Equal (SliceStyle.Archived, archived_style);
    Assert.Equal (ReadSliceError.None, archived_error);
  }

  [Fact]
  public void Validate_RejectsMissingIdentityAsFrontMatterMissing () {
    SliceFrontMatterFields fields = new () {
      Identity = "",
      Created = _valid_created,
    };
    var (style, error) = fields.Validate ();

    Assert.Equal (default, style);
    Assert.Equal (ReadSliceError.FrontMatterMissing, error);
  }

  [Fact]
  public void Validate_RejectsArchivedWithAnyAppendField () {
    SliceAppend[] appends = [
      SliceAppend.None,
      SliceAppend.Divider,
      SliceAppend.Timestamp,
      (SliceAppend)99,
    ];

    foreach (var append in appends) {
      var fields = Fields (append: append, archived: _valid_archived);
      var (style, error) = fields.Validate ();

      Assert.Equal (default, style);
      Assert.Equal (ReadSliceError.ArchivedAppendPresent, error);
    }
  }

  [Fact]
  public void Validate_RejectsUnknownAppendValue () {
    var (style, error) = Fields (append: (SliceAppend)99).Validate ();

    Assert.Equal (default, style);
    Assert.Equal (ReadSliceError.AppendInvalid, error);
  }

  [Fact]
  public void Validate_RejectsInvalidIdentityNames () {
    string[] invalid_names = [
      "ALICE",
      "bad_name",
      "bad..name",
      "bad name",
      ".",
      "..",
      new string ('a', 65),
    ];

    foreach (string name in invalid_names) {
      SliceFrontMatterFields fields = new () {
        Identity = name,
        Created = _valid_created,
      };
      var (style, error) = fields.Validate ();

      Assert.Equal (default, style);
      Assert.Equal (ReadSliceError.IdentityInvalid, error);
    }
  }

  [Fact]
  public void Validate_AcceptsBoundaryIdentityNames () {
    string[] valid_names = [
      "a",
      "-",
      "a-b",
      "a.b",
      "a1",
      "0123456789",
      "deepseek-v4.1-flash-1214",
      new string ('a', 64),
    ];

    foreach (string name in valid_names) {
      SliceFrontMatterFields fields = new () {
        Identity = name,
        Created = _valid_created,
      };
      var (style, error) = fields.Validate ();

      Assert.Equal (SliceStyle.Default, style);
      Assert.Equal (ReadSliceError.None, error);
    }
  }

  [Fact]
  public void IsValidIdentity_AgreesForStringAndUtf8Overloads () {
    string[] valid_names = [
      "alice",
      "a-b",
      "a.b",
      "-",
      "a1",
      "deepseek-v4.1-flash-1214",
      new string ('a', 64),
    ];
    string[] invalid_names = [
      "",
      ".",
      "..",
      "bad..name",
      "ALICE",
      "bad_name",
      new string ('a', 65),
    ];

    foreach (string name in valid_names) {
      Assert.True (SliceFrontMatterFields.IsValidIdentity (name));
      Assert.True (
        SliceFrontMatterFields.IsValidIdentity (Encoding.UTF8.GetBytes (name))
      );
    }

    foreach (string name in invalid_names) {
      Assert.False (SliceFrontMatterFields.IsValidIdentity (name));
      Assert.False (
        SliceFrontMatterFields.IsValidIdentity (Encoding.UTF8.GetBytes (name))
      );
    }

    Assert.False (SliceFrontMatterFields.IsValidIdentity (""u8));
  }

  private static SliceFrontMatterFields Fields (
    string identity = "alice",
    SliceAppend append = default,
    DateTime archived = default
  ) => new () {
    Identity = identity,
    Created = _valid_created,
    Append = append,
    Archived = archived,
  };
}
