---
name: into-task
description: Turn user-selected Omm slices into one or more self-contained, executable task documents.
---

# Into Task

Use this skill when the user wants selected slice memory formalized as work
for a builder. A task is an execution contract derived from the selected
source slices. It is not a transcript or a decision log.

## Select and read the sources

Use only the slices the user selected or explicitly named. Do not scan the
whole memory repository, infer a scope from nearby slices, or follow links
transitively. Read another slice only when the user selects it or a selected
slice explicitly identifies it as necessary to interpret the requested work.

If no source slices are identified, ask which slices to use. Do not decide on
the user's behalf which ideas are ready to become work.

Distinguish confirmed decisions from proposals, hypotheses, and unresolved
questions in the sources. Do not promote discussion into approval. If selected
sources conflict or leave a choice that would materially change the result,
ask the user or leave that material out of the task. Resolve ordinary facts
from the repository instead of asking the user.

## Shape the work

Produce one task for one coherent result. Split into multiple tasks only when
the work is large enough to deliver in independent, verifiable parts, or when
one part genuinely blocks another. Record only real dependencies. Do not make
a task for each implementation step, requirement, or review finding.

State the required result and constraints so a builder who has not seen the
conversation can proceed. Requirements must have conditions under which they
can be judged satisfied. Include completion conditions and relevant
environment constraints. Describe outcomes, not implementation choices,
unless a source slice makes a particular approach part of the requirement.

Preserve relationships that affect correctness, including conditions,
precedence, and dependencies between requirements. Do not rely on list order
to imply behavior or execution order.

Do not require user stories. Do not add a separate expected-output list that
duplicates requirements. Examples are optional: include one only when it
defines normative behavior, such as a required input/output pair; omit
illustrative examples that merely restate a clear requirement.

## Keep the task traceable and self-contained

Record the identifiers or links of the selected source slices in the task.
Include the relevant decisions and constraints in the task itself so the
builder does not need the original conversation or the full slice graph.
Source links provide provenance; they do not silently expand the build scope.

Use the repository's task location conventions: one-off tasks belong under
`.agents/tasks/local/`; reusable tasks belong in a tracked task location.
Do not overwrite an existing task. Choose a clear filename, and ask only if
the intended location or reuse status cannot be determined from the request.

## Check the result

Read each task as a builder who has not seen the source discussion. Confirm
that:

- the selected source meaning has not been changed or upgraded from proposal
  to decision;
- the task states a coherent result and can be executed without relying on
  hidden conversation context;
- each requirement is judgeable and requirements do not conflict under the
  same conditions;
- separate tasks are independently useful where possible, and dependencies
  are explicit where they are not.

Report the task paths and their source slices. Do not begin implementation.
