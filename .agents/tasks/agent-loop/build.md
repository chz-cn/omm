# Build

Produce the result described by the selected requirement document. The result
may involve code or other artifacts. Stay within its stated scope.

## Find the requirement document

The user must provide a path or name for the requirement document. If they do
not, ask which document to use. Do not infer one from the repository.

If the user provides a path, use that path and report if it does not exist. If
they provide a name, search `.agents/tasks/` and `~/.agents/tasks/` recursively
by file name only. Do not filter by directory or file contents.

Read only the uniquely matched document. If no file matches, report that it
was not found. If more than one file matches, list every matching path and
ask the user to choose. Do not read other requirement documents unless the
selected document refers to them or the user asks you to.

## Decisions

If the requirements leave a decision that could change the result or expand
its scope, ask the user instead of deciding on their behalf. Resolve ordinary
implementation choices using the requirements and relevant project patterns.

## Comments

Do not add API documentation comments to new code. Add line or block comments
when they clarify behavior. Leave existing API documentation unchanged,
including on code modified for this task; the user will standardize it later.

## Formatting

Formatting is not part of this task. Formatting-only work consumes effort
without advancing the required result. Prioritize efficient completion and
do not make formatting-only changes.
