# Omm usage

Omm is a session memory manager for .NET 10. A session is one Markdown file
under a configured root; Omm reads and writes those files and never becomes
the source of truth itself.

## Design rule

A plain `read` or `grep` over the memory root can recover everything Omm
knows. Omm only makes that faster and safer.

No method throws. Every operation reports failure through an `OmmError`
value, so a caller decides what to do instead of unwinding through code that
did not expect an exception.

## Capabilities

- Create a session from a title and an identity, with an optional first
  section.
- Append to a section or replace a section body. Creating is automatic when
  the named section does not exist.
- Remove a section, retitle a session, and archive or unarchive it.
- List session metadata, read one session or one section, and report root
  status.
- Read archived sessions; archiving is a freeze, not a delete.

## Quick start

Create a configuration file that names the memory root, at
`~/.config/omm/config.json`:

```json
{ "root": "C:/Users/you/.agents" }
```

Point at a different file with the `OMM_CONFIG` environment variable. Then
open the root:

```csharp
using Omm;
using Omm.Sections;

if (OmmSession.TryOpen (out var session) != OmmError.None) {
  return;
}

var (created, error) = session.Create (
  "记忆系统设计", "deepseek-v4-flash", "意图", "跨 harness 的会话记忆"
);

if (error != OmmError.None) {
  Console.WriteLine (error);
}
```

`Section` lives in `Omm`, and everything else in `Omm.Sections`, so a
consumer imports both.

A new session starts with no sections. Omm does not decide what a session
should contain: pass a section name and body when creating, or add sections
afterwards with `Append` or `SetSection`, which create one on demand.

Append to a section, then read it back:

```csharp
_ = session.Append (created.Meta.Id, "进展", "跑通第一轮");

var (reopened, readError) = session.Get (created.Meta.Id, "进展");

Console.WriteLine (reopened.Sections["进展"]);
```

An indexer lookup returns `null` for a missing section rather than throwing,
so a read never needs a guard.

## Content cannot contain headings

A section is a line starting with `##`. A body that held such a line would
become another section when the file was read back, or merge into one that
already existed. `Create`, `Append`, and `SetSection` reject that content
with `OmmError.ContentHasHeading` instead of writing it. Use `###` or deeper
for structure inside a section.

## How sessions are stored

Every session lives in one shared pool, bucketed by the first two characters
of its identifier:

```
<root>/sessions/<first two>/<rest>.md
```

Ownership is recorded in the front-matter, not in the path, so several
identities can hold sessions in the same tree. Identifiers are lowercase
UUIDv4 only.

A session file looks like this:

```markdown
---
identity: deepseek-v4-flash
created: 2026-12-07T05:43:14Z
updated: 2026-12-07T05:43:14Z
---

# 记忆系统设计

## 意图

## 进展
```

Only the sections the caller named appear, in the order they were written.

The title appears only in the H1 and the identifier only in the file name,
so neither is duplicated in the front-matter.

Every write goes to a temporary file in the same directory and then renames
over the target, so a file under `sessions/` is never modified in place. That
is what makes hard-link snapshots of the session directory safe.

## Archiving freezes a session

An archived session accepts no further changes. Clearing the archive is the
only way back. Reading still works, because archiving is a freeze rather
than a delete. Changing an archived session returns
`OmmError.SessionArchived`.

```csharp
_ = session.SetArchived (created.Meta.Id, true);
_ = session.SetArchived (created.Meta.Id, false);
```

## Glossary

Each entry names one thing and says what it is *not*, because the confusable
neighbour is what causes mistakes. Definitions stop here; detail lives in
the sections above or in the linked pages.

- **Memory root** — the directory named by the configuration. Not the
  working directory or a workspace; it is a plain directory a user points
  at.
- **Session** — one conversation's record, stored as exactly one Markdown
  file. Not a database row or a live connection; the file exists whether or
  not a program is running.
- **Section** — a `##` heading plus its body. Not a field with a fixed
  schema: a new session has none, and `###` and deeper stay inside the body.
- **Error** — an `OmmError` member naming why an operation did not succeed.
  Not an exception; `OmmError.None` means success.
- **Unbound** — a session never opened to a root, which is what `default`
  gives. Not a session on a default root; there is no default root.
- **Identity** — who owns a session, recorded in front-matter. Not a path
  component; all identities share one pool.
- **Session identifier** — a lowercase UUIDv4 naming one session. Not any
  36-character hex string; the version and variant positions are pinned.
- **Pool** — the single `sessions/` tree holding every identity's sessions,
  bucketed by the first two characters of the identifier. Not one directory
  per identity.
- **Archive** — a terminal state allowing no change except unarchiving. Not
  a delete: reading and listing still work.
- **Append** — add content to the end of a section, creating it when absent.
  Not a replace.
- **Set** — replace an entire section body. Not an append or a merge.
- **Atomic write** — write to a temporary file in the same directory, then
  rename over the target. Not an in-place edit; that is why hard-link
  snapshots are safe.
- **Front-matter** — the fenced `key: value` block at the top of a session
  file. Not a place for anything derivable: the title is in the H1 and the
  identifier in the file name.

## Format fidelity

The on-disk format is the contract. Before changing anything that affects
written bytes, compare against the reference implementation.

The check that caught real problems: run the same operations through both
implementations, normalize the timestamps with a regex, and compare byte
for byte. Equal length and equal final byte are both worth asserting.

One comparison no longer holds, and that is expected. The reference created
four empty sections on every new session; this library creates none. For
the same calls the reference therefore emits `## 意图` and `## 边界` and
fixes the heading order, while this library writes only the sections the
caller named, in write order, and the files differ.

To compare the format itself rather than the default-list decision, make
the reference's defaults explicit on both sides: create the session, then
set each of the four sections by name through both implementations. With
that, the bytes match after timestamp normalization.

## Where to next

- The guide walks through every operation.
- The API reference lists every public type.
- The format rules in `format/` describe how Markdown and C# are written in
  this repository.
