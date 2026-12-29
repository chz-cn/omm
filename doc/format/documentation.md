---
title: Documentation standards
---

These standards define the content and audience of Omm documentation.
Organize pages by topic, make the intended reader clear, and write in
English. Shared English pages (`doc/en/`, `doc/format/`, and
`doc/practice/`) stay in English; translated pages under `doc/zh/` may
be written in Chinese.

Use [README conventions](readme.md) for directory README files,
[Markdown conventions](markdown.md) for Markdown syntax, and
[C# project conventions](csharp.md) for C# code.

## Website documentation

Website pages may serve library users or contributors. Include enough detail
for the intended reader to understand the topic and act on it. Do not rely on
automatically extracted API pages or generator-specific syntax.

Maintain a hand-written API reference for users. Document API behavior,
parameters, and results in that reference. Aim to cover every public API type
and member. User guides explain complete tasks and link to the API reference
instead of duplicating member descriptions.

Describe relevant failure behavior in website documentation. Add examples
when they help explain usage. Keep examples consistent with the current API
and behavior; they do not need to compile as standalone snippets.

## Source documentation

Document every public API type or member added or changed by a change. Add
comments to internal implementation only when a small amount of context is
necessary to explain non-obvious behavior. Do not document failure cases in
source comments.

Use the documentation constructs available in the language. In C#, keep each
`<summary>` to 50 English words or fewer. Do not add `<para>` blocks or other
extra prose to extend a summary. Document each parameter with a `<param>`
description of its purpose, also 50 words or fewer.

Add a return or yield description only when it gives callers necessary
information that is not clear from the summary or signature. Keep it within
50 words. Apply these limits to equivalent constructs in other languages.
