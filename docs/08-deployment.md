# 08 · Deployment: Netlify, Railway, Supabase

| Part | Where | What it holds |
|---|---|---|
| Website | Netlify | Blazor files |
| API | Railway | .NET 10 in Docker |
| Database and photos | Supabase | PostgreSQL, private `proofs` and `student-cards` buckets |
| Payments | Mock, inside the API | Pretend payments. Midtrans sandbox can be added later. |
| Sign-in | Google Cloud | UGM Google accounts |

The files are ready. What is left needs your accounts: section 2, in the order of section 5.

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

### Midtrans (skip for now)

Without Midtrans keys the website uses mock payments: scan the code or press **Confirm payment**. Adding the keys later switches to Midtrans.

Test mode is also on, so nobody needs a checked student card. Before real students use the app, add the variable `TestMode` = `false` in Railway. See [07](07-backend-build.md).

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
2. Add the Netlify address, `http://localhost` and `http://localhost:5038` as authorised JavaScript origins. No redirect address is needed.
3. Copy the **Client ID**. It isn't secret. Without it, nobody can log in online.

To test on your own computer, add `"Auth": { "Google": { "ClientId": "..." } }` to `secrets.json` and open `http://localhost:5038`.

### Railway

1. New project → deploy from the GitHub repository.
2. Add the variables from section 3.
3. Choose the Singapore region if your plan has it.
4. Generate a public domain.

### Netlify

1. New site → import the GitHub repository. Choose the `development` branch. `netlify.toml` fills in the rest.
2. Add one variable: `API_URL` = `https://YOUR-API.up.railway.app`. It isn't secret. If it's missing, the build uses the address in `scripts/netlify-build.sh`.

---

## 3. Variables on Railway

| Name | Value | Secret |
|---|---|---|
| `ConnectionStrings__Default` | `Host=…;Port=5432;Database=postgres;Username=postgres.…;Password=…;SSL Mode=Require;Maximum Pool Size=10` | **Yes** |
| `Auth__Google__ClientId` | From Google | No |
| `Midtrans__BaseUrl` (later) | `https://api.sandbox.midtrans.com` | No |
| `Midtrans__ServerKey` (later) | From Midtrans | **Yes** |
| `Midtrans__SignatureKey` (later) | From Midtrans | **Yes** |
| `Supabase__Url` | `https://….supabase.co` | No |
| `Supabase__ServiceKey` | The secret key from Supabase | **Yes** |
| `Support__Emails` | Who can resolve reports | No |

- Supabase shows the connection as `postgresql://…`. .NET needs the `Host=…;` form above.
- Leave `TestTools` and `Database__InMemory` unset. The test tools never run in Production.
- `Maximum Pool Size=10` matters: the free Supabase plan allows few connections at once.
- Railway sets `PORT` by itself.
- **Never** put these in the repository, in Netlify, or in a chat. On your own computer, use `dotnet user-secrets`.

---

## 4. The files

| File | What it does |
|---|---|
| `Dockerfile`, `.dockerignore` | Build the API for Railway |
| `railway.json` | Tells Railway to use the Dockerfile and check `/health` |
| `netlify.toml` | Tells Netlify how to build the website |
| `scripts/netlify-build.sh` | Installs .NET, builds the website, and sends `/api` to the address in `API_URL` |

GitHub runs both builds on every pull request, and starts the API the way Railway does.

---

## 5. Order

1. Supabase
2. Railway, then open `https://YOUR-API.up.railway.app/health`. It should say `Healthy`.
3. Netlify, with the Railway address in `API_URL`
4. Open the Netlify address. The login page shows up.
5. Add the Netlify address to Google

---

## 6. Test it online

Use two UGM accounts in two browsers.

- [ ] Sign in with Google. A non-UGM account is refused.
- [ ] A posts a task, B claims it
- [ ] Both can chat
- [ ] A scans the code with a phone and presses **Pay**. The page moves on by itself.
- [ ] B sends a photo, A sees it
- [ ] A confirms, B's earnings go up
- [ ] Refreshing `/tasks/12` works
- [ ] After a new Railway deploy, both are still signed in and the photo is still there

---

## 7. Free plan limits

Checked on 12 December 2026.

| Service | Limit | What it means for us |
|---|---|---|
| Railway | $5 of use a month. Sleeps after 5–10 quiet minutes. | The first visit is slow and may show one error. The website tries again by itself. |
| Netlify | 300 credits a month; 15 for each production deploy | About 20 deploys a month, fewer with traffic. Preview deploys are free. When credits run out, **the site goes offline**. |
| Supabase | Pauses after about 7 quiet days | Open the app a few days before the demo |

**Before the exam demo:** open the site 10 minutes early, and don't deploy that day.

**If a deploy breaks something:** both Netlify and Railway can go back to the previous deploy from their dashboards. Database changes don't go back, so only add columns, don't remove them.
