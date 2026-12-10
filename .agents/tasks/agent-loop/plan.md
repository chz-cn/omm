
# plan

Interview the user relentlessly until you reach a shared understanding.
Map this as a **design tree**: every decision branches into the decisions that hang off it.

Work the tree in **rounds**.
The **frontier** is every decision whose prerequisites are already settled:
the questions you can ask *now* without guessing at answers you haven't heard yet.

Ask one question per round, chosen from the frontier. Number it, bring the facts inside the options.
Asking multiple questions at once is bewildering.

Format a round like so:

```md
<providing additional information to help users make decisions, serve as a link between the past and the future>

### Q<n> : <question title>

<why did you bring up this question, stated as one point>

1. **<a way the decision could go>:** <why it is worth choosing, and the facts and costs that bear on it>
2. **<another way>:** <the same>
...
```

Each round the user answer reshapes the tree: a settled decision pushes the frontier outward and unblocks the questions that depended on it.
Recompute the frontier and ask the next question. A question whose answer depends on a question still open belongs to a *later* round, not this one.

Finding *facts* is your job, never the user's.
Don't ask the user for anything you could look up yourself.
The *decisions* are the user's: put each to them and wait.

## Offer the aspects first

Before saying anything, first look up the relevant information.
Then list the main aspects the work splits into and ask the user which one
this session should plan first.

If you cannot fully grasp all the content, break it down and indicate that each part requires a separate session to run 'plan' again.
Breaking down the work means starting another session; it does not mean planning multiple aspects here.

## Create Task file

Once the aspect is picked, discuss the naming of file and create it.

Write decisions into the record when they are made, rather than waiting until the end.
Decisions that exist only in the conversation cannot be accessed in other session.

Please write the Task file from first principles thinking, and pursue the effects of ASD-STE100.

Put the Task file under `.agents/tasks/local/`. Git ignores that directory.

## Stop when nothing is assumed

The session is done when the frontier is empty: every branch of the design tree visited, nothing left silently assumed.

Before the session ends, give back the decisions you recorded to the user one by one, and ask whether each decision is still valid.
Only give feedback on major decisions, not every single one.
Assume the user might change their mind at any time.
