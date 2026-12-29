# YAML 解析器类型

[English](../../en/api/yaml.md) | 中文

命名空间：`Omm.Yaml`。

供 `Omm.Format` 与 `Omm.Configuration` 使用的底层增量解析器协议
类型。它们公开是为了便于构建其他字节级解析器；普通调用方不需要
使用。

## LineRange

表示半开字节范围的 `readonly struct`。

- `LineRange (uint start, uint end)` —— `start` 包含在内，`end` 不
  包含；不做校验。
- `uint Start { get; }`、`uint End { get; }` —— 范围的两端。
- `bool IsEmpty { get; }` —— 当 `Start == End` 时为 true。

## LineTracker

在读取时追踪字节位置和行起始位置的 `struct`。

- `uint Position { get; }` —— 目前已消费的字节数。
- `uint LineStart { get; }` —— 当前行起始处的字节偏移。
- `void Advance ()` —— 将 `Position` 加一。
- `void StartNewLine ()` —— 将下一次 `BeginLine` 调用标记为新一行
  的开始。
- `void BeginLine ()` —— 有待处理的行起始时，将 `LineStart` 设为
  `Position` 并清除该标记；否则不做任何事。
- `LineRange LineRange (uint end_exclusive)` —— 返回
  `new LineRange (LineStart, end_exclusive)`。

## Utf8FeedStatus

由 `Utf8Decoder.Feed` 返回的 `: sbyte` 枚举。

- `Ascii = 1` —— 字节小于 `0x80`，完成了一个单字节字符；
  `codepoint` 为该字节值。
- `Codepoint = 2` —— 该字节完成了一个多字节序列；`codepoint` 为
  解码后的标量值。
- `NeedMore = 3` —— 该字节开始或延续了一个有效但尚未完成的多字节
  序列；没有码位完成，且 `IsPending` 为 true。
- `Invalid = 4` —— 该字节在当前位置无效（无效前导字节、越界的后续
  字节、过长编码、代理项，或大于 `U+10FFFF` 的值）；`codepoint` 为
  0。

## Utf8Decoder

将 UTF-8 字节严格解码为码位的 `struct`。它拒绝过长编码、代理项、
无效前导字节以及大于 `U+10FFFF` 的值。

- `bool IsPending { get; }` —— 多字节序列未完成时为 true。
- `static bool IsInvalidLead (byte value)` —— 对字节 `0x80` 到
  `0xC1` 以及 `0xF5` 到 `0xFF` 返回 true。
- `Utf8FeedStatus Feed (byte value, out int codepoint)` —— 消费一个
  字节并返回解码器状态。在 `Ascii`（`0x00` 到 `0x7F`）和
  `Codepoint` 情况下，`codepoint` 接收解码后的值；其他情况为 0。
  `Invalid` 结果不会重置进行中的序列；遇到 `Invalid` 后应停止喂入
  并丢弃输入。

## KeyFeedOutcome

由 `KeyParser.Feed` 返回的 `: sbyte` 枚举。

- `Continue = 1` —— 键尚未完整；继续喂入单元。
- `Complete = 2` —— 一个非空键由后跟空格或换行的映射冒号完成；
  该终止空格或换行不属于键。
- `BlankLine = 3` —— 尚未看到任何键字符时到达换行（前导空格被
  忽略）；该行为空行。
- `Malformed = 4` —— 输入不是有效的键：控制字符、被禁止的指示符
  或分隔符、前导保留指示符后跟空白、空格后的 `#`、冒号前的空键，
  或没有映射冒号的非空行。

## KeyParser

增量解析 YAML 键直到其映射冒号的 `ref struct`。映射冒号是后跟空格
或换行的 `:`；其他位置的 `:` 属于键的一部分。冒号前的尾随空格和
前导空格不属于捕获的键。

- `KeyParser (Span<byte> capture)` —— 将 ASCII 键字节捕获到
  `capture`。包含非 ASCII 单元或超出缓冲区的键仍会被解析，但其
  字节不会被捕获。
- `uint KeyLength { get; }` —— 目前解析出的键单元数量（喂给 `Feed`
  的 Unicode 标量值）。
- `void Reset ()` —— 为下一个键重置解析器。
- `KeyFeedOutcome Feed (int unit)` —— 消费一个 Unicode 标量值并返回
  其后的状态。
- `bool TryGetKey (out ReadOnlySpan<byte> key)` —— 当键非空、完全
  为 ASCII 且能放入捕获缓冲区时，返回 true 并给出捕获的 ASCII 键
  字节；否则返回 false 并给出默认 span。

## ValueParser

增量捕获 YAML 标量值的 `ref struct`。

- `ValueParser (Span<byte> capture)` —— 将 ASCII 值字节捕获到
  `capture`。
- `bool IsOverflowed { get; }` —— 值包含非 ASCII 单元或超出捕获
  缓冲区后为 true；在 `Reset` 之前保持 true。
- `ReadOnlySpan<byte> Value { get; }` —— 目前捕获的字节。前导和
  尾随空格被去除；内部空格保留。`IsOverflowed` 为 true 时，`Value`
  可能只包含放得下的前缀。
- `void Reset ()` —— 为下一个值重置解析器。
- `bool Feed (int unit)` —— 消费一个字符单元；`unit` 为 `\n`（行尾）
  时返回 true，否则返回 false。即使已溢出，换行也会结束该行。
