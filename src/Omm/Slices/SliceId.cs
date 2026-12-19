// Copyright (c) 2026 chz-cn
// SPDX-License-Identifier: Apache-2.0

using System;
using System.Buffers.Binary;
using System.IO;
using System.Security.Cryptography;

namespace Omm.Slices;

public readonly struct SliceId : IEquatable<SliceId> {
  private const byte Hyphen = (byte)'-';

  private readonly ulong _high;
  private readonly ulong _low;

  public SliceId (ulong high, ulong low) {
    this._high = high;
    this._low = low;
  }

  public bool IsValid {
    get {
      Span<byte> bytes = stackalloc byte[16];
      this.WriteBytes (bytes);

      return (bytes[6] & 0xF0) == 0x40
        && (bytes[8] & 0xC0) == 0x80;
    }
  }

  public Guid Value {
    get {
      Span<byte> bytes = stackalloc byte[16];
      Span<byte> guidBytes = stackalloc byte[16];

      this.WriteBytes (bytes);
      guidBytes[0] = bytes[3];
      guidBytes[1] = bytes[2];
      guidBytes[2] = bytes[1];
      guidBytes[3] = bytes[0];
      guidBytes[4] = bytes[5];
      guidBytes[5] = bytes[4];
      guidBytes[6] = bytes[7];
      guidBytes[7] = bytes[6];
      bytes[8..].CopyTo (guidBytes[8..]);

      return new Guid (guidBytes);
    }
  }

  public static SliceId New () {
    Span<byte> bytes = stackalloc byte[16];

    RandomNumberGenerator.Fill (bytes);
    bytes[6] = (byte)((bytes[6] & 0x0F) | 0x40);
    bytes[8] = (byte)((bytes[8] & 0x3F) | 0x80);

    return FromBytes (bytes);
  }

  public static bool TryParse (ReadOnlySpan<byte> text, out SliceId id) {
    id = default;

    if (text.Length is not 36) {
      return false;
    }

    Span<byte> bytes = stackalloc byte[16];
    int position = 0;

    for (int index = 0; index < bytes.Length; index++) {
      if (index is 4 or 6 or 8 or 10) {
        if (text[position] != Hyphen) {
          return false;
        }

        position++;
      }

      int high = HexValue (text[position]);
      int low = HexValue (text[position + 1]);

      if (high < 0 || low < 0) {
        return false;
      }

      bytes[index] = (byte)((high << 4) | low);
      position += 2;
    }

    if ((bytes[6] & 0xF0) != 0x40 || (bytes[8] & 0xC0) != 0x80) {
      return false;
    }

    id = FromBytes (bytes);
    return true;
  }

  public static bool TryParse (string? text, out SliceId id) {
    id = default;

    if (text is null || text.Length is not 36) {
      return false;
    }

    Span<byte> bytes = stackalloc byte[36];

    for (int index = 0; index < bytes.Length; index++) {
      char value = text[index];

      if (value > 0x7F) {
        return false;
      }

      bytes[index] = (byte)value;
    }

    return TryParse (bytes, out id);
  }

  public static bool TryFromPath (string? path, out SliceId id) {
    id = default;

    if (string.IsNullOrWhiteSpace (path)) {
      return false;
    }

    try {
      string? directory = Path.GetDirectoryName (path);
      string fileName = Path.GetFileName (path);

      if (directory is null
        || !fileName.EndsWith (".md", StringComparison.OrdinalIgnoreCase)) {
        return false;
      }

      string? bucket = Path.GetFileName (directory);
      string? parent = Path.GetFileName (
        Path.GetDirectoryName (directory)
      );

      if (bucket is null || bucket.Length is not 2) {
        return false;
      }

      if (!string.Equals (
        parent, "src", StringComparison.OrdinalIgnoreCase
      )) {
        return false;
      }

      string candidate = bucket + fileName[..^3];

      return TryParse (candidate, out id);
    }
    catch (ArgumentException) {
      return false;
    }
    catch (NotSupportedException) {
      return false;
    }
    catch (PathTooLongException) {
      return false;
    }
    catch (IOException) {
      return false;
    }
  }

  public bool Equals (SliceId other)
    => this._high == other._high && this._low == other._low;

  public override bool Equals (object? obj)
    => obj is SliceId other && this.Equals (other);

  public override int GetHashCode () => HashCode.Combine (this._high, this._low);

  public override string ToString () => this.Format ();

  public string Format () {
    Span<char> chars = stackalloc char[36];
    this.WriteCanonical (chars);

    return new string (chars);
  }

  public void WriteCanonical (Span<char> destination) {
    Span<byte> bytes = stackalloc byte[16];
    this.WriteBytes (bytes);

    int position = 0;

    for (int index = 0; index < bytes.Length; index++) {
      if (index is 4 or 6 or 8 or 10) {
        destination[position++] = '-';
      }

      destination[position++] = HexChar (bytes[index] >> 4);
      destination[position++] = HexChar (bytes[index] & 0x0F);
    }
  }

  private static SliceId FromBytes (ReadOnlySpan<byte> bytes) {
    ulong high = BinaryPrimitives.ReadUInt64BigEndian (bytes[..8]);
    ulong low = BinaryPrimitives.ReadUInt64BigEndian (bytes[8..]);

    return new SliceId (high, low);
  }

  private static int HexValue (byte value) {
    if (value is >= (byte)'0' and <= (byte)'9') {
      return value - '0';
    }

    if (value is >= (byte)'a' and <= (byte)'f') {
      return (value - 'a') + 10;
    }

    return -1;
  }

  private static char HexChar (int value)
    => (char)(value < 10 ? '0' + value : ('a' + value) - 10);

  private void WriteBytes (Span<byte> destination) {
    BinaryPrimitives.WriteUInt64BigEndian (destination[..8], this._high);
    BinaryPrimitives.WriteUInt64BigEndian (destination[8..], this._low);
  }
}
