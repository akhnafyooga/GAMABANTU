# 03 · Backend plan

> **Replaced by [07 · Backend build](07-backend-build.md).** Keep this page only for the list of where things are in the code.

The frontend is complete against a browser-only sandbox. Everything the API must do is already defined as C# interfaces and shared models; the sandbox (`LocalBackend`) is a working reference implementation of every rule.

## Where things are

| What | File |
| --- | --- |
| Domain models, enums | `src/GAMABANTU.Shared/Domain.cs` |
| Lifecycle rules (enforce these server-side) | `src/GAMABANTU.Shared/TaskRules.cs` |
| Validation (UGM email, WhatsApp, bank account) | `src/GAMABANTU.Shared/Validation.cs` |
| Reference data (categories, spots, banks, 15-min checkout window) | `src/GAMABANTU.Shared/Catalog.cs` |
| Service contracts the pages call | `src/GAMABANTU.Client/Services/Contracts.cs` |
| Reference implementation of every rule | `src/GAMABANTU.Client/Services/Local/LocalBackend.cs` |
| Endpoint list | `docs/02-architecture.md` |
| Existing API | `src/GAMABANTU.Api/Endpoints/` |

## What to build

1. **Auth** (`IAccountService`): Google OIDC restricted to UGM addresses (`*@mail.ugm.ac.id`, `*@ugm.ac.id`). `UserAccount.Onboarded` stays false until `PUT /api/me/onboarding` stores the WhatsApp number (digits after +62, validated by `Validation.WhatsApp`) and `StartMode`.
2. **Tasks** (`IMarketplaceService`):
   * `POST /api/tasks`: price between `Catalog.MinPrice` and `Catalog.MaxPrice`, location must be one of `Catalog.Spots`.
   * `PUT /api/tasks/{id}`: requester only, `TaskRules.CanEdit` (status Open).
   * `POST /api/tasks/{id}/claim`: **atomic**. First claim wins; the loser gets `409` (client maps it to `ClaimResult.Taken`). Use a conditional update (`WHERE Status = Open AND TaskerId IS NULL`) or a row lock.
   * `POST /api/tasks/{id}/release`: Tasker only, `TaskRules.CanRelease`. Back to Open with `TaskerId = null`.
   * `POST /api/tasks/{id}/cancel`: requester only, `TaskRules.CanCancel`, stores the reason.
   * `POST /api/tasks/{id}/proof`: multipart, 1–2 images. The client already downsizes to 900 px JPEG. Store in blob storage, save URLs in `ProofPhotos`.
   * `POST /api/tasks/{id}/confirm`: requester only, In progress → Completed, creates a `Payout` for the Tasker.
   * `POST /api/tasks/{id}/reviews`: one per person per completed task, 1–5 stars.
   * `POST /api/tasks/{id}/reports`: sets `ProblemReported`, notifies support; payout for that task must stay on hold until resolved.
3. **Payments** (`IPaymentService`): Midtrans Core API.
   * `POST /api/payments/checkout` creates a QRIS or bank-transfer VA charge for `task.Price`, expiry 15 minutes, returns `CheckoutSession` (QR string or VA number).
   * `POST /api/payments/webhook`: verify the Midtrans signature (`SHA512(order_id + status_code + gross_amount + signature_secret_key)`; the Signature Secret Key is separate from the server key), be idempotent, and on `settlement` move the task Awaiting payment → In progress and set `PaidAt`/`PaidWith`.
   * `GET /api/payments/{ref}`: the client polls this; return `Expired` after the window.
4. **Contact rule**: only return the other person's `WhatsApp` when `TaskRules.ContactUnlocked` (In progress or Completed) and the caller is the requester or the Tasker on that task.
5. **Notifications** (`INotificationService`): create a `Notice` on claim, payment verified, proof submitted, completion/payout, review, report. Text examples are in `LocalBackend`.
6. **Earnings** (`IEarningsService`): `POST /api/earnings/withdraw` requires `UserAccount.Payout`; marks payouts withdrawn and triggers the disbursement.

## Plugging it into the client

Implement `Http*Service` classes for the interfaces in `Contracts.cs`, then change the registrations in `src/GAMABANTU.Client/Program.cs`. Some pages also change, see [07, section 7](07-backend-build.md#7-connecting-the-website). Writes are already `async`; reads are properties, so keep a cache in the HTTP services and raise `IAppEvents.Changed` after each write or poll.

`ISandbox` has no production equivalent. Bind it to a no-op so the "Sandbox" controls disappear (they render only through it).

## Run the frontend

```sh
dotnet run --project src/GAMABANTU.Client --launch-profile http   # http://localhost:5062
```

Sign in with "Continue with Google (UGM)" (sandbox), any WhatsApp number like 812-3456-7890. Demo data resets from Account & settings.
