# 02 · Architecture

## Projects

```
GAMABANTU.slnx
├─ src/GAMABANTU.Shared   Domain contracts and rules, shared by client and API
│   ├─ Domain.cs          TaskItem, Person, UserAccount, Review, CheckoutSession, PayoutAccount, Notice …
│   ├─ TaskRules.cs       Lifecycle guards (CanEdit, CanCancel, CanRelease, CanPay, CanReview …)
│   ├─ Catalog.cs         Categories, campus spots, price presets, banks, checkout window
│   ├─ Validation.cs      UGM email, password, bank account, safe return URLs
│   └─ Format.cs          Rupiah, relative time, status labels
├─ src/GAMABANTU.Client   Blazor WebAssembly app
│   ├─ Services/Contracts.cs      One interface per API area (see below)
│   ├─ Services/Local/            Demo without a server: LocalBackend (all interfaces) + SeedData
│   ├─ Services/Http/             The real backend: HttpBackend (all interfaces) over the API
│   ├─ Services/ToastService.cs   UI-only feedback
│   ├─ Components/                Design-system components (Icon, Stars, PersonCard, PaymentModal …)
│   ├─ Layout/                    NavBar, SiteFooter, MainLayout (skip link, toasts)
│   └─ Pages/                     Auth, Requester, Tasker, Shared, Info
└─ src/GAMABANTU.Api      ASP.NET Core API: auth, account, tasks, test payments, updates (PostgreSQL)
```

## Client data flow

```
Page / component ──(inherits AppComponent)──► IAccountService, IMarketplaceService, IPaymentService,
       ▲                                       INotificationService, IEarningsService, ISandbox
       │ re-render on IAppEvents.Changed              │
       └──────────────────────────────────────────────┘
                                         HttpBackend   ──►  GAMABANTU.Api
                                         LocalBackend  ──►  localStorage (design work only)
```

* **Reads** are synchronous properties over a cache the backend keeps current, so pages render instantly.
* **Writes** are `async` and answer `false` when nothing was saved. The backend has then already shown the reason.
* **Rules** come from `TaskRules` in Shared. Pages only show an action when its rule allows it, and the API enforces the same rule server-side.
* **`ISandbox`** plays Midtrans, support and the clocks in the test version. Pages show its buttons in a box labelled "Test", only when the API has `TestTools` on.

## API

The endpoints are listed in [07, section 3](07-backend-build.md#3-api-list), and how the website uses them in [07, section 7](07-backend-build.md#7-connecting-the-website).
