# GAMABANTU

**Help around campus, paid safely.**

GAMABANTU is a fixed-price marketplace for small everyday tasks around Universitas Gadjah Mada. A student who needs help (the requester) posts what they need and what they will pay: clean a kos room, pick up laundry, buy groceries, walk a cat. Another student (the Tasker) claims the job, does it, and sends a photo. The money is held until the requester confirms the work, so neither side has to trust a stranger with cash.

Built for the Web Application Development course, Departemen Teknik Elektro dan Teknologi Informasi, Fakultas Teknik UGM, by team Aceroth.

![GAMABANTU landing page](docs/assets/readme/landing.jpg)

## For lecturers: test it in 3 minutes

**Open [gamabantu.netlify.app/login](https://gamabantu.netlify.app/login) and press "Try the demo account".**

- No Google account, sign-up, student card or second device is needed.
- You play both people. **Dimas** and **Nadia** are yours alone, and the green bar at the top switches between them.
- No real money is used. Don't type a real bank account or other personal details.
- If the first load is slow, wait about a minute: the free server is waking up.

### The main flow

| Step | You are | What to do | What you should see |
| --- | --- | --- | --- |
| 1 | Dimas | Press **Try the demo account** | Home, with two tasks waiting for a Tasker |
| 2 | Nadia | Press **Switch to Nadia**, tap **Tasker** at the top, open **Clean my kos room**, press **Claim** | The job waits for payment |
| 3 | Dimas | Press **Switch to Dimas**, then **Pay**, **Pay** again in the window, and **Confirm payment** | Step 4 of 5, with a 4-digit arrival code |
| 4 | Dimas | Press **Message Nadia** and write something, then go back to the task (optional) | The message waits for Nadia |
| 5 | Nadia | Press **Switch to Nadia**, then **I'm done**, and **I'm done** again. A photo or note is optional | The work is sent for checking |
| 6 | Dimas | Press **Switch to Dimas**, then **It's done, confirm**, then **Yes, it's done** | The task is done and you can give stars |
| 7 | Nadia | Press **Switch to Nadia**, then **View earnings** | Rp 75.000 is ready to withdraw |

To withdraw, the app first asks where to send the money. Any made-up bank details work.

### Other things to try

| To see | Do this |
| --- | --- |
| Posting a task | As Dimas, press **Post a task**. It needs a title, a few words of detail and a place |
| A problem and support's decision | After paying, press **Report a problem**. Then open **Test** on the task and choose what support decides |
| Deadlines | Open **Test** on a task and choose "time runs out" or "the last day is over" |
| Scan to pay | In the payment window, scan the QRIS code with a phone and confirm there. This works on the live site |
| Phone layout | Open the site on a phone, or make the browser window narrow |

Each task page has a panel that says whose turn it is and what happens if nobody acts.

### What the demo skips

The live site is in **test mode** so that nobody gets stuck. The full rules are built and covered by automated tests.

| With real students | In test mode |
| --- | --- |
| A student card check before the first post or claim | Skipped |
| The Tasker types the arrival code | Can be left empty |
| A photo or a note proves the work | Optional |
| At most 3 claimed jobs waiting for payment | No limit |
| Chat photos only after payment | Any time |

Logging in, who may act on a task, who may confirm and pay, and support-only pages work the same in both.

You can also log in with a UGM Google account. The demo and real accounts never see each other's tasks, and demo data is deleted after two days.

## Team and roles

| Name | Student ID | Roles | Owns |
| --- | --- | --- | --- |
| Akhnaf Fawzan Yogatrisna | 536720 | Backend, deployment, product flow | API, database, payments, chat, photo storage, Netlify and Railway setup, the flow and trust documents |
| Akmal Rafli Fauzan | 533033 | UI/UX design, frontend | [Figma design](https://www.figma.com/design/vukHklBD9KyB6sYI8axNB5), design system, app header and navigation, illustrations and motion |

## Screenshots

| Requester home | A task in progress | Find jobs (Tasker) | Chat |
| --- | --- | --- | --- |
| ![Requester home](docs/assets/readme/dashboard.jpg) | ![A task in progress](docs/assets/readme/task.jpg) | ![Find jobs](docs/assets/readme/find-jobs.jpg) | ![Chat](docs/assets/readme/chat.jpg) |

Design prototypes in Figma: [desktop](https://www.figma.com/proto/KPJRbVHRgXNFJPGUcVcywO/Mokap--Copy-?page-id=4001%3A2279&node-id=4003-1140&starting-point-node-id=4003%3A1140) and [mobile](https://www.figma.com/proto/KPJRbVHRgXNFJPGUcVcywO/Mokap--Copy-?page-id=4001%3A2279&node-id=4003-1531&starting-point-node-id=4003%3A1531).

## Live demo

| Part | Address |
| --- | --- |
| Website | [gamabantu.netlify.app](https://gamabantu.netlify.app) |
| API health check | [gamabantu-production.up.railway.app/health](https://gamabantu-production.up.railway.app/health), which says `Healthy` |

## The problem

Students around UGM already help each other for money, mostly through WhatsApp groups and Instagram stories. It works until it doesn't:

- The requester pays first and the helper never shows up, or the helper works first and is never paid.
- There is no record of who agreed to what, so a disagreement has nowhere to go.
- Personal phone numbers end up in public groups.
- Nobody knows if the other person is really a UGM student.

## What GAMABANTU changes

| Fear | What the app does |
| --- | --- |
| "I pay and nobody comes" | The platform holds the money. If the Tasker never finishes, the requester is refunded. |
| "I work and don't get paid" | If the requester doesn't answer within 3 days of the work being sent, the Tasker is paid. |
| "Is this person really from UGM?" | UGM Google sign-in only, plus a student card check before the first post or claim. |
| "Did the right person come?" | A 4-digit arrival code that the requester gives the Tasker in person. |
| "We disagree" | Either side can report a problem. Support sees both stories, the photos and the chat, then refunds, pays or lets the job continue. |
| "My number is everywhere" | Chat happens in the app, so nobody has to share a phone number. |

Every step, its deadline and its way out is written down in [docs/09-flow.md](docs/09-flow.md).

## How it works

```
                 Browser (Blazor WebAssembly)
                            |
                            v
      Netlify: static website, passes /api/* to Railway
                            |
                            v
        Railway: ASP.NET Core API (.NET 10, Docker)
          |                 |                    |
          v                 v                    v
   Supabase Postgres   Supabase Storage    Google Identity
   (EF Core)           (private buckets:   (UGM accounts only)
                        proofs,
                        student-cards)
```

Because the browser only ever talks to the Netlify address, the sign-in cookie just works and no CORS setup is needed.

### Task lifecycle

| Step | Whose turn | Main button | If nobody acts |
| --- | --- | --- | --- |
| Open | Any Tasker | Claim | Closes after the "needed by" day |
| Claimed | Requester | Pay | Cancelled after 24 hours |
| Working | Tasker | I'm done | Refunded 3 days after the "needed by" day |
| Checking | Requester | Confirm | Confirmed after 3 days |
| On hold | Support | Decide | Support decides |
| Done | Both | Review | Nothing left to do |
| Cancelled | Both | Post again | Nothing left to do |

## What is real

| Part | Status |
| --- | --- |
| Sign-in with Google, UGM accounts only | Real |
| Posting, claiming, the full task flow and deadlines | Real, stored in PostgreSQL |
| Chat with photos | Real |
| Photos | Real, in private Supabase buckets. Hidden location data is removed before saving |
| Student card check | Built. Support checks a card that doesn't match. Skipped in test mode |
| Payments and refunds | **Mock.** No money moves. A Midtrans sandbox integration is built and can be switched on with keys |
| Withdrawing earnings | Recorded, but no real bank transfer |
| Support screens | Real, only for emails on the `Support:Emails` list |
| Delete account, block a person | Real |

## Deploy

Full guide: [docs/08-deployment.md](docs/08-deployment.md).

| Part | Service | Config in this repo |
| --- | --- | --- |
| Website | Netlify | [netlify.toml](netlify.toml), [scripts/netlify-build.sh](scripts/netlify-build.sh) |
| API | Railway | [Dockerfile](Dockerfile), [railway.json](railway.json) (health check on `/health`) |
| Database and photos | Supabase | Session pooler on port 5432 |
| Sign-in | Google Cloud | OAuth client ID with the Netlify address as an authorised origin |

### Order

1. **Supabase.** Create the project and the private `proofs` and `student-cards` buckets.
2. **Railway.** Deploy from this repo, set the variables below, then open `/health`. It should say `Healthy`.
3. **Netlify.** Deploy from this repo with `API_URL` set to the Railway address. Keep the site public.
4. **Google Cloud.** Add the Netlify address as an authorised JavaScript origin.

### Railway variables

| Name | Value | Secret |
| --- | --- | --- |
| `ConnectionStrings__Default` | `Host=...;Port=5432;Database=postgres;Username=postgres....;Password=...;SSL Mode=Require;Maximum Pool Size=10` | Yes |
| `Auth__Google__ClientId` | From Google Cloud | No |
| `Supabase__Url` | `https://....supabase.co` | No |
| `Supabase__ServiceKey` | Secret key from Supabase | Yes |
| `Support__Emails` | Emails that can resolve reports | No |
| `TestMode` | Leave unset while the project is being marked. `false` before real use | No |

Netlify only needs `API_URL`. Railway sets `PORT` by itself.

### Production checklist

- [ ] `TestTools` and `Database__InMemory` are **not** set on Railway.
- [ ] `TestMode` is `false` before real students use the app. This also closes the demo account.
- [ ] Secrets live only in Railway variables. Never in the repo, in Netlify, or in a chat.
- [ ] The connection string uses port 5432 (not 6543) and `Maximum Pool Size=10`.
- [ ] `/health` says `Healthy` and the Netlify site loads the login page without a Netlify sign-in.

### Free plan limits

| Service | Limit | What to do |
| --- | --- | --- |
| Railway | Monthly usage credit, and it may sleep when quiet | The first visit is slow. The website retries by itself |
| Netlify | A monthly allowance of builds | Don't deploy more than needed |
| Supabase | Pauses after about 7 quiet days | Open the app a few days before marking |

## Run it locally

Install the [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0). From the repository root:

```sh
dotnet restore GAMABANTU.slnx
dotnet build GAMABANTU.slnx --no-restore
```

Run both projects, each in its own terminal, then open [localhost:5038](http://localhost:5038/):

```sh
dotnet run --project src/GAMABANTU.Api --launch-profile http
dotnet run --project src/GAMABANTU.Client --launch-profile http
```

| Option | How |
| --- | --- |
| PostgreSQL | The API expects it on `127.0.0.1:5433` (see `appsettings.Development.json`). It creates the tables and demo data on first start |
| No PostgreSQL | Set `Database__InMemory=true`. Everything works, but the data is gone when the API stops |
| Two accounts in one browser | Use the demo account, or `localhost:5038` for one and `127.0.0.1:5038` for the other |
| Design work without the API | Open the client's own address, [localhost:5062](http://localhost:5062/) |
| Photos | Without `Supabase:Url` and `Supabase:ServiceKey`, photos go to a folder on your computer |

## Tests and CI

```sh
dotnet test --solution GAMABANTU.slnx
```

251 tests cover accounts, the task flow and its deadlines, test mode, the demo account, chat, payments, earnings, blocking, account deletion and photo storage. They run on SQLite in memory. Set `TEST_POSTGRES` to a connection string without a database name to run them on PostgreSQL.

The [build workflow](.github/workflows/build.yml) runs on every pull request and on pushes to `development` and `main`. It builds in Release mode, runs the tests on SQLite and PostgreSQL 17, builds the website the way Netlify does, and starts the API container the way Railway does.

## Repository layout

```
src/
  GAMABANTU.Client/   Blazor WebAssembly website (pages, components, services)
  GAMABANTU.Api/      ASP.NET Core API (endpoints, flow rules, payments, storage)
  GAMABANTU.Shared/   Types shared by both
tests/
  GAMABANTU.Api.Tests/
docs/                 Design, flow, trust, backend and deployment documents
scripts/              Netlify build script
Dockerfile            API image for Railway
netlify.toml          Website build for Netlify
railway.json          Railway settings and health check
```

## Docs

| Read | For |
| --- | --- |
| [09 The flow](docs/09-flow.md) | Every step of a task, with a backup plan for each problem |
| [10 Trust](docs/10-trust.md) | Fears of both sides, sign-in, student card, onboarding |
| [08 Deployment](docs/08-deployment.md) | Netlify, Railway, Supabase and Google setup |
| [07 Backend build](docs/07-backend-build.md) | API list, payments, chat, photos, support, test mode |
| [06 Step guide](docs/06-step-guide.md) | The "whose turn" panel on every task |
| [05 Current state](docs/05-current-state.md) | What works and what is still missing |
| [02 Architecture](docs/02-architecture.md) | How the code is organised |
| [04 Frontend guidelines](docs/04-frontend-guidelines.md) | Colours, components and rules for new screens (see `/design-system` in the running app) |
