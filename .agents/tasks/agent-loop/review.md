# Review

Review a specified change set against its requirement document. Identify
defects and useful improvements within the review scope. Do not modify the
reviewed files or the requirement document. Return a report to the user.

## Select the inputs

The user must provide a path or name for the requirement document and identify
the change set to review. A change set may be the current working tree, a
commit, or a commit range. If either input is missing, ask the user. Do not
assume that the current working tree contains the change to review.

If the user provides a path to the requirement document, use that path and
report if it does not exist. If they provide a name, search `.agents/tasks/`
and `~/.agents/tasks/` recursively by file name only. Do not filter by
directory or file contents.

Read only the uniquely matched document. If no file matches, report that it
was not found. If more than one file matches, list every matching path and
ask the user to choose. Do not read other requirement documents unless the
selected document refers to them or the user asks you to.

## Review the change set

Compare the specified changes with the requirement document. Check whether
the changes produce the required result and whether the implementation works
correctly. Report concrete defects introduced by the changes or problems that
prevent the requested result, even if the requirement document does not name
the specific defect.

Read unchanged code or other context when needed to understand the changes.
Keep the review focused on the specified change set and its direct effects.
Do not audit unrelated files or report unrelated pre-existing problems as
findings.

Do not report formatting or style-only issues. You may report concrete,
relevant improvement opportunities, but keep them separate from defects and
do not present optional improvements as blockers. Report a concrete
pre-existing or out-of-scope issue separately as a follow-up candidate.

## Report findings

For each finding, identify its location, the evidence or condition that
exposes it, and its effect on the result. State whether it violates a stated
requirement or is an implementation defect. Keep optional improvements and
follow-up candidates separate from findings.

If no findings are found, say so for the specified change set. Do not claim
that the result is defect-free.
