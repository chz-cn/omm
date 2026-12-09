---
name: run-task
description: Runs one named task from .agents/tasks.
disable-model-invocation: true
---

# run-task

This skill takes one argument: the name of a task.

Tasks live under `.agents/tasks/`. Look for them in two places: under the
current directory, and under the user home directory (`~`). The directories
are the authority — tasks are added over time.

If the user gives a path instead of a name, use that file and skip the
search.

Otherwise find the file by name, searching both trees recursively:

- One file matches. Read it.
- No file matches. Report that the task was not found. Do not pick a task to
  run instead.
- More than one file matches. Report the ambiguous name with every matching
  path, and let the user choose.
