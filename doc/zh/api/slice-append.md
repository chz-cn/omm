# 切片追加（Slice append）

[English](../../en/api/slice-append.md) | 中文

命名空间：`Omm.Slices`。

## SliceAppend

描述追加内容如何标记的 `: sbyte` 枚举。`0` 不使用，表示没有追加
样式。

- `None = 1` —— 追加内容不加标记后缀；front matter 中的名称为
  `None`。追加的字节在内容之后立即结束。
- `Divider = 2` —— 追加内容后跟水平分隔线后缀 `\n\n---`；front
  matter 中的名称为 `divider`。
- `Timestamp = 3` —— 追加内容后跟包含 UTC 引用行和分隔线的后缀
  （`\n\n> <timestamp>\n\n---`）；front matter 中的名称为
  `timestamp`。

## SliceAppendText

格式化并解析追加样式名称和后缀的 `static class`。

- `const int MaxLength = 9` —— 样式名称的最大字节长度（`timestamp`
  为 9 字节）。
- `const int MaxSuffixLength = 29` —— 后缀的最大字节长度，
  `4 + Timestamp.Size + 5`。
- `static ReadOnlySpan<byte> Separator` —— 写入追加内容之前的
  `"\n\n"` 字节。
- `static bool IsDefined (SliceAppend append)` —— 仅对 `None`、
  `Divider` 和 `Timestamp` 返回 true；对 `default`（0）和未知值返回
  false。
- `static SliceAppend TryParse (ReadOnlySpan<byte> text)` —— 仅接受
  `None`、`divider` 或 `timestamp`（区分大小写的 UTF-8 字节），并
  返回对应成员；任何其他文本（包括空输入）返回 `default`（0），
  而不是 `SliceAppend.None`。
- `static int TryFormatTo (SliceAppend append, Span<byte> destination)`
  —— 写入样式名称（`None`、`divider` 或 `timestamp`）并返回其字节
  长度；值为未定义或缓冲区短于名称时返回 `0`。
- `static int TryFormatSuffix (SliceAppend append, DateTime timestamp,
  Span<byte> destination)` —— 写入追加内容的后缀。`None` 不写入
  任何内容并返回 `0`（成功，不是失败）。`Divider` 需要 5 字节，
  写入 `\n\n---` 并返回 5。`Timestamp` 至少需要 `MaxSuffixLength`
  字节，写入 `\n\n> `、格式化后的 `timestamp` 和 `\n\n---`，返回
  29。缓冲区不足、时间戳为默认值或样式未定义时返回 `0`；调用方
  通过 `append` 值区分 `None`。
