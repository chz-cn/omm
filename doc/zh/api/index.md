# API 参考

[English](../../en/api/index.md) | 中文

本参考按领域分页，覆盖 `Omm` 程序集中的每个公开命名空间、类型和
成员。任务与文件格式见[用法](../guide/usage.md)；教程见
[快速开始](../guide/start.md)。错误与枚举的通用规则见
[错误与相等性](../../practice/csharp/errors-and-equality.md)。

## 约定

- 每个公开枚举（包括错误、值和解析器状态枚举）都声明 `: sbyte`，
  为每个成员声明显式值，并让 `0` 闲置。因此 `default`（0）表示
  “未设置”。
- 错误枚举从 `None = 1` 开始。`None` 表示成功，其他任何值表示失败。
- 预期内的失败通过返回值给出，而不是抛出异常。当结果槽位与错误
  枚举并列时，以错误为准：仅当错误为 `None` 时才读取值槽位。失败
  时引用类型槽位为 `null!`，值类型或结构体槽位为 `default`。
- 并非每个可失败的辅助方法都使用错误枚举。`TryParse` 风格的辅助
  方法在失败时返回 `default`，格式化方法返回 `0`，探测方法返回
  `false`。每个成员条目都会说明其失败返回值。
- 格式化方法返回写入的字节数，失败时返回 `0`。失败可能使目标
  缓冲区被部分写入；返回 `0` 后不要再使用该缓冲区。
- 对每个已知枚举成员显式使用 `switch`，并以处理未知值的 `_` 分支
  结尾。当方法返回该枚举类型时，`_` 分支返回 `(EnumType)(-1)`，
  绝不返回 `default`（0），因为 `0` 表示“未设置”。
- 底层句柄 API（`Atomic` 原语、`SliceFrontMatter`，以及写流程中
  最后一次 `RandomAccess.FlushToDisk` 调用）假定句柄有效且已打开，
  不会捕获所有操作系统 I/O 失败。无效句柄或意外 I/O 错误导致的
  异常可能向外传播；本参考中的错误值描述的是已处理的失败情况。

## 页面

存储：

- [仓库（Repository）](repository.md) —— 仓库打开、切片、追加与归档。
- [原子操作（Atomic）](atomic.md) —— 原子写入、锁、提交及其错误
  枚举。
- [链接（Link）](links.md) —— 链接生成与 `omm.map` 读取。

切片：

- [切片（Slices）](slices.md) —— `SliceId`、元数据、样式、时间戳与
  结果。
- [切片追加（Slice append）](slice-append.md) —— `SliceAppend` 与
  `SliceAppendText`。
- [切片错误（Slice errors）](slice-errors.md) ——
  `OpenRepositoryError`、`CreateSliceError` 与 `ReadSliceError`。
- [追加与归档错误（Append and archive errors）](append-archive-errors.md)
  —— `AppendSliceError` 与 `ArchiveSliceError`。

格式化与输入：

- [前置元数据（Front matter）](front-matter.md) —— front matter 字段、
  行范围、布局与文件解析。
- [配置与路径（Configuration and paths）](configuration-and-paths.md)
  —— `ConfigFile` 与 `PathRules`。
- [YAML 解析器类型](yaml.md) —— 底层解析器协议类型。
