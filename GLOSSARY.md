# Glossary

The vocabulary this project uses. Each entry names one thing and says what
it is *not*, because the confusable neighbour is what causes mistakes.

This file holds terms only. Behavior lives in the code, rules live in
`AGENTS.md`, and the format lives in `README.md`.

## Memory root

The directory named by the configuration. Holds `sessions/`, and later
`identities/` and `public/`.

Not the working directory, not a workspace, not tied to any agent host. It
is a plain directory a user points at.

## Session

One conversation's record, stored as exactly one Markdown file.

Not a row in a database, not a live connection, not a process. It is a file
that exists whether or not any program is running.

## Section

A `##` heading inside a session file, plus its body.

Not a field with a fixed schema. There are no default sections: a new
session starts with none, and the caller adds whichever it wants. Any name
is legal, and names are matched exactly, so `意图` and `Intent` are
different sections and so are `Notes` and `notes`.

Not a nested heading either. Only `##` starts a section, so `###` and
deeper stay inside the current body. This is why content holding a `##`
line is rejected rather than written: it would become a section on the
next read.

## Error

An `OmmError` member that says why an operation did not succeed.

Not an exception. Nothing in this library throws; the failure is returned
beside the value, and `OmmError.None` means success. A caller that ignores
it reads an empty result rather than crashing.

## Unbound

The state of a session that was never opened to a root, which is what
`default` gives.

Not a session on some default root. There is no default root; every
operation on an unbound session returns `OmmError.Unbound`.

## Identity

Who owns a session, recorded in the `identity` front-matter line.

Not a path component. Sessions from every identity share one pool, so the
path never tells you the owner, and the front-matter always does.

## Session identifier

A lowercase UUIDv4 string that names one session.

Not any 36-character hex string. The version and variant positions are
pinned, so v1, v7, and uppercase forms are rejected rather than normalized.

## Pool

The single `sessions/` tree that holds every identity's sessions, bucketed
by the first two characters of the identifier.

Not one directory per identity. Bucketing spreads files across 256
directories for the file system's benefit, not for browsing: omm is the
only reader, and no one is expected to look inside.

## Archive

A terminal state: an archived session accepts no change except being
unarchived.

Not a delete. Reading still works, and the session stays in listings. Not a
soft-delete flag either: the point is to freeze, and clearing the stamp is
the only exit.

## Append

Add content to the end of an existing section, creating the section when it
is absent.

Not a replace. Use it for running notes. Contrast with *set*, which
replaces the whole body.

## Set

Replace an entire section body.

Not an append, and not a merge. Use it for state that has only one correct
current value.

## Atomic write

Every write goes to a temporary file in the same directory, then renames
over the target.

Not an in-place edit. This is why the files under `sessions/` can be
hard-linked for snapshots: the inode a link points at is never modified,
only replaced.

## Front-matter

The fenced `key: value` block at the top of a session file.

Not a place for anything derivable. The title lives only in the H1 and the
identifier only in the file name, so neither is repeated here.

## Reference implementation

The PowerShell module `omm.psm1`, kept outside this repository.

Not dead code. It defines the on-disk format, and a session file written by
this library is expected to match it byte for byte for the same
operations.
