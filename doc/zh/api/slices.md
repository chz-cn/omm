# 切片（Slices）

[English](../../en/api/slices.md) | 中文

命名空间：`Omm.Slices`。

## SliceId

保存 128 位版本 4 UUID 并实现 `IEquatable<SliceId>` 的
`readonly struct`。按值比较相等；未定义相等运算符。

- `SliceId (ulong high, ulong low)` —— 保存两个 64 位半部，不校验
  版本位或变体位。
- `bool IsValid { get; }` —— 版本半字节为 4 且变体位为 `10xx` 时
  为 true。
- `static SliceId New ()` —— 生成一个随机的有效版本 4 id。
- `static SliceId TryParse (ReadOnlySpan<byte> text)` —— 精确解析
  36 字节的小写带连字符 UUID 文本：连字符位于偏移 8、13、18 和 23，
  其余位置为十六进制数字 `0-9` 和 `a-f`（拒绝大写），且版本位和
  变体位有效。失败时返回 `default`。
- `static SliceId TryFromPath (ReadOnlySpan<char> path)` —— 从形如
  `.../src/<bucket>/<name>.md` 的路径中提取 id。包含 `bucket` 的
  文件夹必须名为 `src`；`bucket` 必须是两个小写十六进制数字；
  `name` 必须为 37 个字符，以 `.md` 结尾，且前两个位置为小写十六
  进制数字。重建出的 UUID 还必须通过 `TryParse`（连字符、小写十六
  进制、版本和变体）。路径形状或 id 无效时返回 `default`；路径
  不必实际存在。
- `bool TryFormat (Span<char> destination)` —— 写入 36 个小写带连
  字符字符并返回 true；`destination.Length < 36` 时返回 false。不
  检查 `IsValid`，返回 false 时不写入任何内容。
- `bool Equals (SliceId other)`、`bool Equals (object? obj)`、
  `int GetHashCode ()` —— 值相等与哈希码。
- `override string ToString ()` —— 返回 36 字符的带连字符 UUID 文本。

## SliceMeta

描述活动切片的 `readonly struct`，可选处于追加模式。实现
`IEquatable<SliceMeta>`。

- `SliceMeta (SliceId id, string identity, DateTime created,
  SliceAppend append)` —— 保存各值，不做校验。
- `SliceId Id { get; }`、`string Identity { get; }`、
  `DateTime Created { get; }`、`SliceAppend Append { get; }`。
- `int TryFormatTo (Span<byte> destination)` —— 写入起始围栏与标准行：
  `---\n`、`identity: ...\n`、`created: ...\n`，当 `Append` 不是
  `default` 时再写入 `append: ...\n`。不写入结束围栏或正文，也不
  校验 `Identity`（按每字符一字节写入）。返回写入的字节数（45 加上
  identity 长度；存在 `Append` 时再加 9 和样式名长度）；当
  `Created` 为默认值（ticks 为 0）、`Append` 为非默认的未定义值，或
  `destination` 太短时返回 `0`。
- `bool Equals (SliceMeta other)`、`bool Equals (object? obj)`、
  `int GetHashCode ()` —— 比较 `Id`、`Identity`（序数）、`Created`
  和 `Append`。

## ArchivedSliceMeta

描述已归档切片的 `readonly struct`。实现
`IEquatable<ArchivedSliceMeta>`。

- `ArchivedSliceMeta (SliceId id, string identity, DateTime created,
  DateTime archived)` —— 保存各值，不做校验。
- `SliceId Id { get; }`、`string Identity { get; }`、
  `DateTime Created { get; }`、`DateTime Archived { get; }`。
- `int TryFormatTo (Span<byte> destination)` —— 写入 `---\n`、
  `identity: ...\n`、`created: ...\n` 和 `archived: ...\n`。不写入
  结束围栏或正文，也不校验 `Identity`。返回写入的字节数（76 加上
  identity 长度）；当 `Created` 或 `Archived` 为默认值（ticks 为
  0），或 `destination` 太短时返回 `0`。
- `bool Equals (ArchivedSliceMeta other)`、`bool Equals (object? obj)`、
  `int GetHashCode ()` —— 比较 `Id`、`Identity`（序数）、`Created`
  和 `Archived`。

## SliceStyle

根据 front matter 对切片分类的 `: sbyte` 枚举。它不存储在文件本身；
由 `SliceFrontMatterFields.Validate` 推导得出。

- `Default = 1` —— 没有 `append` 或 `archived` 字段的普通活动切片。
  `Append` 返回 `NotAppendMode`；允许 `Archive`。
- `Append = 2` —— 带 `append` 字段的活动切片；接受 `Append`，也可
  被归档。
- `Archived = 3` —— 带 `archived` 字段的切片；只读。`Append` 返回
  `SliceArchived`；`Archive` 返回 `SliceAlreadyArchived`。

## Timestamp

在 UTC 时间与固定 20 字节的 `YYYY-MM-DDTHH:MM:SSZ` 文本之间转换的
`static class`。

- `const uint TTL = 200` —— 缓存时钟的生存期（毫秒）。
- `const int Size = 20` —— 格式化时间戳的字节长度。
- `static DateTime Now ()` —— 返回截断到整秒的当前 UTC 时间
  （`DateTimeKind.Utc`）。当 `Environment.TickCount64` 比缓存采样
  超前不足 `TTL` 毫秒时，复用进程级缓存值。
- `static void Format (DateTime time, scoped ref byte start)` —— 在
  `start` 及其后 19 个字节处写入 20 个时间戳字节。按给定的日期和
  时间字段使用（不做时区转换或校验）；调用方必须提供至少 `Size`
  个可写字节。
- `static int TryFormatTo (DateTime value, Span<byte> destination)` ——
  写入 `value` 并返回 `Size`；当 `value.Ticks` 为 0（默认）或
  `destination` 短于 `Size` 时返回 `0`。不转换值的 kind。
- `static DateTime TryParse (ReadOnlySpan<byte> text)` —— 精确解析
  20 字节：固定位置为数字，分隔符为 `- - T : : Z`，月为 1 到 12，
  日对该月有效，时为 0 到 23，分和秒为 0 到 59，年为 1 到 9999。
  返回 `DateTimeKind.Utc` 的值；任何无效文本、年份 `0000`、无效
  日历日期，或 `0001-01-01T00:00:00Z`（与 `default` 相等的时刻）
  返回 `default`。

## CreateSliceResult

保存 `CreateSlice` 或 `CreateSliceAppend` 结果的 `readonly struct`。

- `CreateSliceResult (SliceMeta meta, string? path)` —— 成功；
  `Error` 为 `CreateSliceError.None`。
- `CreateSliceResult (CreateSliceError error)` —— 失败；`Meta` 为
  默认值，`Path` 为 `null`。该构造函数不拒绝
  `CreateSliceError.None`。
- `SliceMeta Meta { get; }` —— 已创建切片的元数据。
- `string? Path { get; }` —— 普通切片的切片绝对路径；追加模式切片
  或失败时为 `null`。
- `CreateSliceError Error { get; }` —— 结果。

## ReadSliceResult

保存 `ReadSliceMeta` 或 `ReadSliceMetaLarge` 结果的
`readonly struct`。

- `ReadSliceResult (SliceMeta meta)` —— 活动切片成功；`Error` 为
  `ReadSliceError.None`，`IsArchived` 为 false，`ArchivedMeta` 为
  默认值。
- `ReadSliceResult (ArchivedSliceMeta archived_meta)` —— 已归档切片
  成功；`Error` 为 `ReadSliceError.None`，`IsArchived` 为 true，
  `Meta` 为默认值。
- `ReadSliceResult (ReadSliceError error)` —— 失败；两个元数据槽位
  均为默认值，`IsArchived` 为 false。该构造函数不拒绝
  `ReadSliceError.None`。
- `SliceMeta Meta { get; }` —— 活动切片的元数据。
- `ArchivedSliceMeta ArchivedMeta { get; }` —— 已归档切片的元数据。
- `ReadSliceError Error { get; }` —— 结果。
- `bool IsArchived { get; }` —— 仅在已归档切片成功时为 true。
