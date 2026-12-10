---
name: run-task
description: Runs one named task from .agents/tasks.
disable-model-invocation: true
---

# run-task

This skill takes one argument: the name of a task.

Looking for tasks under `.agents/tasks/` and `~/.agents/tasks/`.

All the stuff under those trees are tasks.
If the user doesn’t run a file, it’s like it doesn’t exist.

If the user gives a path instead of a name, follow that.
Otherwise find the file by name, searching both trees recursively:

- One file matches. Read it, then act on it as described below.
- No file matches. Report that the task was not found. Do not pick a task to
  run instead.
- More than one file matches. Report the ambiguous name with every matching
  path, and let the user choose.

## After you read it

A task is written as prose. It says what to achieve, where the boundary
lies, and why each thing was settled that way. Act on it directly; do not
stop to confirm what it already states.

Do not modify task files during execution.

If you think there is a major issue with the task, tell the user that they might need to rerun `plan`.

If you think there are ambiguous points, explain them to the user.
