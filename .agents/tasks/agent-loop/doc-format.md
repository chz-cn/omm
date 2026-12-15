# Documentation and format

Update documentation for a specified change set, then format all applicable
files in that change set. Keep the documentation accurate and the formatting
consistent with repository rules without changing the result's meaning.

## Select the inputs

The user must provide a path or name for the requirement document and identify
the change set. A change set may be the current working tree, a commit, or a
commit range. If either input is missing or unclear, ask the user. Do not
infer the intended change set from the repository.

If the user provides a path to the requirement document, use it and report if
it does not exist. If the user provides a name, search `.agents/tasks/` and
`~/.agents/tasks/` recursively by file name only. Read only the uniquely
matched document. Report if no file matches; if several files match, list
their paths and ask the user to choose.

## Update documentation

Read the guidance files in `doc/format/` and apply every rule relevant to the
files in the specified change set. Do not rely on `documentation.md` alone.
Update only documentation that the specified change makes inaccurate or
incomplete. Do not turn this task into a repository-wide documentation
cleanup.

When documentation needs to change, update relevant pages or add a page when
the information is not covered. Make new pages discoverable through the
site's navigation. Keep the topic structure clear; do not add separate
audience-based homepage sections.

If no documentation needs to change, report that and continue with formatting.

## Format the change set

Apply the relevant repository formatting rules to all applicable files in the
specified change set, including code and documentation. Do not format unrelated
files or perform a repository-wide cleanup.

Formatting must not change behavior or documentation meaning. If a desired
formatting change would alter either, do not make that change as part of this
task.

## Check the result

Check that changed documentation is accurate, uses its intended audience and
language, and is valid in its declared format. Check that links in changed
documentation resolve.

Do not claim that a document or site was validated by a generator unless that
generator was run. Report what formatting and documentation checks were
performed.
