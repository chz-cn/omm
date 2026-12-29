# 前置元数据（Front matter）

[English](../../en/api/front-matter.md) | 中文

命名空间：`Omm.Format`。

## SliceFrontMatterFields

保存已解析 front matter 字段的 `readonly struct`。使用对象初始化器
构造；`Identity` 和 `Created` 是 `required`，因此编译器要求两者
都提供。默认值调用 `Validate` 会以 `FrontMatterMissing` 失败。

- `const int MaxIdentityLength = 64` —— 身份的最大字节长度（身份是
  ASCII，因此等于 64 个字符）。
- `required string Identity { get; init; }` —— 切片所有者。
- `required DateTime Created { get; init; }` —— UTC 创建时间。
- `SliceAppend Append { get; init; }` —— 追加样式；`default`（0）
  表示不存在。
- `DateTime Archived { get; init; }` —— UTC 归档时间；`default` 表示
  不存在。
- `(SliceStyle Style, ReadSliceError Error) Validate ()` —— 按以下
  顺序检查字段：`Identity` 为空或 null 返回
  `(default, FrontMatterMissing)`；`Archived != default` 且 `Append`
  为任意非默认值时返回 `(default, ArchivedAppendPresent)`；非默认
  `Append` 被 `IsDefined` 拒绝时返回 `(default, AppendInvalid)`；
  `Identity` 无效时返回 `(default, IdentityInvalid)`。否则返回样式
  （`Archived` 已设置时为 `Archived`，`Append` 已定义时为 `Append`，
  否则为 `Default`）与 `ReadSliceError.None`。不检查 `Created`。
- `static bool IsValidIdentity (string identity)` —— 对非 null、非空、
  至多 64 个字符且仅使用小写 ASCII `a-z`、`-` 和 `.` 的字符串返回
  true，排除单独的 `.` 以及任何 `..`。
- `static bool IsValidIdentity (ReadOnlySpan<byte> identity)` —— 对
  字节的相同规则：非空、至多 64 字节，每个字节为 `a-z`、`-` 或
  `.`，不是单个 `.`，且没有两个连续的点。

## SliceFrontMatterLines

保存标准 front matter 字段源行范围的 `readonly struct`。每个
`required` 属性都是 `{ get; init; }`。范围覆盖该字段的整行，
包括其尾部换行符。缺失的字段保持默认空范围（`Start` 和 `End`
为 0）。

- `required LineRange Identity { get; init; }`
- `required LineRange Created { get; init; }`
- `required LineRange Append { get; init; }`
- `required LineRange Archived { get; init; }`

## SliceFrontMatterLayout

描述已解析 front matter、其字段范围以及正文起始位置的
`readonly struct`。

- `const int PreservedRangeCapacity = 5` —— `CollectPreservedRanges`
  可产生的保留范围最大数量，也是它接受的目标缓冲区的最小长度。
- `SliceFrontMatterLayout (uint body_start, uint content_end)` ——
  成功布局，`Error = ReadSliceError.None`。用对象初始化器设置必需
  的 `Fields` 与 `Lines` 属性。
- `SliceFrontMatterLayout (ReadSliceError error)` —— 失败布局，
  `Error = error`，偏移均为零，`Fields` 与 `Lines` 为默认值；它
  不需要对象初始化器。
- `readonly uint BodyStart` —— 紧跟在结束围栏三个短横线之后的字节
  偏移。当结束围栏以换行符结尾时，该偏移就是该换行的位置，因此
  复制的正文区域以该换行开头；在文件末尾时它等于文件长度。
- `readonly uint ContentEnd` —— 结束围栏行开始的字节偏移（最后一个
  front matter 内容行的结尾）。
- `required SliceFrontMatterFields Fields { get; init; }` —— 已解析
  的字段。
- `required SliceFrontMatterLines Lines { get; init; }` —— 字段行
  范围。
- `readonly ReadSliceError Error` —— 解析结果；仅当其为 `None` 时
  字段和行范围才有意义。
- `int CollectPreservedRanges (Span<LineRange> destination)` —— 当
  `destination.Length < PreservedRangeCapacity` 时返回 `0`。否则
  取出非空的标准字段行范围，按起始位置排序，并把从偏移 4（起始
  `---\n` 之后）到 `ContentEnd` 之间的空隙写入 `destination`。
  空隙即标准字段行之外、按源顺序排列的 front matter 内容（未解析
  字段及其间的空行）。返回写入的范围数量；当标准字段之外没有内容
  时可以为 `0`。

## SliceFrontMatter

从已打开的文件句柄读取切片 front matter 的 `static partial class`。
句柄必须有效；这些方法不捕获 `RandomAccess` 的 I/O 异常。

- `static SliceFrontMatterLayout ReadFileLayout (SafeFileHandle handle)`
  —— 使用 4 KiB 栈缓冲区读取。
- `static SliceFrontMatterLayout ReadFileLayout (SafeFileHandle handle,
  Span<byte> buffer)` —— 相同，但使用调用方提供的暂存缓冲区（为
  保证推进，必须非空）。先检查文件长度：长度为 0 返回
  `FrontMatterMissing` 布局；长度超过 2 MiB 返回 `FileTooLarge`；
  长度超过 `uint.MaxValue` 返回 `FileTooLarge`。否则从偏移 0 顺序
  读取，直到解析器得到结果或到达文件末尾，然后完成解析。front
  matter 错误通过 `layout.Error` 报告。
- `static SliceFrontMatterLayout ReadLargeFileLayout (
  SafeFileHandle handle)` 和
  `static SliceFrontMatterLayout ReadLargeFileLayout (
  SafeFileHandle handle, Span<byte> buffer)` —— 相同，但不设 2 MiB
  上限；长度超过 `uint.MaxValue` 仍返回 `FileTooLarge`。
