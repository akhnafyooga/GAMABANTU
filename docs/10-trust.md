# 10 · Trust: would you use this app?

Written as a nervous customer and a nervous Tasker. Checked against the code on 12 December 2026.

**Short answer**

| Question | Today | With the plan |
|---|---|---|
| Can a customer trust the **money** part? | No, it's a demo | Yes, see [09](09-flow.md) |
| Can a customer trust the **Tasker**? | No | Mostly, with the checks below |
| Can a Tasker trust the **customer**? | No | Mostly, with the checks below |
| Can we log in with **Google UGM accounts**? | API is ready, website isn't connected | Yes |
| Can we log in with the **real UGM SSO**? | No | Only if UGM approves |
| Is **onboarding** enough? | No | Yes, see section 5 |

No app can promise that nobody steals or lies. We can make sure that **we know who everyone is, the money waits, and there is proof.**

---

## 1. The customer's fears

> "A stranger is coming to my kos. Who is this?"

| Fear | Today | What we add |
|---|---|---|
| Is this really a student? | Every profile says "Verified UGM account". It's fixed text, not a check. | **Student card checked** badge, only after a real check |
| I know nothing about them | Name and stars. Faculty is never filled in. | Faculty, year, tasks done, no-shows |
| I don't feel safe with this person | I can only cancel everything | See who claimed **before paying**, and ask for another Tasker |
| Someone else shows up | Nothing | **Arrival code** (section 3) |
| I pay and they disappear | Money stuck | Refund, see [09](09-flow.md) |
| They say it's done, but it isn't | I can confirm without seeing photos | Photos above the confirm button |
| They steal or break something | Nothing | We know their checked identity, plus photos and chat. **We don't pay for damage**, and say so. |
| They keep texting me afterwards | They keep my WhatsApp number forever | Chat in the app. Nobody sees my number. |
| Nobody knows they're in my room | Nothing | **Share this job**: sends a friend the name, time and place |
| Who holds my money? | It says "escrow" | Say clearly that payments are in **test mode** |

---

## 2. The Tasker's fears

> "I cycle 20 minutes, do the work, and then nothing."

| Fear | Today | What we add |
|---|---|---|
| Is this customer real? | Any UGM email can post | The same student card check for customers |
| I work and don't get paid | I only start after payment, but it can wait forever | Paid automatically after 3 days |
| They say "not good" to get free work | Nothing protects me | My photos, one fix only, then support decides |
| Nobody's there when I arrive | Nothing | Arrival code, or "Nobody is here" with a photo |
| The job is bigger than described | I can only refuse | "This isn't what was posted" in the report, with the original post and its photos |
| I'm carrying something illegal | Nothing | The customer must say what's inside. No sealed mystery packages. |
| I have to buy things with my own money | One demo task even asks for this | Shopping money is **part of the price**, so it's already held |
| The place isn't safe | I only see a campus spot | Exact place after payment, share with a friend, leave without a penalty if unsafe |
| They take revenge with one star | Nothing | Both reviews stay hidden until both are written, or 7 days pass |
| This customer always cancels | I can't see it | "Pays quickly" and "Cancelled 3 of 10" on their profile |

---

## 3. Seven small things that fix most of it

Kept simple on purpose. None of them needs a new page in the menu.

1. **Student card check** for both sides, before the first post or the first claim. Looking around stays free.
2. **Trust line** under every name: `UGM card checked · Teknik 2023 · 12 tasks done`. New people get "New here", not an empty space. "0 no-shows" joins it when the server has real history to count.
3. **Arrival code.** The customer sees 4 digits after paying. The Tasker types them in when they meet.
   - It proves the right person came, and when.
   - No code, no problem: for online or drop-off jobs it's skipped.
   - Customer isn't there: the Tasker presses "Nobody is here" and adds a photo. The customer gets 30 minutes to answer, then support decides.
4. **Start small.** The first 3 tasks of a new account are at most Rp 200.000.
5. **Share this job** with a friend, and **Block this person**.
6. **Fair reviews.** Both are shown together.
7. **A short list of what isn't allowed:** sealed packages, graded assignments, alcohol, medicine, cash handling, anything illegal.

**Fixed:** `GET /people/{id}` now needs sign-in. In the website, visitors see open jobs without names or photos. The API doesn't send them to visitors either.

---

## 4. Sign-in and the student card

### Is UGM sign-in possible?

**Google with a UGM account: yes. Use this.**

- UGM email runs on Google, so every student already has one.
- It needs no permission from UGM to start. Try it with one real student account early: the UGM admin **can** block outside apps.
- The API checks both the email ending and Google's `hd` field. Google says the ending alone isn't enough.
- UGM email keeps working for up to a year after graduation. So email alone means "has been at UGM", not "is a student now".

**The real UGM SSO (sso.ugm.ac.id): not now.**

- It exists and uses a system called CAS, but our web address must be registered there first.
- That needs approval from UGM's IT office (DTI). Plan on a letter, a wait, and maybe a no.
- If UGM says yes later, it's one more button. Nothing else changes.
- The landing page says "UGM SSO" today. Change it to **"UGM Google account"**, because that's what it is.

### The student card (KTM) scanner

**Yes, it's worth it.** It gives us the faculty and year, and shows who still has a card.

How it goes:

1. Point the camera at the card, or choose a photo. Cover the bank card number.
2. The app reads the name and NIM **on the phone**. The photo isn't sent to any reading service.
3. The user checks the result and fixes mistakes.
4. Name, NIM, faculty and year go into the profile.

| Shown to others | Only for us |
|---|---|
| Name, faculty, year, "UGM card checked" | NIM, card photo |

The profile picture is the user's own choice, never the photo on the card.

**What a scan can't do:** prove the card is real. Someone can photograph a friend's card. So we also check:

- The name matches the Google name
- The NIM looks right, and its faculty code fits
- One NIM, one account
- Anything that doesn't match goes to support, who looks at the photo

| What if… | Then |
|---|---|
| The card can't be read | Type the NIM and name. Support checks the photo. |
| The camera doesn't work | Choose a photo |
| The card is lost, or not printed yet | Upload the registration proof |
| Lecturers and staff | Staff card, checked by support |
| Waiting for support | Looking around still works. An answer within 1 day, shown on the home page. |
| Support says no | The reason, and "Try again" |
| The NIM is already used | Support sorts it out. Nobody is locked out automatically. |

### Saving the card photo

You asked to keep it. We can, but it's the **most dangerous thing we'd store**: a name, face and NIM together. UGM issues these cards with partner banks, so some may also show a bank card number.

So:

- Ask first, with a clear yes, and say why. Indonesia's data protection law (UU PDP) requires clear consent for a stated purpose, and deletion when the time is up.
- Its own private storage, separate from job photos
- Only support can open it, and every opening is recorded
- Never shown to other users, never in an email or a log
- **Deleted as soon as the check is done.** If everything matches, that's right away. If support has to look, it's when they answer. We keep the name, NIM and the date it was checked. That's enough to know who someone is if there's a problem.

**Still needed:** collect 3 to 5 real cards from the team, with the numbers covered. The design differs per bank, and reading is only tested with cards we drew ourselves.

---

## 5. Onboarding

### Before: not enough

It asked for a WhatsApp number and "Get help / Find work / Both". That's all.

- Faculty stayed "UGM student" for everyone
- It never asked what you can do or where you are
- It never explained that money is held, which is the whole point of the app

### New: four short screens

**Built (in the demo):** all four screens, the card check, support's yes and no as test buttons, the gate on posting and claiming, the trust line, and "For you" in the job list. The rules are in `StudentCards.cs`, the reader is in `wwwroot/js/card.js`.

The API has the same gate, and one NIM works for one account only. The name and NIM are read on the phone, so the API can't check them against the photo. Still to come: private storage for photos that support has to see (step 8). Start small, Share this job, Block and fair reviews don't have a step in [07](07-backend-build.md) yet.

| # | Screen | We ask | Why |
|---|---|---|---|
| 1 | **Sign in** | UGM Google account | Name and email |
| 2 | **Student card** | Scan or photo. "Later" is allowed. | Trust line on the profile |
| 3 | **About you** | Get help, find work, or both. Taskers: which jobs, which areas. | Right home page, "For you" jobs, useful notifications |
| 4 | **How it works** | Nothing. Three cards, different for each role. | So the first task isn't scary |

We no longer ask for a WhatsApp number. People use the chat in the app.

**The three cards**

| Customer | Tasker |
|---|---|
| 1. Post a task. It's free until someone claims it. | 1. Claim a job. First one gets it. |
| 2. Pay. We hold the money, the Tasker doesn't have it yet. | 2. Wait for "Paid". Never start before that. |
| 3. Check the photos, then confirm. Only then they're paid. | 3. Send photos. You're paid when they confirm, or after 3 days. |

- The cards stay in Help.
- After that, the [step guide](06-step-guide.md) explains each step while it happens. No long tour.
- If someone closes the app halfway, they continue on the same screen.

---

## 6. Promises we make but don't keep

These are in the app now and aren't true. Fix them before real people use it.

| Where | It says | Truth |
|---|---|---|
| Profile | "Verified UGM account" on everyone | Nothing is checked |
| Privacy | We get your faculty from sign-in | Google doesn't give us that |
| Privacy | Delete your account in settings | That button doesn't exist |
| Privacy | "Canteen admin" can see payments | Left over from another project |
| Terms and Help | Support reviews messages and refunds you | There's no support tool yet |
| Help | Email support@gamabantu.id | Check that this inbox exists |

Deleting an account is part of the plan now: not while a task is open, and payment records stay without the name.
