# 05 · Current state: what is missing

> **This is how things were before step 1.** Since step 6 the website runs on the API and PostgreSQL, with the full flow. What is left is in [07, section 8](07-backend-build.md#8-build-order).

Checked on 12 December 2026, on `main` at `782b333`. The build passed and all 42 API tests passed.

**In one line:** the website and the API both worked, but they were not connected. The website still ran on fake data saved in the browser.

| Part | Works today | Biggest gap |
|---|---|---|
| Flow and integration | Full flow from post to review, in the sandbox | Website never calls the API |
| Frontend | All screens exist and look consistent | The app doesn't say whose turn it is |
| Backend | Sign-in, tasks, proof photos, reviews, reports | No payments, earnings, notifications or chat |

What to do about it:

- [09 · The flow](09-flow.md): every step, every backup plan
- [10 · Trust](10-trust.md): what scares customers and Taskers, and the fixes
- [06 · Step guide](06-step-guide.md): the new "where am I, what's next" element
- [07 · Backend build](07-backend-build.md): database, API, Midtrans, chat
- [08 · Deployment](08-deployment.md): Netlify, Railway, Supabase

---

## 1. Flow and integration

### The flow has dead ends

| Where | What goes wrong today |
|---|---|
| Open | No deadline. A task can stay open forever. |
| Claimed, not paid | Waits forever. The Tasker is stuck. |
| Paid | Nobody can cancel. A missing Tasker keeps the money stuck. |
| Photos sent, customer goes quiet | The Tasker never gets paid |
| Problem reported | Nobody can resolve it |
| Customer cancels after a claim | The Tasker's notification opens "not found" |
| Payment window closed, then reopened | Starts a second payment |
| Payment arrives after a cancel | No rule for it |

**Every one of these has a fix in [09 · The flow](09-flow.md).**

### The website and the API don't fit together yet

| Topic | Website today | What the API needs |
|---|---|---|
| Data source | `LocalBackend` (browser storage) | HTTP services behind the same interfaces |
| Sign-in | Any password works; "Google" always signs in as Dimas | A real Google ID token |
| Who am I | Fixed id `"me"` | The real user id |
| Opening a link | Reads memory at once; nothing there means "not found" | Load first, then decide |
| People | Looks up names from memory | Names and ratings sent with each task |
| Errors | Pages assume every save works | Show the API's message, keep the form filled in |
| Time | Compares with local time | UTC. Without a fix, a new post shows "7 h ago" |
| Claimed by someone else | Shows "No longer available" | API answers 404, so the page must handle that |

---

## 2. Frontend

Tested in the browser at phone (375 × 812) and laptop (1366 × 900) size.

### Good already

- One action panel per task, in black, easy to find
- No sideways scrolling on the phone screens checked
- The dashboard has "Needs your attention" for customers

### Hard to follow

1. **It doesn't say whose turn it is.** "In progress" looks the same before and after the photos arrive.
2. **The panel gives old news.** When photos are waiting, it says "Payment received", not "Check the photos".
3. **The progress bar is too low on phones.** It starts at 865 px on an 812 px screen. The photos start at 1136 px, but the confirm button is at 476 px. You can release the money without seeing the photos.
4. **Two progress bars disagree.** The same unpaid task shows "Awaiting payment" as step 2 on its page, and "Paid" as the next step in lists.
5. **The small bar in lists has no words.** You have to guess what it means.
6. **Three words for one person.** The app says "Customer", "Requester" and "Post a Task". Pick **Customer** and **Tasker**.
7. **Taskers have no "Needs your attention".** They only find out about a payment from the bell.
8. **No Help link on phones** once you are signed in.

### Must go before launch

- The password fields, and the separate sign-up page. Google creates the account.
- The "Sandbox" buttons
- The fake QR code (it is a random pattern)
- "Your data is saved in this browser" in the error bar

**The fix for 1–5 and 7 is one element, not more pages:** the [step guide](06-step-guide.md).

---

## 3. Backend

### Done

- Google token check, UGM-only, session cookie
- Onboarding, profile, payout account
- Post, edit, cancel, claim, release, proof photos, confirm, review, report
- First claim wins, even when several people claim at once (tested)
- WhatsApp number hidden until payment

### Missing

| Area | Missing |
|---|---|
| Payments | Checkout, status, Midtrans webhook, refund |
| Earnings | List and withdraw |
| Notifications | They are saved, but nothing can read them |
| Photos | Only for finished work. None on tasks, fixes or reports. |
| Chat | Nothing yet |
| Support | No way to see or resolve a report |
| Timeouts | Unpaid claims, unconfirmed jobs |
| Safety | No rate limits, no shared error handling |

### Will break when we move to Supabase

| Today (SQLite) | On PostgreSQL |
|---|---|
| 3 migrations written for SQLite | Must be generated again |
| Search ignores upper and lower case | `LIKE` becomes case-sensitive; use `ILIKE` |
| Dates without a time zone are accepted | Npgsql refuses them; demo data needs UTC dates |

### Will break on Railway

| Today | Problem |
|---|---|
| Photos saved in a local folder | Lost on every deploy |
| Login keys saved on the server's disk | Everyone is signed out on every deploy |
| Fixed port | Railway chooses the port (`PORT`) |

### Small things

- The build warns about two packages with known security problems: `Microsoft.Extensions.Validation` 10.0.15 and `Microsoft.Bcl.Cryptography` 10.0.2. Update them.
- Notification settings are saved but ignored when notifications are created.
- "New jobs nearby" is a setting with nothing behind it. Setup now asks for job types and areas ([10](10-trust.md)), so the API can use them in step 7.
