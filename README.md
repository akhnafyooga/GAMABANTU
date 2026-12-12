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
3. **In progress** — Verified payment unlocks the WhatsApp handoff. The tasker can submit completion proof.
4. **Completed** — The requester confirms the work, and the tasker can track earnings and payout status.

### Frontend status

The Blazor client implements the whole journey in the New Design style: near-black and off-white with one lime accent. Public pages use the landing-page navbar; signed-in screens use the app header with the Customer/Tasker Role Switcher, plus a bottom tab bar on tablets and phones. Before changing or adding screens, read [docs/04-frontend-guidelines.md](docs/04-frontend-guidelines.md) and check `/design-system` in the running app.

| Area | Routes |
| --- | --- |
| Public | `/`, `/login`, `/signup`, `/onboarding`, `/help`, `/how-payments-work` |
| Requester | `/dashboard`, `/post-task`, `/my-posts`, `/tasks/{id}` (pay, WhatsApp handoff, confirm, cancel) |
| Tasker | `/find-jobs` (search, category), `/jobs/{id}` (claim), `/my-jobs`, `/my-jobs/{id}/proof`, `/earnings` |
| Shared | `/notifications`, `/account` |

Until the client is wired to the API, `Services/Local/LocalBackend.cs` holds the data in the browser (`localStorage`) and stands in for the server. Controls labelled **Sandbox** play the other side, for example a Tasker claiming your task, Midtrans confirming a payment, or a requester confirming your work. Reset the demo data from **Account & settings**. The API already has UGM sign-in, onboarding and the task lifecycle with atomic claiming (see [docs/07-backend-build.md](docs/07-backend-build.md)); Midtrans payments, notifications reading and payouts are still to come.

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

Install the [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0) and use a browser with WebAssembly support. The first restore needs access to NuGet.org. The starter runs without a database or external credentials.

From the repository root:

```sh
dotnet restore GAMABANTU.slnx
dotnet build GAMABANTU.slnx --no-restore
```

Run the projects in separate terminals:

| Project | Command | Local URL |
| --- | --- | --- |
| [Blazor WebAssembly client](src/GAMABANTU.Client) | `dotnet run --project src/GAMABANTU.Client --launch-profile http` | [localhost:5062](http://localhost:5062/) |
| [ASP.NET Core API](src/GAMABANTU.Api) | `dotnet run --project src/GAMABANTU.Api --launch-profile http` | [localhost:5038/health](http://localhost:5038/health) |

The API uses SQLite (`src/GAMABANTU.Api/gamabantu.db`). In Development it applies migrations and seeds the demo marketplace on startup. Run the API tests with:

```sh
dotnet test --solution GAMABANTU.slnx
```

Sign-in settings:

| Setting | Purpose |
| --- | --- |
| `Auth:Google:ClientId` | OAuth client ID the client uses with Google Identity Services. `POST /api/auth/ugm` only accepts ID tokens issued for it. |
| `Auth:DevSignIn` | Enables `POST /api/auth/dev` (name and UGM email, no Google). On in Development, never mapped in Production. |
| `DataProtection:KeysPath` | Folder for the keys that encrypt session cookies. Set it to durable storage in deployment so restarts keep users signed in. |

The [build workflow](.github/workflows/build.yml) restores, builds in Release mode, and publishes both projects on pull requests and pushes to `main`.

## Implementation order

1. Establish the public layout and responsive navigation, then wire up UGM sign-in, role onboarding, and WhatsApp number capture.
2. Build task posting, search, category and price filters, listing details, and atomic claiming.
3. Connect sandbox checkout and verified payment events, then add the WhatsApp handoff, completion confirmation, and earnings views.
