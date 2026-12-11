# Scrapyard: how the work is divided

- **The session's main model thinks and directs.** It writes the plans, defines the
  architecture, briefs the development tasks, follows them up and reviews what comes back.
- **An Opus agent develops.** Each development task of a plan is handed to an Opus agent
  with a written brief. Findings of a review go back to that agent to fix. The main model
  does not take over the agent's work.
- **Hendrik approves each step.** A task is committed on `master` only after he has approved
  it, without attribution lines. Pushes only when he asks.

How the work is done otherwise (plans, spikes, small tasks, game APIs checked in the
decompiled game, the notes, open questions one at a time, LF line endings, C# 6) is in the
latest handoff under `docs/plans/`, in its section "How the work was done".
