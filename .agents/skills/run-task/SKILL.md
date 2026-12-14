---
name: run-task
description: Runs one named task from .agents/tasks.
disable-model-invocation: true
---

# run-task

Use this skill to execute one task selected by the user.

The user must provide a task name or path. If they do not, ask which task to
run. Do not search for a task or guess what they want.

The user may include additional instructions with the task name or path. Treat
them as input to this execution, not as another task to locate.

## Find the task

Search for named tasks under `.agents/tasks/` and `~/.agents/tasks/`. Every
file in these trees is a candidate task; do not filter candidates by directory,
front matter, or file contents.

If the user provides a path, use that path. Do not search for another task if
the path does not exist.

If the user provides a name, search both task trees recursively. Use file names
to find matches; do not read task contents during the search.

- If one file matches, read that file and follow it.
- If no file matches, report that the task was not found. Do not choose a
  different task.
- If more than one file matches, report every matching path and ask the user
  to choose.

Do not read other task files unless the selected task explicitly refers to
them or the user asks you to.

## Execute the task

Treat the selected task as the source of the required outcome and constraints.
Read it, then act on it directly. Do not ask the user to confirm requirements
that it already states.

Use the user's additional instructions as supplemental input. If they conflict
with the selected task in a way that could change the required result, pause
and ask the user which instruction to follow.

Resolve facts and implementation details from available sources when they do
not change the required result. If an unresolved ambiguity or conflict could
change the result, stop before doing affected work and ask the user. Explain
what is unclear and why it blocks execution.

Do not modify the selected task file during execution. You may create or
modify other files when the selected task requires it.
