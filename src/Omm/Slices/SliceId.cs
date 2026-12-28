// Copyright (c) 2026 chz-cn
// SPDX-License-Identifier: Apache-2.0

using System;
using System.Buffers.Binary;
using System.Diagnostics;
using System.IO;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;
using System.Security.Cryptography;

namespace Omm.Slices;

public readonly struct SliceId (ulong high, ulong low) : IEquatable<SliceId> {
  private const byte Hyphen = (byte)'-';

  private readonly ulong _high = high;
  private readonly ulong _low = low;

  public bool IsValid
    => ((byte)(this._high >> 8) & 0xF0) is 0x40
    && ((byte)(this._low >> 56) & 0xC0) is 0x80;

  public static SliceId New () {
    Span<byte> bytes = stackalloc byte[16];

    RandomNumberGenerator.Fill (bytes);
    bytes[6] = (byte)((bytes[6] & 0x0F) | 0x40);
    bytes[8] = (byte)((bytes[8] & 0x3F) | 0x80);

    return FromBytes (bytes);
  }

  public static SliceId TryParse (ReadOnlySpan<byte> text) {
    if (text.Length is not 36) {
      return default;
    }

    bool invalid_hyphens = text[8] is not Hyphen
      || text[13] is not Hyphen
      || text[18] is not Hyphen
      || text[23] is not Hyphen;

    if (invalid_hyphens) {
      return default;
    }

    Span<byte> tmp = stackalloc byte[32];
    text[..8].CopyTo (tmp);
    text.Slice (9, 4).CopyTo (tmp.Slice (8, 4));
    text.Slice (14, 4).CopyTo (tmp.Slice (12, 4));
    text.Slice (19, 4).CopyTo (tmp.Slice (16, 4));
    text[24..].CopyTo (tmp[20..]);

    var c = Vector256.LoadUnsafe (in tmp[0]);

    var is_digit = Vector256.BitwiseAnd (
      Vector256.GreaterThanOrEqual (c, Vector256.Create ((byte)'0')),
      Vector256.LessThanOrEqual (c, Vector256.Create ((byte)'9'))
    );

    var is_lower = Vector256.BitwiseAnd (
      Vector256.GreaterThanOrEqual (c, Vector256.Create ((byte)'a')),
      Vector256.LessThanOrEqual (c, Vector256.Create ((byte)'f'))
    );

    if (Vector256.EqualsAny (is_digit | is_lower, Vector256<byte>.Zero)) {
      return default;
    }

    var mask = c >>> 6;
    var nib_sum = Vector256.Add (
      (mask << 3) + mask,
      c & Vector256.Create ((byte)0x0F)
    );
    var nib = nib_sum.AsUInt16 ();

    var lo = nib & Vector256.Create ((ushort)0x00FF);
    var hi = nib >>> 8;
    if (!BitConverter.IsLittleEndian) {
      (lo, hi) = (hi, lo);
    }

    var narrowed = Vector256.Narrow ((lo << 4) | hi, Vector256<ushort>.Zero);

    narrowed.GetLower ().StoreUnsafe (ref tmp[0]);

    var id = FromBytes (tmp);

    return id.IsValid switch {
      true => id,
      false => default,
    };
  }

  public static SliceId TryFromPath (ReadOnlySpan<char> path) {
    if (path.IsEmpty) {
      return default;
    }

    var file_name = Path.GetFileName (path);
    bool invalid_file_name = file_name.Length is not 37
      || !IsHexDigit (file_name[0])
      || !IsHexDigit (file_name[1])
      || file_name[34] is not '.'
      || file_name[35] is not 'm'
      || file_name[36] is not 'd';

    if (invalid_file_name) {
      return default;
    }

    var directory = Path.GetDirectoryName (path);
    var bucket = Path.GetFileName (directory);
    bool invalid_bucket = bucket.Length is not 2
      || !IsHexDigit (bucket[0])
      || !IsHexDigit (bucket[1]);

    if (invalid_bucket) {
      return default;
    }

    var parent = Path.GetFileName (Path.GetDirectoryName (directory));

    if (parent is not "src") {
      return default;
    }

    Span<byte> id = stackalloc byte[36];
    id[0] = (byte)bucket[0];
    id[1] = (byte)bucket[1];
    id[2] = (byte)file_name[0];
    id[3] = (byte)file_name[1];

    var codes = MemoryMarshal.Cast<char, ushort> (file_name);
    var lo = Vector256.LoadUnsafe (in codes[2]).AsUInt16 ();
    var hi = Vector256.LoadUnsafe (in codes[2], 16).AsUInt16 ();

    var non_ascii = (lo | hi) & Vector256.Create ((ushort)0xFF80);
    if (non_ascii != Vector256<ushort>.Zero) {
      return default;
    }

    Vector256.Narrow (lo, hi).StoreUnsafe (ref id[4]);

    return TryParse (id);

    static bool IsHexDigit (char value)
      => value is (>= '0' and <= '9') or (>= 'a' and <= 'f');
  }

  public bool TryFormat (Span<char> destination) {
    if (destination.Length < 36) {
      return false;
    }

    var dst = MemoryMarshal.Cast<char, ushort> (destination);
    dst[8] = Hyphen;
    dst[13] = Hyphen;
    dst[18] = Hyphen;
    dst[23] = Hyphen;

    Span<byte> bytes = stackalloc byte[16];
    BinaryPrimitives.WriteUInt64BigEndian (bytes[..8], this._high);
    BinaryPrimitives.WriteUInt64BigEndian (bytes[8..], this._low);

    var uuid = Vector128.LoadUnsafe (ref bytes[0]);
    var nibbles = Vector256.Create (
      uuid >>> 4,
      uuid & Vector128.Create ((byte)0x0F)
    );

    var ascii = nibbles + Vector256.Create ((byte)'0')
      + Vector256.BitwiseAnd (
        Vector256.GreaterThan (nibbles, Vector256.Create ((byte)9)),
        Vector256.Create ((byte)39)
      );

    var (hi, lo) = Vector256.Widen (ascii);
    if (!BitConverter.IsLittleEndian) {
      (lo, hi) = (hi, lo);
    }

    var packed = (hi | (lo << 8)).AsByte ();

    var (head, tail) = Vector256.Widen (packed);

    head.GetLower ().StoreUnsafe (ref dst[0]);
    head.GetUpper ().GetLower ().StoreUnsafe (ref dst[9]);
    head.GetUpper ().GetUpper ().StoreUnsafe (ref dst[14]);
    tail.GetLower ().GetLower ().StoreUnsafe (ref dst[19]);
    tail.GetLower ().GetUpper ().StoreUnsafe (ref dst[24]);
    tail.GetUpper ().StoreUnsafe (ref dst[28]);

    return true;
  }

  [MethodImpl (MethodImplOptions.AggressiveInlining)]
  private static SliceId FromBytes (ReadOnlySpan<byte> bytes) {
    ulong high = BinaryPrimitives.ReadUInt64BigEndian (bytes[..8]);
    ulong low = BinaryPrimitives.ReadUInt64BigEndian (bytes[8..]);

    return new (high, low);
  }

  public bool Equals (SliceId other)
    => this._high == other._high && this._low == other._low;

  public override bool Equals (object? obj)
    => obj is SliceId other && this.Equals (other);

  public override int GetHashCode ()
    => HashCode.Combine (this._high, this._low);

  public override string ToString () {
    Span<char> chars = stackalloc char[36];
    bool formatted = this.TryFormat (chars);

    Debug.Assert (formatted);
    return new (chars);
  }
}
