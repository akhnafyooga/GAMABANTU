# 08 · Deployment: Netlify, Railway, Supabase

| Part | Where | What it holds |
|---|---|---|
| Website | Netlify | Blazor files |
| API | Railway | .NET 10 in Docker |
| Database and photos | Supabase | PostgreSQL, private `proofs` and `student-cards` buckets |
| Payments | Midtrans sandbox | Test payments |
| Sign-in | Google Cloud | UGM Google accounts |

Files marked 🔨 don't exist yet. They come in step 10 of [07](07-backend-build.md).

---

## 1. One address for everything

Netlify passes every `/api/…` request on to Railway.

- The browser sees **one** website, so the login cookie just works
- No CORS setup
- No API address inside the website

Midtrans is the exception: it calls Railway directly.

---

## 2. What you need to set up

Only you can do these, because they need your accounts.

### Supabase

1. Create a project. Choose the Singapore region.
2. **Connect → Session pooler** (port **5432**). Copy the host, user and password.
   - Not the direct connection: it needs IPv6, which Railway leaves off.
   - Not port 6543: that mode has limits that can break EF Core.
3. Turn **off** the Data API.
4. Create two **private** storage buckets: `proofs` and `student-cards`.
5. **Project Settings → API Keys**: the API needs a **secret** key (`sb_secret_…`). Never use it in the website.

#### Supabase on your own computer

The address and key stay outside the repository, in `%APPDATA%\Microsoft\UserSecrets\gamabantu-api\secrets.json`:

```json
{
  "Supabase": {
    "Url": "https://YOUR-PROJECT.supabase.co",
    "ServiceKey": "sb_secret_…"
  }
}
```

Restart the API after saving. Without this file, photos go to a folder on your computer.

### Midtrans

1. Sign up and switch to **Sandbox**.
2. **Settings → Access Keys**: copy the **Server Key** and the **Signature Secret Key**.
3. Set the payment notification URL to `https://YOUR-API.up.railway.app/api/payments/webhook`.

To test on your own computer, add the keys to `secrets.json` next to the Supabase ones, then restart the API:

```json
"Midtrans": { "ServerKey": "...", "SignatureKey": "..." }
```

Midtrans can't reach your computer, so the API asks them instead. Without keys, only the test payment works. The API refuses any address other than the sandbox.

### Google Cloud

1. Create an OAuth client of type **Web application**.
2. Add the Netlify address and `http://localhost:5062` as authorised JavaScript origins.
3. Copy the **Client ID**. It isn't secret.

### Railway

1. New project → deploy from the GitHub repository.
2. Add the variables from section 3.
3. Set the health check path to `/health`.
4. Generate a public domain.

### Netlify

1. New site → import the GitHub repository. `netlify.toml` fills in the rest.

---

## 3. Variables on Railway

| Name | Value | Secret |
|---|---|---|
| `ConnectionStrings__Default` | `Host=…;Port=5432;Database=postgres;Username=postgres.…;Password=…;SSL Mode=Require` | **Yes** |
| `Auth__Google__ClientId` | From Google | No |
| `Midtrans__BaseUrl` | `https://api.sandbox.midtrans.com` | No |
| `Midtrans__ServerKey` | From Midtrans | **Yes** |
| `Midtrans__SignatureKey` | From Midtrans | **Yes** |
| `Supabase__Url` | `https://….supabase.co` | No |
| `Supabase__ServiceKey` | The secret key from Supabase | **Yes** |
| `Support__Emails` | Who can resolve reports | No |

- Supabase shows the connection as `postgresql://…`. .NET needs the `Host=…;` form above.
- Leave `TestTools` and `Database__InMemory` unset. The test tools never run in Production.
- Railway sets `PORT` by itself.
- **Never** put these in the repository, in Netlify, or in a chat. On your own computer, use `dotnet user-secrets`.

---

## 4. Files to add

### 🔨 `Dockerfile` (repository root, for Railway)

```dockerfile
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
COPY . .
RUN dotnet publish src/GAMABANTU.Api -c Release -o /app

FROM mcr.microsoft.com/dotnet/aspnet:10.0
WORKDIR /app
COPY --from=build /app .
USER $APP_UID
ENTRYPOINT ["dotnet", "GAMABANTU.Api.dll"]
```

The API must listen on `PORT`. Add a `.dockerignore` too (`bin`, `obj`, `.git`, `*.db`, `proofs`).

These files are drafts. They get tested in step 10.

### 🔨 `netlify.toml` (repository root)

```toml
[build]
  command = "bash scripts/netlify-build.sh"
  publish = "dist/wwwroot"

[[redirects]]
  from = "/api/*"
  to = "https://YOUR-API.up.railway.app/api/:splat"
  status = 200
  force = true

[[redirects]]
  from = "/*"
  to = "/index.html"
  status = 200
```

The order matters: `/api` first. The last rule makes links like `/tasks/12` work after a refresh.

### 🔨 `scripts/netlify-build.sh`

Netlify doesn't list .NET among its build tools, so the script installs it:

```bash
#!/usr/bin/env bash
set -euo pipefail
curl -sSL https://dot.net/v1/dotnet-install.sh | bash -s -- --channel 10.0 --install-dir "$HOME/.dotnet"
"$HOME/.dotnet/dotnet" publish src/GAMABANTU.Client -c Release -o dist
```

---

## 5. Order

1. Supabase
2. Railway, then open `https://YOUR-API.up.railway.app/health`. It should say `Healthy`.
3. Put the Railway address in `netlify.toml`
4. Netlify
5. Add the Netlify address to Google
6. Add the webhook address to Midtrans

---

## 6. Test it online

Use two UGM accounts in two browsers.

- [ ] Sign in with Google. A non-UGM account is refused.
- [ ] A posts a task, B claims it
- [ ] Both can chat
- [ ] A pays in the Midtrans simulator. The page moves on by itself.
- [ ] B sends a photo, A sees it
- [ ] A confirms, B's earnings go up
- [ ] Refreshing `/tasks/12` works
- [ ] After a new Railway deploy, both are still signed in and the photo is still there

---

## 7. Free plan limits

Checked on 12 December 2026.

| Service | Limit | What it means for us |
|---|---|---|
| Railway | $5 of use a month. Sleeps after 5–10 quiet minutes. | The first visit is slow and may show one error. The website should try again once. |
| Netlify | 300 credits a month; 15 for each production deploy | About 20 deploys a month, fewer with traffic. Preview deploys are free. When credits run out, **the site goes offline**. |
| Supabase | Pauses after about 7 quiet days | Open the app a few days before the demo |

**Before the exam demo:** open the site 10 minutes early, and don't deploy that day.

**If a deploy breaks something:** both Netlify and Railway can go back to the previous deploy from their dashboards. Database changes don't go back, so only add columns, don't remove them.
