# 02 · Architecture

## Projects

```
GAMABANTU.slnx
├─ src/GAMABANTU.Shared   Domain contracts and rules, shared by client and API
│   ├─ Domain.cs          TaskItem, Person, UserAccount, Review, CheckoutSession, PayoutAccount, Notice …
│   ├─ TaskRules.cs       Lifecycle guards (CanEdit, CanCancel, CanRelease, CanPay, ContactUnlocked, CanReview …)
│   ├─ Catalog.cs         Categories, campus spots, price presets, banks, checkout window
│   ├─ Validation.cs      UGM email, password, WhatsApp, bank account, safe return URLs
│   └─ Format.cs          Rupiah, relative time, status labels
├─ src/GAMABANTU.Client   Blazor WebAssembly app
│   ├─ Services/Contracts.cs      One interface per API area (see below)
│   ├─ Services/Local/            Sandbox backend: LocalBackend (all interfaces) + SeedData
│   ├─ Services/ToastService.cs   UI-only feedback
│   ├─ Components/                Design-system components (Icon, Stars, PersonCard, PaymentModal …)
│   ├─ Layout/                    NavBar, SiteFooter, MainLayout (skip link, toasts)
│   └─ Pages/                     Auth, Requester, Tasker, Shared, Info
└─ src/GAMABANTU.Api      ASP.NET Core API: auth, account, tasks (payments, notifications, earnings to come)
```

## Client data flow

```
Page / component ──(inherits AppComponent)──► IAccountService, IMarketplaceService, IPaymentService,
       ▲                                       INotificationService, IEarningsService, ISandbox
       │ re-render on IAppEvents.Changed              │
       └──────────────────────────────────────────────┘
                                         LocalBackend (today)  ──►  localStorage "gamabantu.state.v3"
                                         Http*Service (later)  ──►  GAMABANTU.Api
```

* **Reads** are synchronous properties over a cache the backend keeps current, so pages render instantly.
* **Writes** are `async Task` methods, so HTTP implementations drop in without touching pages.
* **Rules** come from `TaskRules` in Shared. Pages only show an action when its rule allows it, and the API enforces the same rule server-side.
* **`ISandbox`** plays the other people and Midtrans in the prototype. It isn't part of the production contract. Pages show its controls inside a labelled "Sandbox" box.

## Service contracts → planned API

| Interface | Planned endpoints |
| --- | --- |
| `IAccountService` | **Implemented:** `POST /api/auth/ugm` (Google OIDC, UGM domain only) · `GET/PUT /api/me` · `PUT /api/me/onboarding` · `PUT /api/me/payout-account` · `POST /api/auth/logout` |
| `IMarketplaceService` | **Implemented:** `GET /api/tasks?category=&minPrice=&maxPrice=&q=&sort=` · `GET /api/tasks/{id}` (open tasks public, claimed ones only to the two people on them) · `POST /api/tasks` · `PUT /api/tasks/{id}` (open only) · `POST /api/tasks/{id}/cancel` · `POST /api/tasks/{id}/claim` (atomic, first claim wins → 409 when taken) · `POST /api/tasks/{id}/release` · `POST /api/tasks/{id}/proof` (multipart: `photos` ×1–2, `note`) · `GET /api/tasks/{id}/proof/{file}` · `POST /api/tasks/{id}/confirm` · `POST /api/tasks/{id}/reviews` · `POST /api/tasks/{id}/reports` · `GET /api/tasks/{id}/contact` (WhatsApp, once paid) · `GET /api/me/tasks` · `GET /api/me/jobs` · `GET /api/me/reviews` · `GET /api/people/{id}` |
| `IPaymentService` | `POST /api/payments/checkout` (Midtrans Core API: QRIS or VA, 15-minute expiry) · `GET /api/payments/{ref}` · `POST /api/payments/webhook` (Midtrans notification → task moves to In progress) |
| `INotificationService` | `GET /api/notifications` · `POST /api/notifications/{id}/read` · `POST /api/notifications/read-all` |
| `IEarningsService` | `GET /api/earnings` · `POST /api/earnings/withdraw` |
| (reference data) | `GET /api/catalog/categories` · `GET /api/catalog/spots` (**implemented**) |

## Swapping in the real API

1. Add `Http*Service` classes in `Services/Http/` that implement the same interfaces over `HttpClient`.
2. Change the registrations in `Program.cs` from `LocalBackend` to the HTTP classes, and drop the `ISandbox` registration (or bind it to a no-op).
3. Delete `Services/Local/` when the sandbox is no longer needed for demos.

Some pages also need changes for loading, errors and sign-in. See [07, section 7](07-backend-build.md#7-connecting-the-website).
