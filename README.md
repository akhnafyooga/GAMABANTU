# GAMABANTU

**Help around campus, paid safely.**

GAMABANTU is a fixed-price marketplace for everyday tasks around Universitas Gadjah Mada. Requesters can post jobs such as cleaning a kos room or picking up laundry. Taskers can browse nearby jobs, claim one, and track their work and earnings.

[Desktop prototype](https://www.figma.com/proto/KPJRbVHRgXNFJPGUcVcywO/Mokap--Copy-?page-id=4001%3A2279&node-id=4003-1140&starting-point-node-id=4003%3A1140) · [Mobile prototype](https://www.figma.com/proto/KPJRbVHRgXNFJPGUcVcywO/Mokap--Copy-?page-id=4001%3A2279&node-id=4003-1531&starting-point-node-id=4003%3A1531)

## Explore the prototype

Both flows start on the **New Design** landing page. Desktop uses dropdown navigation. Mobile groups role actions in a compact menu and uses a separate category picker.

| Journey | What to explore |
| --- | --- |
| Public and onboarding | Explore the landing page and walkthrough, open **Panduan** for payment and help, then follow **Masuk** through login, signup, and onboarding. |
| Minta bantuan · Requester | Browse categories, create a fixed-price task, track it in **Permintaanku**, and follow the payment and completion screens. |
| Bantu orang · Tasker | Search for jobs, filter by category or price, open a listing, and explore claiming, active jobs, photo proof, and **Penghasilan**. |
| Shared navigation | Review the role menus, **Kabar** notifications, profile and settings, and help. |

Search for laundry, filter to cleaning, or try the Rp 50.000 price cap to see how the designs handle filtered and empty results. Listings cover cleaning, pet care, delivery, tutoring, and other services.

### Planned task lifecycle

1. **Open** — The requester posts a task with a fixed IDR price. The first successful claim reserves it for one tasker.
2. **Awaiting payment** — The requester starts checkout in the Midtrans sandbox. The payment flow shows pending and verified states.
3. **In progress** — The Tasker does the job and sends a photo or a note.
4. **Completed** — The requester confirms the work, and the tasker can track earnings and payout status.

### Frontend status

The Blazor client implements the whole journey in the New Design style: near-black and off-white with one lime accent. Public pages use the landing-page navbar; signed-in screens use the app header with the Customer/Tasker Role Switcher, plus a bottom tab bar on tablets and phones. Before changing or adding screens, read [docs/04-frontend-guidelines.md](docs/04-frontend-guidelines.md) and check `/design-system` in the running app.

| Area | Routes |
| --- | --- |
| Public | `/`, `/login`, `/signup`, `/onboarding`, `/help`, `/how-payments-work` |
| Requester | `/dashboard`, `/post-task`, `/my-posts`, `/tasks/{id}` (pay, check the work, confirm, cancel) |
| Tasker | `/find-jobs` (search, category), `/jobs/{id}` (claim), `/my-jobs`, `/my-jobs/{id}/proof`, `/earnings` |
| Shared | `/notifications`, `/account` |

The website gets its data from the API. Two people on two devices see each other's changes within 15 seconds. Buttons labelled **Test** pretend what a test can't wait for: a payment, a decision from support, or a deadline. Payments and withdrawals are test only (see [docs/07-backend-build.md](docs/07-backend-build.md)).

## Project documents

| Read | For |
| --- | --- |
| [05 · Current state](docs/05-current-state.md) | What works and what is missing |
| [09 · The flow](docs/09-flow.md) | Every step of a task, with a backup plan for each problem |
| [10 · Trust](docs/10-trust.md) | Fears of both sides, sign-in, student card, onboarding |
| [06 · Step guide](docs/06-step-guide.md) | The "whose turn is it" element on every task |
| [07 · Backend build](docs/07-backend-build.md) | Supabase, API list, Midtrans sandbox, chat, build order |
| [08 · Deployment](docs/08-deployment.md) | Netlify, Railway and Supabase setup |
| [02 · Architecture](docs/02-architecture.md) · [04 · Frontend guidelines](docs/04-frontend-guidelines.md) | How the code is organised, how to build screens |

## Build and run

Install the [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0) and use a browser with WebAssembly support. The first restore needs access to NuGet.org. You also need PostgreSQL, or use the in-memory option below.

From the repository root:

```sh
dotnet restore GAMABANTU.slnx
dotnet build GAMABANTU.slnx --no-restore
```

Run both projects, each in its own terminal, and open **[localhost:5038](http://localhost:5038/)**:

| Project | Command |
| --- | --- |
| [Blazor WebAssembly client](src/GAMABANTU.Client) | `dotnet run --project src/GAMABANTU.Client --launch-profile http` |
| [ASP.NET Core API](src/GAMABANTU.Api) | `dotnet run --project src/GAMABANTU.Api --launch-profile http` |

To test with two accounts in one browser, use `localhost:5038` for one and `127.0.0.1:5038` for the other. Demo students include `dimas.pratama@mail.ugm.ac.id` and `nadia.putri@mail.ugm.ac.id`; any password of 8 characters works in the test version. The client's own address, [localhost:5062](http://localhost:5062/), runs a demo without the API, for design work.

The API expects PostgreSQL on `127.0.0.1:5433` (see `appsettings.Development.json`; change it with `ConnectionStrings__Default`). It creates the tables and the demo data on its first start. Without PostgreSQL, set `Database__InMemory=true`: everything works, but the data is gone when the API stops.

Run the API tests with:

```sh
dotnet test --solution GAMABANTU.slnx
```

They use SQLite in memory. Set `TEST_POSTGRES` to a connection string without a database name to run them on PostgreSQL.

Sign-in settings:

| Setting | Purpose |
| --- | --- |
| `Auth:Google:ClientId` | OAuth client ID the client uses with Google Identity Services. `POST /api/auth/ugm` only accepts ID tokens issued for it. |
| `TestTools` | Sign in without Google (`POST /api/auth/dev`), test payments and the **Test** buttons. On in Development, never in Production. |
| `ConnectionStrings:Default` | PostgreSQL connection. Keep the password out of the repository. |
| `Supabase:Url`, `Supabase:ServiceKey` | Where photos are kept. Without them, photos go to a folder on your computer. Needed in Production. The key is secret: see [08](docs/08-deployment.md#supabase-on-your-own-computer). |

The [build workflow](.github/workflows/build.yml) restores, builds in Release mode, and publishes both projects on pull requests and on pushes to `development` and `main`, and runs the tests on SQLite and PostgreSQL.

## Implementation order

1. Establish the public layout and responsive navigation, then wire up UGM sign-in, and onboarding with the student card.
2. Build task posting, search, category and price filters, listing details, and atomic claiming.
3. Connect sandbox checkout and verified payment events, then add completion confirmation, and earnings views.
