# 07 · Backend build: Supabase, API, Midtrans, chat

This replaces the plan in [03](03-backend-handoff.md).

```text
Browser ──► Netlify ──► Railway ──► Supabase
 (Blazor)   (files,     (.NET API)   (database, photos)
            /api proxy)     ▲
                            │ payment updates
                         Midtrans
```

The browser talks only to our API. It never talks to Supabase or holds a secret key.

---

## 1. Decisions

| Question | Choice | Why |
|---|---|---|
| How do we use Supabase? | As a PostgreSQL database and private photo storage | The API already has all the rules and the sign-in |
| Supabase Auth? | No | Google sign-in already works in the API |
| Chat? | Yes, a small one per task | See section 5 |
| Live updates? | Ask the API every few seconds | Simple, and works through the Netlify proxy |
| Real money? | No, Midtrans **sandbox** only | Holding other people's money needs legal approval |
| Withdrawals? | Simulated | Sending money out is a separate Midtrans product |
| Platform fee? | None for now | The Tasker gets the full price |

The flow, the backup plans and every time limit are in [09 · The flow](09-flow.md).

---

## 2. Database (Supabase)

### Changes (done in step 6)

- `Npgsql.EntityFrameworkCore.PostgreSQL`, matching EF Core 10, and one new migration
- Search compares lower-case text, so it works the same on PostgreSQL and SQLite
- Every date is saved as UTC
- `Database:InMemory=true` runs on SQLite in memory, without any setup
- CI runs the tests twice: on SQLite and on PostgreSQL

### Tables

| Table | Status | Change |
|---|---|---|
| Users | Have | Add year, areas, job types, card check status and date; remove the WhatsApp number |
| StudentCards | **New** | NIM (unique), photo, status, consent time, delete-after date |
| CardViews | Have | Who in support opened a card, and when |
| Blocks | Have | Who blocked whom |
| Tasks | Have | Add `ArrivalCode`, `ArrivedAt`, `NeededBy`, `ClaimedAt`, `DoneAt`, `CancelRequestedAt`, `FixRequestedAt`; new statuses `Checking` and `OnHold` |
| PastTaskers | **New** | Who left or was replaced on a task, so they can't claim it again |
| Refunds | **New** | Task, amount, how, status (waiting for bank account, on its way, sent, failed); only one per task |
| Reviews | Have | – |
| Notices | Have | – |
| Payouts | Have | One per task (unique) |
| Reports | Have | Add who resolved it, when, and the outcome |
| Checkouts | Have, unused | Add `TaskerId`, `CreatedAt`, `PaidAt`; only one pending per task |
| Messages | Have | Task, Tasker, sender, text, time, read |
| Withdrawals | Have | Who, amount, time, and the bank account as it was then |
| Photos | **New** | Owner, task, purpose (before, done, fix, report, chat, receipt), file name, time |
| DataProtectionKeys | Have | Keeps people signed in after a deploy |

### Keep it private

- Supabase can publish tables through its own web API. **Turn the Data API off**; we don't use it.
- Put our tables in their own schema, `app`, not `public`.
- Photos go in a **private** bucket called `proofs`, student cards in their own private bucket `student-cards`. Only our API reads them. See section 9.

---

## 3. API list

All paths start with `/api`. ✅ exists.

### Account

| | Endpoint | Does |
|---|---|---|
| ✅ | `POST /auth/ugm` · `POST /auth/logout` | Sign in, sign out |
| ✅ | `GET /me` · `PUT /me` | Read, change profile |
| ✅ | `PUT /me/setup` · `PUT /me/about` · `PUT /me/payout-account` | Setup steps, jobs and areas, bank |
| ✅ | `POST /me/student-card` | Send the card, get the result |
| ✅ | `POST /me/notices/{id}/read` · `POST /me/notices/read` | Bell |
| ✅ | `GET /people/{id}` | Profile and reviews, only when signed in |
| ✅ | `DELETE /me` | Delete my account. Not while a task is open, a refund is on its way, earnings are left, or support is looking at a report. Finished tasks and payments stay without the name. |
| ✅ | `POST /people/{id}/block` · `DELETE /people/{id}/block` | Block, unblock. Neither sees or claims the other's open jobs. A task they already share goes on. |

### Tasks

| | Endpoint | Does |
|---|---|---|
| ✅ | `GET /updates?task=&person=` | Everything the website shows, in one call. `task` and `person` add one that isn't in the lists, such as from a link. |
| ✅ | `GET /tasks` · `GET /tasks/{id}` | Feed with filters, one task |
| ✅ | `POST /tasks` · `PUT /tasks/{id}` | Post, edit |
| ✅ | `POST /tasks/{id}/claim` | First claim wins |
| ✅ | `POST /tasks/{id}/actions` | Every other move in the flow: cancel, give back, arrive, done, fix, confirm, report and so on. The table in `TaskFlow.cs` decides who can do what, the same one the website uses. |
| ✅ | `POST /tasks/{id}/reviews` | Stars |
| ✅ | `GET /tasks/{id}/photos/{file}` | One photo, only for people who may see it |

Photos are sent inside the action for now. Sending them one at a time (section 9) is not built yet.

### Payments

| | Endpoint | Does |
|---|---|---|
| ✅ | `POST /tasks/{id}/checkout` · `/checkout/stop` | Start a payment or return the pending one, pay another way. Without a Midtrans key it is a mock payment. |
| ✅ | `GET /tasks/{id}/checkout/{payment}` | "Paid yet?" Asks Midtrans at most every 5 seconds. |
| ✅ | `GET /pay/{payment}` · `POST /pay/{payment}` | Mock payment: what the scanned code shows, and paying it |
| ✅ | `POST /payments/webhook` | Midtrans tells us the result |

### Earnings, chat, support

| | Endpoint | Does |
|---|---|---|
| ✅ | in `GET /updates` | Earnings, notifications and refunds |
| ✅ | `POST /earnings/withdraw` | Withdraw everything that is ready. Simulated. |
| ✅ | `GET /tasks/{id}/messages` · `POST /tasks/{id}/messages` · `POST /tasks/{id}/messages/read` | Chat, only for the requester and the current Tasker |
| ✅ | `GET /support` | Everything that waits: problems, cards, refunds. All of `/support` is only for emails on the support list; everyone else gets "not found" |
| ✅ | `GET /support/tasks/{id}` · `POST /support/tasks/{id}/decide` · `POST /support/tasks/{id}/read` | Both stories, photos and chat. Refund, pay or continue, with a reason both people read. `read` is for reports without money on hold |
| ✅ | `GET /support/cards/{id}/photo` · `POST /support/cards/{id}/decide` | Student cards that didn't match. Every opening of a photo is saved in CardViews |
| ✅ | `POST /support/refunds/{id}/sent` | Bank refunds sent by hand, with the receipt. The customer sees it at `GET /refunds/{id}/receipt` |

### Test tools

With `TestTools=true` the API also has `POST /auth/dev` (sign in without Google) and `/dev/…` (pretend it's paid, support's decisions, clocks). They are never there in Production.

### Rules for every endpoint

- Error codes: `400` wrong input, `401` not signed in, `403` not allowed, `404` not found, `409` too late
- Every error has one sentence the user can read
- Limit how often one person can sign in, post, message and pay

---

## 4. Midtrans sandbox

**For now payments are a mock**, also online. No Midtrans account is needed, and no money moves.

- The QR code opens `/pay/{payment}` on any phone, without signing in. **Pay** there records the payment. Opening the page doesn't.
- **Confirm payment** under the code does the same. A Virtual Account shows an example number and the same button.
- The task moves on by itself within a few seconds.
- A QRIS refund arrives by itself. A bank transfer refund still goes through support.
- It is `Payments:Mock` in `appsettings.json`. It turns itself off as soon as there is a Midtrans server key, and everything below applies.

**Test mode** lets people try every step without getting stuck. It is `TestMode` in `appsettings.json`, it is on for now, also online, and a Midtrans server key turns it off.

- It skips: the four setup screens, the student card check, the arrival code, required photos and notes, the limit of unpaid claims, the rule against claiming a job again, and waiting for payment before sending photos in the chat.
- It keeps: logging in, only the two people on a task can act on it, only the requester can confirm and pay, nobody claims their own task, blocked people stay apart, only support sees support pages, and a withdrawal needs a bank account.
- **Turn it off before real students use the app.** Set `TestMode` to `false`.

**Demo account.** In test mode the login page has "Try the demo account". It needs no Google.

- Every visitor gets two people of their own, Dimas and Nadia, with two open tasks each. The bar at the top switches between them, on the same task.
- The "Test" links on a task also play support and the clock.
- Demo people only meet the other half of their pair. Real people never see their tasks, and support never sees their problems.
- They are deleted with everything they did after two days. At most 1000 exist at once.
- `DemoAccounts.cs`, `OldDemos.cs`. Turning test mode off closes the demo.

### How a payment goes

1. Customer presses **Pay** and picks QRIS or a bank.
2. Our API asks Midtrans for a payment that expires in 15 minutes.
3. The website shows the QR image or the account number.
4. Customer pays.
5. Midtrans calls our webhook. Our API checks the signature, asks Midtrans for the status itself, and moves the task to **Working**.
6. The website asks "paid yet?" every 3 seconds and moves on by itself.

**The browser never decides that something is paid.**

### Calls

| What | Value |
|---|---|
| Base URL | `https://api.sandbox.midtrans.com` |
| Sign-in | Basic auth: server key as the username, empty password |
| Start | `POST /v2/charge` |
| Check | `GET /v2/{order_id}/status` |
| Stop | `POST /v2/{order_id}/expire` |
| Refund | `POST /v2/{order_id}/refund` |

| Method | `payment_type` | We show |
|---|---|---|
| QRIS | `qris` | QR image from `actions` |
| BCA, BNI, BRI | `bank_transfer` | `va_numbers[0].va_number` |
| Mandiri | `echannel` | `biller_code` **and** `bill_key` (two numbers, not one) |

### Webhook rules

- Check the signature: `SHA512(order_id + status_code + gross_amount + signature key)`
- **Use the Signature Secret Key, not the server key.** Midtrans now lists them as separate keys. Doc 03 had this wrong.
- Paid means: status `settlement`, code `200`, and fraud status `accept` if it is there
- The amount and order must match our own record
- The same message can arrive twice. The second one changes nothing.
- "Paid" can arrive before "pending". Never go backwards.
- Answer within 5 seconds. Midtrans gives up at 15.

### When things go wrong

| Case | What we do |
|---|---|
| Webhook never arrives | `GET /tasks/{id}/checkout/{payment}` asks Midtrans directly. This also makes local testing work, where Midtrans can't reach us. |
| Cancel or release during a payment | Stop it at Midtrans first. If it was already paid, answer `409`. If Midtrans is down, cancel anyway: money that still comes in goes back. |
| Money arrives too late | Don't change the task. Start a refund. |
| A payment's time ran out, no news yet | The task waits up to an hour for Midtrans' answer before it closes |
| Refund a QRIS payment | Through the Midtrans refund call, always with the same refund key, so it can't go out twice |
| Midtrans is down during a refund | Try again after 1, 5, 30 minutes, then every 2 hours, when someone visits |
| Midtrans refuses a refund 3 times | Ask for a bank account. Support sends it by hand. |
| Refund a bank transfer | **Midtrans can't do this.** Support sends it back by hand. |

### Testing

Use the [Midtrans simulator](https://docs.midtrans.com/docs/testing-payment-on-sandbox). Don't scan sandbox QR codes with a real e-wallet.

---

## 5. Chat

### Do we need it?

**Yes, but small.** WhatsApp works only after payment. Before that, neither side can ask anything:

- The Tasker can't ask "which day?" after claiming
- The customer pays without agreeing on a time
- Support can't see what was agreed when there is a problem

**Chat replaces WhatsApp.** The site no longer asks for a phone number or shows one. People can still share a number in the chat after payment if they want to.

### What it does

- One chat per task and Tasker. Text up to 500 characters, with one photo if needed. Photos work once the task is paid, because a photo could show the phone number we hide in the text.
- Opens at the claim. Read-only after the task is done or cancelled.
- If a Tasker gives the job back, the next Tasker **can't** see the old messages.
- New messages count in the bell: one notification per chat until it is read.
- If the Tasker changes while the chat is open, it closes and says why.
- Checks for new messages every 5 seconds, only while the chat is open on screen.
- Photos open after payment, because a photo can hide a phone number.
- Phone numbers are hidden before payment, so the deal stays in the app. This catches the obvious cases, not every trick.

### What it doesn't do (for now)

Voice, group chats, "typing…", a separate inbox page.

---

## 6. Timeouts

Railway's free plan sleeps when nobody visits, so a background timer can't be trusted.

- Any visit by anyone runs every clock that is due.
- If nobody visits, nothing is lost: it all runs at the next visit.
- The list of clocks is in [09, section 6](09-flow.md#6-all-clocks-in-one-place).

---

## 7. Connecting the website

Built in step 6, in `Services/Http/HttpBackend.cs`. It implements every interface in `Contracts.cs`.

- The account and lists load **before** the first page shows
- Pages that open one task load it first, and only then say "not found"
- Save errors show as a toast, and the form keeps its text
- `GET /updates` every 15 seconds while the tab is visible, and every 3 seconds while a payment is open
- When the API doesn't answer: a bar on top, or a "Starting up" screen on the first load. It keeps trying by itself.
- The browser demo (`LocalBackend`) runs only on the website's own dev server, for design work

Locally, open the API's address, `http://localhost:5038`. It passes everything outside `/api` on to the website's dev server, so there is one address, like online.

---

## 8. Build order

One step at a time. Each step is built, tested, shown with screenshots, and then **waits for approval** before the next one starts.

Screens come first, in the browser demo, because they can be seen and changed cheaply. The parts behind them follow.

Every step follows the motion rules in [04, section 12](04-frontend-guidelines.md#12-motion). Step 6 also adds loading skeletons, because that is when real waiting starts.

**Screens**

| # | Step | What you will see | Done when |
|---|---|---|---|
| 1 | In-app chat, WhatsApp removed (section 5) | A chat for each task, on phone and laptop | Both sides can send and read messages; no WhatsApp left on the site |
| 2 | Step guide ([06](06-step-guide.md)) | One box that says whose turn it is | Every row in its tables is tested |
| 3 | Real map with "Use my location" (section 10) | Your place on a map, saved with the task | Works with location allowed, refused and unavailable; strangers never get the exact pin |
| 4 | The full flow ([09](09-flow.md)) | Cancel, late, fix and refund screens | Every row in 09, section 3 has a passing test |
| 5 | Onboarding and student card ([10](10-trust.md)) | The four short screens | An unchecked account can't post or claim |

**Behind the screens**

| # | Step | What you will see | Done when |
|---|---|---|---|
| 6 | PostgreSQL, then connect the website to the API | Two browsers, two accounts, one task | They see each other's changes |
| 7 | Chat and withdrawing in the API | Messages between two accounts | Strangers can't read a chat |
| 8 | Photos and login keys in Supabase (section 9), and photos in chat | Photos still there after a restart | Strangers can't open a photo |
| 9 | Midtrans payments and refunds | A sandbox payment | Paying moves the task to Working |
| 10 | Deploy ([08](08-deployment.md)) | The site online | The step 6 test passes online |

Steps 1 to 5 need no accounts. Step 6 runs on a local PostgreSQL. Real Google, Supabase and Midtrans keys are needed from step 8 on.

**Built between step 7 and 8:** support's own screens at `/support`. Put the emails in `Support:Emails`, separated by commas. Locally that is `support@ugm.ac.id`. Use at least two people, because nobody can decide about their own task, card or refund.

---

## 9. Photos

Where they're used and who sees them: [09, section 8](09-flow.md#8-photos-as-proof).

### How an upload works

1. The browser makes the photo smaller (900 px, JPEG). It already does this today.
2. It sends **one photo at a time** to `POST /photos` and gets an id back.
3. The action (post, done, fix, report, message) sends the ids with the text.

This way a failed photo is retried alone, and the form never loses its text.

### Rules

- JPEG, PNG or WebP, 5 MB at most. Checked by the file's content, not its name.
- The API saves its own clean copy, **without the hidden GPS location** phones add.
- Every view goes through `GET /photos/{id}`, which checks who is asking. There are no public links.
- A photo can be used once, only by the person who uploaded it.
- Photos that were never sent are deleted after a day.
- Evidence is kept for 90 days after the task ends, then deleted. Not while a report or refund is open.

### What changes

- Today: 2 photos, only for finished work, saved in a local folder.
- `IProofStore` becomes `IPhotoStore`, with a local folder for development and Supabase online.

### Built in step 8

- Photos are kept in Supabase as soon as `Supabase:Url` and `Supabase:ServiceKey` are set. In Production the API doesn't start without them.
- Every photo still goes through the API, at `/tasks/{id}/photos/{file}`, which checks who is asking.
- When Supabase doesn't answer, the person reads that photos don't work right now and nothing is saved.
- The login keys are in the database, so a restart doesn't sign people out.

### Built later

- The API takes the GPS location, phone model, dates and hidden thumbnails out of every photo. It refuses broken files.
- Photos are deleted 90 days after the task ends, but not while a report or refund is open. A refund receipt is deleted 90 days after the money was sent. The API looks when it starts and then every 12 hours.
- Photos taken off an open task are deleted right away. A student card is deleted right after support decides.

### Not built yet

- Sending photos one at a time before the action (`POST /photos`).

---

## 10. Map

The old map was a drawing with 10 fixed places. This replaces it with a real one.

### What it does

- **Posting:** press "Use my location" and the pin goes there. Or tap the map, or drag the pin.
- The address is filled in by itself and can be edited. A short note helps: "blue gate, 2nd floor".
- **Saved with the task**, and the last place is offered next time.
- **Find jobs:** a list or a map of open jobs, with the distance from you, if you share your location.
- **After payment:** the Tasker sees the exact pin and a button that opens directions in Google Maps.

### Who sees what

| When | Who | Sees |
|---|---|---|
| Before payment | Everyone, the Tasker too | Area name and a circle of about 300 m |
| After payment | The Tasker on this job | Exact pin, address and note |
| After the task is done | The Tasker | Area name only |

The API never sends the exact pin to anyone else. Hiding it only on the screen is not enough.

### Location rules

- Ask only when someone presses "Use my location", never when the page opens.
- Take the location once. No tracking in the background.
- A Tasker's own location stays on their phone. It is only used to work out distances.
- The "Your data" page must say all of this before the step is done.

### Backup plans

| Problem | What happens |
|---|---|
| Location refused | The map opens at UGM. Tap to place the pin. |
| Location is off by a lot | Show the circle of doubt and ask to drag the pin |
| Map doesn't load | Choose from the list of places, like today |
| Address not found | Type it. The pin still counts. |
| Pin far outside Yogyakarta | Ask to check it. The task can't be posted. |

### How

- **Leaflet** with **OpenStreetMap**: free, no key and no card. Google Maps needs a billing account.
- This adds one JavaScript library, kept in our own files.
- Location comes from the browser itself. It needs HTTPS online; localhost works too.
- Addresses come from OpenStreetMap's search (Nominatim), one request per pin, through our API once it is connected. The free servers are for light use, so check their limits before going online.
- New task fields: latitude, longitude, address, note, area name.
- The "© OpenStreetMap" credit must stay on the map.

### Built in step 3

- The website part is done. Places are saved in the browser demo.
- The rules are in `PlaceRules` (`GAMABANTU.Shared`): who sees the exact pin, the public circle, and the 25 km limit. Each row of the table above has a test.
- The circle is the middle of a fixed 400 m square. It doesn't follow the pin, so looking many times doesn't give the pin away.
- Distances on Find jobs are to that circle, not to the pin.

### In the API (step 6)

- `Place` is saved with the task. The exact pin, address and note are sent only when `PlaceRules.CanSeeExact` says yes.

### Still to do before going online

- Move the address lookup behind the API.
