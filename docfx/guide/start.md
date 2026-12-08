# Getting started

Omm stores one Markdown file per session and gives you typed access to it.
Everything goes through one value type, `OmmSession`.

No method throws. Every operation that can fail returns an `OmmError`
alongside its value, so the caller decides what to do.

## Configure the memory root

Omm needs to know where sessions live. Create
`~/.config/omm/config.json`:

```json
{ "root": "C:/Users/you/.agents" }
```

Set `OMM_CONFIG` to read a different file. Omm refuses to guess: a missing,
empty, or malformed configuration returns an error, and so does a `root`
that does not exist.

Then open the root:

```csharp
using Omm;
using Omm.Sections;

if (OmmSession.TryOpen (out var session) != OmmError.None) {
  return;
}
```

To skip the configuration file, pass the directory directly:

```csharp
if (OmmSession.TryOpen ("C:/Users/you/.agents", out session)
  != OmmError.None) {
  return;
}
```

Both overloads leave the session unbound on failure, and every operation on
an unbound session returns `OmmError.Unbound`.

## Create a session

A new session starts with no sections. Omm does not decide what a session
should contain; supply a title and an identity, and add sections as you
need them. The identity is never inferred from configuration.

```csharp
var (created, error) = session.Create ("记忆系统设计", "deepseek-v4-flash");

if (error != OmmError.None) {
  Console.WriteLine (error);
  return;
}
```

To create the session with one section already filled, pass its name and
body:

```csharp
var (seeded, seedError) = session.Create (
  "记忆系统设计",
  "deepseek-v4-flash",
  "意图",
  "跨 harness 的会话记忆"
);
```

Any further section is added by `Append` or `SetSection`, which create the
section when it is absent.

## Append and replace

`Append` adds to the end of a section and creates the section when it does
not exist. Use it for running notes.

```csharp
_ = session.Append (created.Meta.Id, "进展", "跑通第一轮");
_ = session.Append (created.Meta.Id, "进展", "跑通第二轮");
```

`SetSection` replaces the whole body. Use it for state that has only one
correct current value.

```csharp
_ = session.SetSection (created.Meta.Id, "决策", "用 C# 重写");
```

Passing an empty string keeps the heading and clears the body. To drop the
section and its heading entirely, use `RemoveSection`:

```csharp
_ = session.RemoveSection (created.Meta.Id, "边界");
```

### A body cannot contain a section heading

A section is a line starting with `##`. Content holding such a line would
become another section when the file was read back, so `Create`, `Append`,
and `SetSection` refuse it with `OmmError.ContentHasHeading`:

```csharp
var (_, rejected) = session.SetSection (
  created.Meta.Id, "意图", "正文\n\n## 伪节\n\n更多");

// rejected == OmmError.ContentHasHeading
```

Use `###` or deeper for structure inside a section. Nothing is written when
the content is rejected, so the file keeps its previous state.

## Read

Listing returns metadata only:

```csharp
var (sessions, listError) = session.List ();

if (listError != OmmError.None) {
  return;
}

foreach (var meta in sessions) {
  Console.WriteLine ($"{meta.Id}  {meta.Title}  archived={meta.IsArchived}");
}
```

Reading one session returns the metadata and every section:

```csharp
var (result, readError) = session.Get (created.Meta.Id);

if (readError != OmmError.None) {
  return;
}

foreach (string name in result.Sections.Keys) {
  Console.WriteLine ($"## {name}");
  Console.WriteLine (result.Sections[name]);
}
```

Restrict the read to one section when you only need it:

```csharp
var (only, sectionError) = session.Get (created.Meta.Id, "进展");

// sectionError == OmmError.SectionNotFound when that section is absent
```

Section names match exactly, so `Notes` and `notes` are two sections. The
indexer returns `null` for a missing section instead of throwing, so a
read never needs a guard.

## Archive

Archiving freezes a session. Afterwards, appends, title changes, section
edits, and a second archive all return `OmmError.SessionArchived` or
`OmmError.SessionAlreadyArchived`. Only clearing the archive is allowed:

```csharp
_ = session.SetArchived (created.Meta.Id, true);

// ... later
_ = session.SetArchived (created.Meta.Id, false);
```

Reading an archived session still works. Archiving is a freeze, not a
delete.

## Check the setup

```csharp
var error = session.TryGetStatus (out var status);

if (error != OmmError.None) {
  return;
}

Console.WriteLine (status.Root);
Console.WriteLine ($"{status.Active} active of {status.Total}");
```

## Value types

Every type that carries data is a struct, so reading does not allocate.
`Section` owns its backing storage, so do not copy it out and mutate the
copy; call `OmmSession.SetSection` instead, which writes through to disk.

## Next

- The API reference lists every public type.
- The repository README explains the file layout and the storage rules.
