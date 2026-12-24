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

  private static ReadOnlySpan<byte> TwoDigit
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

    return new (
      ticks - (ticks % TimeSpan.TicksPerSecond),
      DateTimeKind.Utc
    );
  }

  public static void Format (DateTime time, scoped ref byte start) {
    ref byte LUT = ref Unsafe.AsRef (in TwoDigit.GetPinnableReference ());

    var (century, year) = Math.DivRem (time.Year, 100);

    century *= 2;
    start = Unsafe.Add (ref LUT, century);
    Unsafe.Add (ref start, 1) = Unsafe.Add (ref LUT, century + 1);

    year *= 2;
    Unsafe.Add (ref start, 2) = Unsafe.Add (ref LUT, year);
    Unsafe.Add (ref start, 3) = Unsafe.Add (ref LUT, year + 1);
    Unsafe.Add (ref start, 4) = (byte)'-';

    int month = time.Month * 2;
    Unsafe.Add (ref start, 5) = Unsafe.Add (ref LUT, month);
    Unsafe.Add (ref start, 6) = Unsafe.Add (ref LUT, month + 1);
    Unsafe.Add (ref start, 7) = (byte)'-';

    int day = time.Day * 2;
    Unsafe.Add (ref start, 8) = Unsafe.Add (ref LUT, day);
    Unsafe.Add (ref start, 9) = Unsafe.Add (ref LUT, day + 1);
    Unsafe.Add (ref start, 10) = (byte)'T';

    int hour = time.Hour * 2;
    Unsafe.Add (ref start, 11) = Unsafe.Add (ref LUT, hour);
    Unsafe.Add (ref start, 12) = Unsafe.Add (ref LUT, hour + 1);
    Unsafe.Add (ref start, 13) = (byte)':';

    int minute = time.Minute * 2;
    Unsafe.Add (ref start, 14) = Unsafe.Add (ref LUT, minute);
    Unsafe.Add (ref start, 15) = Unsafe.Add (ref LUT, minute + 1);
    Unsafe.Add (ref start, 16) = (byte)':';

    int second = time.Second * 2;
    Unsafe.Add (ref start, 17) = Unsafe.Add (ref LUT, second);
    Unsafe.Add (ref start, 18) = Unsafe.Add (ref LUT, second + 1);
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

    int year = ((text[0] - (byte)'0') * 1000)
      + ((text[1] - (byte)'0') * 100)
      + ((text[2] - (byte)'0') * 10)
      + (text[3] - (byte)'0');
    int month = ((text[5] - (byte)'0') * 10)
      + (text[6] - (byte)'0');
    int day = ((text[8] - (byte)'0') * 10)
      + (text[9] - (byte)'0');
    int hour = ((text[11] - (byte)'0') * 10)
      + (text[12] - (byte)'0');
    int minute = ((text[14] - (byte)'0') * 10)
      + (text[15] - (byte)'0');
    int second = ((text[17] - (byte)'0') * 10)
      + (text[18] - (byte)'0');

    if (year is 0 || day > DateTime.DaysInMonth (year, month)) {
      return default;
    }

    if (year is 1 && month is 1 && day is 1
      && hour is 0 && minute is 0 && second is 0) {
      return default;
    }

    return new (year, month, day, hour, minute, second, DateTimeKind.Utc);
  }

  private static bool IsValid (ReadOnlySpan<byte> text) {
    if (text.Length is not Size) {
      return false;
    }

    for (int index = 0; index < Size; index++) {
      byte value = text[index];
      bool valid = index switch {
        0 or 1 or 2 or 3 => value is >= (byte)'0' and <= (byte)'9',
        4 or 7 => value is (byte)'-',
        5 => value is (byte)'0' or (byte)'1',
        6 => value is >= (byte)'0' and <= (byte)'9'
          && ((((text[5] - (byte)'0') * 10) + (value - (byte)'0'))
            is >= 1 and <= 12),
        8 => value is >= (byte)'0' and <= (byte)'3',
        9 => value is >= (byte)'0' and <= (byte)'9'
          && ((((text[8] - (byte)'0') * 10) + (value - (byte)'0'))
            is >= 1 and <= 31),
        10 => value is (byte)'T',
        11 => value is >= (byte)'0' and <= (byte)'2',
        12 => value is >= (byte)'0' and <= (byte)'9'
          && ((((text[11] - (byte)'0') * 10) + (value - (byte)'0'))
            <= 23),
        13 or 16 => value is (byte)':',
        14 or 17 => value is >= (byte)'0' and <= (byte)'5',
        15 or 18 => value is >= (byte)'0' and <= (byte)'9',
        19 => value is (byte)'Z',
        _ => false,
      };

      if (!valid) {
        return false;
      }
    }

    return true;
  }
}
