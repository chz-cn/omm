// Copyright (c) 2026 chz-cn
// SPDX-License-Identifier: Apache-2.0

using System;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Threading;

namespace Omm.Slices;

public static class Timestamp {
  public const uint TTL = 200;

  public const int Size = 20;

  private static long _ticks;
  private static long _stamp;

  private static ReadOnlySpan<byte> _two_digit
    => "00010203040506070809"u8
    + "10111213141516171819"u8
    + "20212223242526272829"u8
    + "30313233343536373839"u8
    + "40414243444546474849"u8
    + "50515253545556575859"u8
    + "60616263646566676869"u8
    + "70717273747576777879"u8
    + "80818283848586878889"u8
    + "90919293949596979899"u8;

  public static DateTime Now () {
    long tick = Environment.TickCount64;
    long stamp = Volatile.Read (ref _stamp);
    long ticks;

    if (tick - stamp < TTL) {
      ticks = Volatile.Read (ref _ticks);
    }
    else {
      ticks = DateTime.UtcNow.Ticks;
      Volatile.Write (ref _ticks, ticks);
      Volatile.Write (ref _stamp, tick);
    }

    return new (ticks - (ticks % TimeSpan.TicksPerSecond), DateTimeKind.Utc);
  }

  public static void Format (DateTime time, scoped ref byte start) {
    ref byte lut = ref Unsafe.AsRef (in _two_digit.GetPinnableReference ());

    var (century, year) = Math.DivRem (time.Year, 100);

    century *= 2;
    start = Unsafe.Add (ref lut, century);
    Unsafe.Add (ref start, 1) = Unsafe.Add (ref lut, century + 1);

    year *= 2;
    Unsafe.Add (ref start, 2) = Unsafe.Add (ref lut, year);
    Unsafe.Add (ref start, 3) = Unsafe.Add (ref lut, year + 1);
    Unsafe.Add (ref start, 4) = (byte)'-';

    int month = time.Month * 2;
    Unsafe.Add (ref start, 5) = Unsafe.Add (ref lut, month);
    Unsafe.Add (ref start, 6) = Unsafe.Add (ref lut, month + 1);
    Unsafe.Add (ref start, 7) = (byte)'-';

    int day = time.Day * 2;
    Unsafe.Add (ref start, 8) = Unsafe.Add (ref lut, day);
    Unsafe.Add (ref start, 9) = Unsafe.Add (ref lut, day + 1);
    Unsafe.Add (ref start, 10) = (byte)'T';

    int hour = time.Hour * 2;
    Unsafe.Add (ref start, 11) = Unsafe.Add (ref lut, hour);
    Unsafe.Add (ref start, 12) = Unsafe.Add (ref lut, hour + 1);
    Unsafe.Add (ref start, 13) = (byte)':';

    int minute = time.Minute * 2;
    Unsafe.Add (ref start, 14) = Unsafe.Add (ref lut, minute);
    Unsafe.Add (ref start, 15) = Unsafe.Add (ref lut, minute + 1);
    Unsafe.Add (ref start, 16) = (byte)':';

    int second = time.Second * 2;
    Unsafe.Add (ref start, 17) = Unsafe.Add (ref lut, second);
    Unsafe.Add (ref start, 18) = Unsafe.Add (ref lut, second + 1);
    Unsafe.Add (ref start, 19) = (byte)'Z';
  }

  public static int TryFormatTo (DateTime value, Span<byte> destination) {
    if (value.Ticks is 0 || destination.Length < Size) {
      return 0;
    }

    Format (value, ref MemoryMarshal.GetReference (destination));
    return Size;
  }

  public static DateTime TryParse (ReadOnlySpan<byte> text) {
    if (!IsValid (text)) {
      return default;
    }

    int year = ParseYear (text);
    int month = ParseTwoDigits (text, 5);
    int day = ParseTwoDigits (text, 8);
    int hour = ParseTwoDigits (text, 11);
    int minute = ParseTwoDigits (text, 14);
    int second = ParseTwoDigits (text, 17);

    if (year is 0 || day > DateTime.DaysInMonth (year, month)) {
      return default;
    }

    bool is_default_timestamp = year is 1
      && month is 1
      && day is 1
      && hour is 0
      && minute is 0
      && second is 0;

    return is_default_timestamp switch {
      true => default,
      false => new DateTime (
        year,
        month,
        day,
        hour,
        minute,
        second,
        DateTimeKind.Utc
      ),
    };
  }

  private static bool IsValid (ReadOnlySpan<byte> text)
    => text.Length is Size
      && HasSeparators (text)
      && IsAllDigits (text[..4])
      && IsBetween (text[5..7], 1, 12)
      && IsBetween (text[8..10], 1, 31)
      && IsBetween (text[11..13], 0, 23)
      && IsBetween (text[14..16], 0, 59)
      && IsBetween (text[17..19], 0, 59);

  private static bool HasSeparators (ReadOnlySpan<byte> text)
    => text[4] is (byte)'-'
      && text[7] is (byte)'-'
      && text[10] is (byte)'T'
      && text[13] is (byte)':'
      && text[16] is (byte)':'
      && text[19] is (byte)'Z';

  private static bool IsBetween (ReadOnlySpan<byte> text, int min, int max) {
    if (!IsAllDigits (text)) {
      return false;
    }

    int value = ParseTwoDigits (text, 0);

    return value >= min && value <= max;
  }

  private static bool IsAllDigits (ReadOnlySpan<byte> text) {
    for (int index = 0; index < text.Length; index += 1) {
      if (!IsDigit (text[index])) {
        return false;
      }
    }

    return true;
  }

  private static bool IsDigit (byte value)
    => value is >= (byte)'0' and <= (byte)'9';

  private static int ParseYear (ReadOnlySpan<byte> text)
    => ((text[0] - (byte)'0') * 1000)
      + ((text[1] - (byte)'0') * 100)
      + ((text[2] - (byte)'0') * 10)
      + (text[3] - (byte)'0');

  private static int ParseTwoDigits (ReadOnlySpan<byte> text, int offset)
    => ((text[offset] - (byte)'0') * 10) + (text[offset + 1] - (byte)'0');
}
