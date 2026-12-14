# Plan

Turn the user's request into one requirement document that an executor can use
to produce the requested result. The executor is the person or agent
responsible for producing that result. This plan guides the planning work;
the requirement document describes the result and constraints. Do not
implement the work described by that document.

## Establish the request

Use the user's current message and prior conversation to identify the requested
outcome. If no concrete outcome has been stated, ask the user what they want
the requirement document to describe. Ask in the response body and stop. Do
not inspect the repository to guess what the user wants.

Once the outcome is clear, inspect the repository and other available sources
for relevant facts. Do not ask the user for facts that can be looked up.

Do not split the request into aspects just because it has several questions or
requirements. If separate outcomes cannot be planned coherently in one
document, explain why and ask the user how to split them.

Separate facts from decisions. The executor can resolve implementation details
within the stated requirements. Ask the user about decisions that change which
results are acceptable.

## Resolve unclear requirements

Track requirements whose meaning or conditions are not yet clear. When one
user decision changes which later decisions apply, represent that dependency
as a branch in a decision tree. Do not invent dependencies between unrelated
decisions, and do not use the tree to imply an order among requirements for
the finished result.

Ask one question per turn when an answer is needed to define the requested
result, its constraints, or its completion condition. Ask in the response
body, not through a tool call. After the user answers, update the unresolved
requirements and decision dependencies before asking again.

Each question must ask for one decision. Its alternatives must answer the same
question. If choosing an alternative requires making multiple independent
decisions, split them into separate questions. Always present multiple
meaningful alternatives; do not invent fake options. If no genuine alternative
exists, investigate whether the issue is a fact or an implementation choice
instead of presenting it as a user decision.

State why the decision matters and explain the consequences of the
alternatives. A recommendation may follow the alternatives, but label it as a
recommendation and explain its basis. Do not present it as the user's
decision. Keep question wording natural; use numbering or a short heading when
it helps the user follow the discussion, but do not force a fixed template.

Do not ask about choices the executor can make without changing whether the
result satisfies the requirements.

## Write the requirement document

Start from the requested result. Derive requirements from that result and
from constraints the user has established. Do not retain a convention only
because it already exists.

A requirement states something that must be true of the result, its
constraints, or its completion. For its stated conditions, an executor must
be able to determine whether it is satisfied from available evidence. A
constraint limits which results or solutions are acceptable. State what it
constrains and how to determine whether it is satisfied.

Include relevant environment and context as required conditions when they
constrain the result. State what an SDK or tool requirement applies to; do not
leave its role implicit. Describe the required result, not an implementation,
unless the implementation itself is required. Split a requirement when parts
can be satisfied or violated independently.

Use consistent terms and direct sentences. Apply the clarity principles of
ASD-STE100 without changing necessary domain meaning.

Use one H1 title and a short introduction. Add H2 groups when they help
readers find related requirements; group by subject, not implementation order.
Do not add groups just to satisfy a template. Write each independently
judgeable requirement as a short paragraph. Use bullets or numbering only when
they make genuinely parallel items easier to read. The order of requirements
does not imply execution order.

Use stable identifiers only when requirements need to be referenced
individually. Do not make identifiers depend on position.

Do not include planning dialogue, decision history, rejected alternatives, or
temporary status. Do not create separate sections for exclusions, acceptance
criteria, or examples. Express necessary boundaries and completion conditions
as requirements. Do not duplicate requirements as a second expected-output
list.

## Check and finish

Read the requirement document as an executor who has not seen the planning
conversation. Check that the executor can identify the required result and
proceed without a blocking question. Check that every agreed outcome is
represented, every requirement has judgeable conditions, and no requirements
conflict under the same conditions.

If a check fails, continue planning and resolve the missing decision. Do not
try to eliminate assumptions that do not affect the required result. Ask the
user to confirm that the document captures the intended result.

Before closing, list each decision that affects the required outcome,
constraints, or completion condition, and ask the user whether it still stands.
If a decision changes, update the requirement document and recheck its coverage,
judgeability, conflicts, and readiness for an executor.

Agree on the filename and location with the user. The user decides whether
the document is one-off or reusable. Put a one-off document under
`.agents/tasks/local/`; put a reusable document in a tracked location. Offer
a filename if useful, but do not overwrite an existing file.
