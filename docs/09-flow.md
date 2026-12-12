# 09 · The flow, with a backup plan for everything

This is the source of truth for how a task moves. If another document disagrees, this one wins.

**Post → Claim → Pay → Work → Check → Done**

Three rules keep it free of dead ends:

1. At every step, **one person** has the next move.
2. Both people always have **a way out**.
3. If nobody does anything, **the clock decides**.

**Built so far:** the table in `TaskFlow.cs`, all screens and all clocks, in the API with the same table, and what happens when the API can't be reached. Still to come:

- A payment in the real Midtrans sandbox. Payments and refunds are built and tested with a stand-in.
- Support works at `/support`. The test panel can still play support, so one person can try the whole flow.

---

## 1. The whole flow

```mermaid
stateDiagram-v2
    [*] --> Open: customer posts
    Open --> Claimed: Tasker claims
    Claimed --> Open: Tasker changes
    Claimed --> Working: customer pays
    Working --> Checking: Tasker is done
    Checking --> Working: fix requested
    Checking --> Done: confirmed
    Working --> Done: customer says it is done
    Open --> Cancelled
    Claimed --> Cancelled
    Working --> Cancelled: refunded
    Working --> OnHold: problem
    Checking --> OnHold: problem
    OnHold --> Working: solved
    OnHold --> Checking: solved
    OnHold --> Done: pay the Tasker
    OnHold --> Cancelled: refunded
    Done --> [*]
    Cancelled --> [*]
```

| Step | Whose turn | Main button | Customer's way out | Tasker's way out | If nobody acts |
|---|---|---|---|---|---|
| **Open** | Any Tasker | Claim | Edit or cancel | – | Closes after the "needed by" day |
| **Claimed** | Customer | Pay | Cancel, or ask for another Tasker | Give the job back | Cancelled after 24 hours |
| **Working** | Tasker | I'm done | Ask to cancel, confirm early, or report | Can't do it (refunds the customer), or report | Refunded 3 days after the "needed by" day |
| **Checking** | Customer | Confirm | Ask for a fix, or report | Report | Confirmed after 3 days |
| **On hold** | Support | Decide | "It's solved", if they reported it | "It's solved", if they reported it | See section 4 |
| **Done** | – | Review | Post again | Withdraw | Nothing left to do |
| **Cancelled** | – | Post again | Post again | Find other jobs | Nothing left to do |

---

## 2. Small changes that close the holes

| Change | Hole it closes |
|---|---|
| New field when posting: **Needed by** (a day) | A task had no deadline, so nobody could be "late" |
| **Checking** and **On hold** become real steps | Both were hidden inside "In progress" |
| Photo **or** a short note when done | Tutoring has nothing to photograph |
| Photos on every step that needs proof (section 8) | Support had only one side's word |
| "Ask for another Tasker" before paying | The customer could only cancel everything |
| At most **3 unpaid claims** per Tasker | One person could grab every job |
| A Tasker who leaves or is replaced can't claim that task again | Endless claim and release |
| An unpaid claim **cancels** the task | Reopening it would waste the next Tasker's time too |

---

## 3. Backup plans: the transaction

### Before payment (no money has moved)

| What if… | Then |
|---|---|
| Nobody claims it | It closes after the "needed by" day. "Post again" keeps the details. |
| Two Taskers claim together | The first gets it. The other sees "Someone was faster" and other jobs. |
| The Tasker changes their mind | They give it back. It's open again for others. |
| The customer doesn't want this Tasker | "Ask for another Tasker". It's open again. |
| The customer never pays | Reminder after 12 hours, cancelled after 24. The Tasker is told. |
| The "needed by" day ends before payment | Cancelled at the end of that day, even if 24 hours aren't over |

### Payment

| What if… | Then |
|---|---|
| The 15 minutes run out | "Get a new code". Nothing was charged. |
| The customer closes the window | Pay again opens the **same** code |
| Paid, but the page doesn't move | It checks by itself. There's also an "I've paid, check now" button. |
| The Midtrans message never arrives | We ask Midtrans directly |
| Midtrans is down | "Payments are down, try again soon". The task stays claimed. |
| A payment is running when the task would close | We wait for it to finish first, 15 minutes at most. If Midtrans doesn't answer, up to an hour longer. |
| Cancel and pay at the same moment | Whichever our API records first wins. Money that comes in after a cancel is refunded. |
| The same payment is reported twice | The second one is ignored |

### After payment (money is held)

| What if… | Then |
|---|---|
| The Tasker can't do it any more | "I can't do this" refunds the customer in full |
| The customer doesn't need it any more | They ask to cancel. The Tasker agrees, or answers "I'm already done". No answer in 24 hours: refunded. |
| The Tasker arrives and nobody is there | "Nobody is here" with a photo. The customer has 30 minutes to answer, then support decides. |
| The wrong person arrives | No arrival code, so don't let them in. Report it, and the money is held. |
| The Tasker is late | The day after "needed by", the customer can choose **Refund me** or **Give more time** |
| The customer agrees to more time | They pick a later day. The clock starts again. |
| Both go quiet | Refunded 3 days after the "needed by" day |
| The work is done but the Tasker forgot to press "I'm done" | The customer can confirm early |
| The work isn't right | "Ask for a fix", once, with a message. No answer in 2 days: support steps in. |
| It's still not right after the fix | Confirm or report a problem |
| The customer asks for a fix, then wants a refund | Once the Tasker has said "I'm done", only support can refund, or the Tasker by giving up. "Refund me" and "Ask to cancel" are gone, so nobody gets free work. |
| The customer doesn't answer | Reminder after 2 days, confirmed after 3 |
| The customer regrets confirming | Confirming is final, and the button says so first. A report still reaches support, but doesn't move money. |

### Refunds and withdrawals

| What if… | Then |
|---|---|
| Paid by QRIS | Refunded through Midtrans automatically |
| Paid by bank transfer | Midtrans can't refund these. We ask for a bank account and support sends it. |
| The customer doesn't give an account | "Add your bank account" stays at the top of their home page. The money is never lost. |
| The refund fails | We try again. After 3 refusals we ask for a bank account, and it goes on the support list. |
| The Tasker has no bank account saved | Withdraw asks for it first |
| Withdraw is pressed twice | Only the first one counts |

---

## 4. When there's a problem

- Either person can report one while money is held. The task goes **On hold** and all clocks stop.
- Support picks one: **refund the customer**, **pay the Tasker**, or **continue**, and writes why. Both people read the reason.
- The person who reported can press **"It's solved"**. The task goes back to where it was, with a fresh clock.
- If support hasn't answered after 7 days:
  - The Tasker never said "I'm done": refunded automatically.
  - The Tasker said "I'm done": it moves to the top of the support list and is marked as late.

That last case is the **only** place that waits for a person. A clock can't fairly decide who is right.

Before payment there's no money to hold, so a report only goes to support, and either person can simply leave the task.

---

## 5. Backup plans: the website

**Rule:** every error says what happened and has one button that helps.

| What if… | The user sees | Way out |
|---|---|---|
| **Getting in** | | |
| Not a UGM account | "Use your UGM Google account" | Choose another account |
| Google window is closed or blocked | "Sign-in didn't finish" | Try again |
| Setup not finished | The screen where they stopped | Finish, then continue where they were |
| Student card not checked yet | "Scan your card to post or claim" | Scan it. Looking around still works. |
| Signed out in the middle of something | Sign-in, with a note | Back to the same page. A half-written post is kept. |
| **Connection** | | |
| No internet | A bar: "You're offline" | Goes away by itself. Buttons wait. |
| The API is waking up | "Starting up, a few seconds…" | Tries again by itself |
| The API is down | "We can't reach GAMABANTU" | Try again |
| Saving fails | The reason. The form keeps its text. | Try again |
| A photo fails to send | "Photo not sent" on that photo | Retry it, or send a note instead |
| **Pages** | | |
| Link to a task someone else has | "This job is taken" | Find other jobs |
| Link to a cancelled task | What happened and why | Post again, or find other jobs |
| Page doesn't exist | "Nothing here" | Home |
| The other person just changed the task | "This just changed" and the new version | Continue from there |
| A button is pressed twice | The button locks after the first press | – |
| The app crashes | "Something went wrong" | Reload. Nothing is lost, the data is on the server. |
| **Finding things** | | |
| No jobs match | "No jobs match" | Clear filters |
| No tasks yet | One sentence | Post a task, or find jobs |
| Needs help on a phone | Help link in Profile | Help page |

### If a service goes down

| Service | What still works |
|---|---|
| Midtrans | Everything except paying and refunds. Refunds wait and try again. |
| Photo storage | "I'm done" with a note |
| Chat | Everything else. Messages you typed stay in the box so you can send them again. |
| Google | People who are already signed in stay signed in |
| Database or API | Nothing. The site shows the "can't reach" page. |

---

## 6. All clocks in one place

| Clock | Length | Then |
|---|---|---|
| Payment code | 15 minutes | Get a new one |
| Unpaid claim | 24 hours, or the end of the "needed by" day | Cancelled |
| "Nobody is here" without an answer | 30 minutes | On hold |
| Cancel request without an answer | 24 hours | Refunded |
| Fix request without an answer | 2 days | On hold |
| Work not confirmed | 3 days | Confirmed, Tasker is paid |
| No "I'm done" after "needed by" | 3 days | Refunded. Doesn't run during a fix. |
| Problem not answered | 7 days | Refunded, if the Tasker never said "I'm done" |

- Clocks use Jakarta time for days, and are stored in UTC.
- Any visit by anyone runs **every** clock that is due, not only their own tasks.
- All lengths live in one file, so they can be shortened for a demo.

---

## 7. How we prove there are no holes

- The flow is **one table in code** (`TaskFlow` in `GAMABANTU.Shared`). The website and the API both read it.
- Tests check that:
  - every step can reach Done or Cancelled
  - every step has a way out for each person involved
  - every step has a clock, except the support case in section 4
  - every paid task ends with the money **either** with the Tasker **or** refunded, never both
- Each row in section 3 gets its own test.

---

## 8. Photos as proof

| When | Who adds it | What it shows | Needed? | Max |
|---|---|---|---|---|
| Posting a task | Customer | The room or the item ("before") | Optional | 3 |
| "I'm done" | Tasker | The finished work ("after") | Photo **or** note | 3 |
| "Ask for a fix" | Customer | What isn't right | Optional, message needed | 3 |
| "It's fixed" | Tasker | The fix | Photo **or** note | 3 |
| Reporting a problem | Whoever reports | The evidence | Optional, we ask for it | 3 |
| Answering a report | The other person | Their side | Optional | 3 |
| Chat, after payment | Both | Anything that needs explaining | Optional | 1 per message |
| Refund sent by hand | Support | The transfer receipt | **Needed** | 1 |

**Paying needs no photo.** Midtrans confirms it, and a screenshot can be faked.

### How it looks

- The same photo box everywhere: take a photo or choose one, see it, remove it.
- On the **Check** step, "before" and "after" sit next to each other, above the confirm button.
- Photos show the time they were sent. Tap one to see it large.
- Once sent, a photo can't be changed or deleted by either person. It's evidence.

### Who can see them

| Photo | Seen by |
|---|---|
| Task photos | Everyone who can see the task. The form says: "Don't show faces, keys or house numbers." |
| Done, fix and chat photos | The two people on the task, and support when there's a report |
| Report photos | The person who sent them, and support |
| Refund receipt | The customer, and support |

### If a photo goes wrong

| What if… | Then |
|---|---|
| It's too big | It's made smaller on the phone first |
| It isn't a photo, or the phone's format can't be read | "Use a JPG or PNG", and they choose another one |
| The connection drops | Only that photo is retried. The others and the text stay. |
| The camera isn't allowed | Choose one from the gallery |
| Photo storage is down | A note is enough. For a refund receipt, support adds it later. |
| The photo is blurry or wrong | The customer uses "Ask for a fix" |
