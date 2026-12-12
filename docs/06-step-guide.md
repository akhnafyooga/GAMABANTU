# 06 · Step guide: where am I, what's next

One new element for every task. It answers three questions:

1. **Which step is this?**
2. **Whose turn is it?**
3. **What do I press?**

---

## What it looks like

Customer, photos have arrived:

```text
┌──────────────────────────────────────┐
│ STEP 5 OF 5 · YOUR TURN              │
│                                      │
│ Check Salsa's photos                 │
│ Happy with the work? Confirm it.     │
│                                      │
│ Before [photo]   After [photo]       │
│                                      │
│ [        It's done, confirm        ] │
│ [          Message Salsa           ] │
│                                      │
│ ●────●────●────●────◉                │
│ Post Claim Pay  Work Check           │
│                                      │
│ Next: Rp 25.000 goes to Salsa        │
└──────────────────────────────────────┘
```

Tasker, same moment:

```text
┌──────────────────────────────────────┐
│ STEP 5 OF 5 · WAITING FOR DIMAS      │
│                                      │
│ Photos sent                          │
│ Dimas is checking your work.         │
│                                      │
│ [          Message Dimas           ] │
│                                      │
│ ●────●────●────●────◉                │
│ Post Claim Pay  Work Check           │
│                                      │
│ Next: you get Rp 25.000              │
└──────────────────────────────────────┘
```

In lists, one line of text replaces the small bar:

```text
Pick up laundry from Kinanti      Rp 25.000
● Your turn: check the photos

Calculus 1 study session          Rp 120.000
○ Waiting for a Tasker
```

---

## It replaces things, it doesn't add to them

| Remove | Use instead |
|---|---|
| `TaskProgress` (bar on the task page) | Step guide |
| `StageTrack` (small bar in lists) | One-line status |
| Black action panel on the task page | Step guide, same place and style |
| Status badge next to the title | Step guide header |

- It goes **at the top**, above the details, on phones too.
- Lime stays on the one main button. "Your turn" is bold text, not a new colour.
- Both home pages get the same "Your turn" list. Today only the customer has one.

---

## The five steps

| # | Step | Finished when |
|---|---|---|
| 1 | Post | The task is in the feed |
| 2 | Claim | A Tasker takes it |
| 3 | Pay | Midtrans says the money arrived |
| 4 | Work | The Tasker presses "I'm done", with a photo or a note |
| 5 | Check | The customer confirms. The Tasker gets paid. |

---

## What each person sees

Backup plans and clocks are in [09 · The flow](09-flow.md). This is only what the box says.

### Customer

| Situation | Header | Title | Main button | Small links |
|---|---|---|---|---|
| Open | Step 2 · Waiting for a Tasker | Looking for a Tasker | – | Edit, Cancel |
| Claimed | Step 3 · **Your turn** | Pay to start the job | Pay Rp 75.000 | Another Tasker, Cancel |
| Working | Step 4 · Waiting for Raka | Raka is on it | Message Raka | It's already done, Ask to cancel, Report |
| Cancel requested | Step 4 · Waiting for Raka | You asked to cancel | Message Raka | Keep the task |
| Late | Step 4 · **Your turn** | Raka is late | Refund me | Give more time, Report |
| Fix requested | Step 4 · Waiting for Raka | Raka is fixing it | Message Raka | It's done now, Report |
| Checking | Step 5 · **Your turn** | Check Raka's work | It's done, confirm | Ask for a fix, Report |
| Done | Done | All finished | Leave a review | Post again |

### Tasker

| Situation | Header | Title | Main button | Small links |
|---|---|---|---|---|
| Open | Step 2 · Open to everyone | Want this job? | Claim · Rp 85.000 | – |
| Claimed | Step 3 · Waiting for Putri | Don't start yet | Message Putri | Give the job back |
| Working | Step 4 · **Your turn** | Do the job | I'm done | Message, I can't do this, Report |
| Fix requested | Step 4 · **Your turn** | Putri asked for a fix | It's fixed | Message, I can't do this, Report |
| Cancel requested | Step 4 · **Your turn** | Putri wants to cancel | Agree to cancel | I'm already done |
| Checking | Step 5 · Waiting for Putri | Putri is checking your work | Message Putri | Report |
| Done | Done | Rp 85.000 is yours | View earnings | Leave a review |

### Both

| Situation | Header | Title | Main button |
|---|---|---|---|
| On hold | On hold · Waiting for support | Support is checking this. The money is safe. | It's solved (only the person who reported) |
| Cancelled, no money | Cancelled | What happened and why | Post again / Find other jobs |
| Cancelled, refund | Refund on its way, or Refunded | Rp 75.000 goes back to you | Add bank account, if needed |

### Show the clock

One line under the title, only when a clock is running:

- Claimed: "Pay within 24 hours, or the task is cancelled"
- Checking: "Confirms by itself on Tuesday"
- Cancel requested: "Refunds by itself tomorrow"

---

## Built so far

Step 2 built the rows for Open, Claimed, Working, Checking, Done and Cancelled (no money).

These come in step 4, because the task can't be in them yet: Late, Fix requested, Cancel requested, On hold, refunds and all the clock lines. So do "Another Tasker", "Ask for a fix" and "I can't do this" after payment.

---

## How to build it

- **Photos:** one `PhotoPicker` (add) and one `PhotoGrid` (view), used everywhere in [09, section 8](09-flow.md#8-photos-as-proof).
- **One function decides everything:** `TaskGuide.For(task, isCustomer, otherName)` in `GAMABANTU.Shared`. It returns the step, whose turn, title, text and next line.
- `StepGuide.razor` shows the full version. `StepLine.razor` shows the one-line version.
- Pages don't write their own status text any more.
- Buttons and links come from the `TaskFlow` table ([09, section 7](09-flow.md#7-how-we-prove-there-are-no-holes)), so the box can't offer something the API refuses.
- Add one unit test for every row in the tables above.

**Done when** someone new can open any task and say whose turn it is within five seconds.
