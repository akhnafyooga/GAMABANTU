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
│ STEP 4 OF 5 · YOUR TURN              │
│                                      │
│ Check Salsa's photos                 │
│ Happy with the work? Confirm it.     │
│                                      │
│ [photo 1]  [photo 2]                 │
│                                      │
│ [        It's done, confirm        ] │
│ [          Message Salsa           ] │
│                                      │
│ ●────●────●────◉────○                │
│ Post Claim Pay  Work Confirm         │
│                                      │
│ Next: Rp 25.000 goes to Salsa        │
└──────────────────────────────────────┘
```

Tasker, same moment:

```text
┌──────────────────────────────────────┐
│ STEP 4 OF 5 · WAITING FOR DIMAS      │
│                                      │
│ Photos sent                          │
│ Dimas is checking your work.         │
│                                      │
│ [          Message Dimas           ] │
│                                      │
│ ●────●────●────◉────○                │
│ Post Claim Pay  Work Confirm         │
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
| 4 | Work | The Tasker sends photos and the customer has checked them |
| 5 | Confirm | The money goes to the Tasker |

The customer's confirm button finishes steps 4 and 5 together.

---

## What each person sees

### Customer

| Situation | Header | Title | Main button | Next |
|---|---|---|---|---|
| Open | Step 2 · Waiting for a Tasker | Looking for a Tasker | – | You pay after someone claims it |
| Claimed | Step 3 · **Your turn** | Pay to start the job | Pay Rp 75.000 | Raka starts the work |
| Paid | Step 4 · Waiting for Raka | Raka is on it | Message Raka | Raka sends photos |
| Photos sent | Step 4 · **Your turn** | Check Raka's photos | It's done, confirm | The money goes to Raka |
| Done | Done | All finished | Leave a review | – |

### Tasker

| Situation | Header | Title | Main button | Next |
|---|---|---|---|---|
| Open | Step 2 · Open to everyone | Want this job? | Claim · Rp 85.000 | Putri pays |
| Claimed | Step 3 · Waiting for Putri | Don't start yet | Message Putri | You start after the payment |
| Paid | Step 4 · **Your turn** | Do the job, then send photos | Send photos | Putri checks them |
| Photos sent | Step 4 · Waiting for Putri | Photos sent | Message Putri | You get Rp 85.000 |
| Done | Done | Rp 85.000 is yours | View earnings | – |

### Both

| Situation | Header | Title |
|---|---|---|
| Problem reported | On hold | Support is checking this. The money is safe. |
| Cancelled | Cancelled | This task was cancelled, with the reason |

If a job is finished but the Tasker can't send photos, the customer can still confirm from a small text link: "It's already done".

### Deadlines

Show the time left where a timeout exists:

- Claimed: "Pay within 24 hours or the task reopens"
- Photos sent: "Confirms by itself in 3 days"

---

## How to build it

- **One function decides everything:** `TaskGuide.For(task, isCustomer, otherName)` in `GAMABANTU.Shared`. It returns the step, whose turn, title, text and next line.
- `StepGuide.razor` shows the full version. `StepLine.razor` shows the one-line version.
- Pages don't write their own status text any more.
- Add one unit test for every row in the tables above.

**Done when** someone new can open any task and say whose turn it is within five seconds.
