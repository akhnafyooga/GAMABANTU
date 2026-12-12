# 04 · Frontend guidelines

How to build and change screens in `src/GAMABANTU.Client` so every page looks like one product. If a rule here conflicts with what you see in the code, follow this doc and fix the code.

Live reference: run the client and open **`/design-system`**. It renders every kit piece below.

---

## 1. Principles

1. **One job per screen.** Each page has one main action. Anything that doesn't help with that job goes on another page, or nowhere.
2. **Lime for the action, green for the brand.** Lime (`--gb-lime`) still marks the main action. The green family (`--gb-green-*`) carries the look: the "Your turn" and step guide panels, tiles, tints and illustrations.
3. **Illustrations instead of photos.** Cards and page heads use the flat campus scenes from `Illustration` where a photo would go. No stock photos, no maps or charts unless the user needs them to make a decision.
4. **Same spacing everywhere.** Every gap comes from the 4px scale (section 3). If you type a raw pixel value for spacing, stop.
5. **Phone first.** Check 320px wide before you check desktop.

---

## 2. Colour

All colours are tokens in `wwwroot/css/app.css`. Never write a hex value in a page or component. Use the token.

| Token | Value | Use for |
|---|---|---|
| `--gb-ink` | `#111111` | Text, navbar, the dark action panel, default buttons |
| `--gb-ink-2` / `--gb-ink-3` | `#252525` / `#3a3a3a` | Hover on dark, borders on dark |
| `--gb-lime` | `#deff74` | **Primary action only** (`.g-btn.primary`). Also: active avatar, focus highlight on dark |
| `--gb-lime-dark` | `#cdf04f` | Hover on lime |
| `--gb-green-900` / `--gb-green-950` | `#163d28` / `#0e2b1c` | "Your turn" and step guide panels (`.g-card.dark.turn`), deep illustration sky |
| `--gb-green-700` / `--gb-green-500` | `#22603c` / `#3f8f56` | Borders and lines on the green panels, step numbers, figures in illustrations |
| `--gb-green-300` / `--gb-green-200` | `#a3d18c` / `#cbe7b4` | Chart bars, illustration hills, light borders |
| `--gb-green-100` / `--gb-green-50` | `#e3f2d4` / `#f1f8e9` | Category tiles, active nav link, light illustration sky, tinted boxes |
| `--gb-skin-*`, `--gb-hair`, `--gb-sand` | | Illustrations only |
| `--gb-paper` | `#f6f5f1` | Page background |
| `--gb-surface` | `#ffffff` | Cards, inputs |
| `--gb-surface-2` / `--gb-sunken` | `#fafaf8` / `#efeee9` | Boxed lists, neutral tags, unread rows, placeholders |
| `--gb-line` / `--gb-line-strong` | `#e6e5df` / `#d3d2cb` | Card borders / input and chip borders |
| `--gb-text` / `--gb-text-2` / `--gb-text-3` | `#111` / `#3d3d3b` / `#6b6b67` | Body / secondary / muted text |
| `--gb-on-dark` / `--gb-on-dark-2` | `#fff` / `#b5b4ae` | Text on dark panels |
| `--gb-red` / `--gb-red-soft` | `#b42318` / `#fdecea` | Errors and destructive actions **only** |

Rules:

- **Status is shown with words, not colour.** `StatusBadge` renders an outlined uppercase label in black or grey. Don't add green "done" or orange "waiting" variants.
- **Lime never fills large areas.** Use it for a button or a small mark, never a card or section background. Use deep green for large dark areas instead.
- **Illustrations.** Use `<Illustration Name="..." Tone="..." />`. `Illustration.For(category)` and `Illustration.ToneFor(category)` give the stand-in photo for a task. Put a page's picture in `AppPage`'s `Art` slot (`Class="hero-art"`); other placements are `g-thumb`, `ticket-art`, `card-art`, `g-banner` and `empty-art` in `ui.css`. Pictures are decorative, so they are hidden from screen readers.
- Text must reach **4.5:1** contrast, and icons **3:1**. Watch icons inside `.g-card.dark`: give them `color: currentColor`, never `--gb-ink`.

---

## 3. Spacing

### The scale

| Token | px | Utility |
|---|---|---|
| `--gb-sp-1` | 4 | `g-mt-1` |
| `--gb-sp-2` | 8 | `g-mt-2`, `g-mb-2` |
| `--gb-sp-3` | 12 | `g-mt-3`, `g-mb-3` |
| `--gb-sp-4` | 16 | `g-mt-4`, `g-mb-4` |
| `--gb-sp-5` | 20 | `g-mt-5`, `g-mb-5` |
| `--gb-sp-6` | 24 | `g-mt-6`, `g-mb-6` |
| `--gb-sp-8` | 32 | `g-mt-8` |
| `--gb-sp-10` | 40 | — |
| `--gb-sp-14` | 56 | — |

Values like 6, 10, 14, 18 and 22px are **not** on the scale. If something looks off at 16, try 12 or 20, not 18.

### Page edge

`--gb-edge` is the distance from the screen edge to content: **24px**, or **16px at ≤640px**. The navbar, the page body (`.g-sheet`), the landing page and the footer all use it, so the logo, page title and footer text line up on one vertical line. Any new full-width strip must use `padding-inline: var(--gb-edge)`.

### Fixed rhythm

| Between | Space | Set by |
|---|---|---|
| Navbar → page title | 40px (24px on phone) | `.g-sheet` |
| Page title rule → first content | 32px (24px on phone) | `.g-head` |
| Section → section | 40px | `.g-section` (the first section after `.g-head` gets 0) |
| Section heading → its content | 16px | `.g-section-head` |
| Cards in a column | 16px | `.g-stack` |
| Rows in a list | 12px | `.g-list` |
| Form field → form field | 20px | `.g-field + .g-field` |
| Label → input | 8px | `.g-field` |
| Card padding | 24px (20px on phone) | `.g-card` |
| Compact card padding | 16px | `.g-card.tight` |

### How to add space

1. First, use a layout class that already spaces its children: `g-stack`, `g-stack tight`, `g-list`, `g-section`, `g-row`.
2. If one element still needs room, add a utility: `g-mt-4`, `g-mb-6`, and so on.
3. **Never use `style="margin…"` or `style="padding…"`.** The only inline styles allowed are values computed from data, such as a bar's height or an icon's size.

---

## 4. Type

| Class | Font | Size | Use |
|---|---|---|---|
| `g-title` | Oswald 600 | 34–48px (fluid) | One per page, the `<h1>` |
| `g-title sm` | Oswald 600 | 40px | Titles inside auth cards and profile headers |
| `g-h2` | Oswald 600 | 24px | Section headings |
| `g-card-title` | Inter 700 | 17px | Card headings |
| `g-h3` | Inter 600 | 15px | Row titles |
| body (default) | Inter | 15px / 1.6 | Paragraphs (`g-body`) |
| `g-small` | Inter | 14px / 1.5 | Secondary lines, meta |
| `g-xs`, `g-hint` | Inter | 12px | Hints under inputs, timestamps |
| `g-eyebrow`, `g-stat-label` | Inter 700 caps | 12px | Labels above figures |
| `g-price`, `g-stat` | Oswald / Inter 700 | — | Money and figures, always `tabular-nums` |

Oswald is only for titles, prices and figures. Everything else is Inter.

---

## 5. Layout

Every app screen starts with `AppPage`:

```razor
<AppPage Title="My Posts" BackHref="dashboard" BackLabel="Dashboard" Narrow="false">
    <Actions><a class="g-btn primary" href="post-task"><Icon Name="plus" /> Post a Task</a></Actions>
    <ChildContent>
        <section class="g-section">…</section>
    </ChildContent>
</AppPage>
```

| Class | What it does |
|---|---|
| `g-container` | Content column, max 1120px. Add `narrow` for forms and reading (760px) |
| `g-head` | Page title row with a 2px rule underneath. Put the page's primary action in `Actions` |
| `g-split` | Main column plus a 340px side column. Stacks below 960px; add `g-aside-first` to the side column so the action panel comes first on phones |
| `g-grid-3` | Card grid, 300px minimum per card |
| `g-stack` / `tight` / `xs` | Vertical stack, 16 / 8 / 4px gaps. Add `end` or `center` to align |
| `g-row` / `between` / `top` / `center` | Horizontal row that wraps, with a 12px gap |

---

### App navigation

Signed-in screens (onboarded user, any route except `/`, `/login`, `/signup`, `/onboarding`, `/privacy`, `/terms`) use `Layout/AppHeader` instead of the landing navbar, from the Figma design:

- **Role Switcher** (Customer / Tasker). The active segment is ink, not lime. `AppModeService` holds the mode and follows the route: Requester routes set Customer, Tasker routes set Tasker, shared routes keep the last one.
- Customer links: Home, Post a Task, My Posts, Help. Tasker links: Browse Jobs, My Active Jobs, Earnings, Help.
- **Bottom tab bar** (`Layout/BottomNav`) at ≤1000px. The centre button is the mode's main action (Post / Search) and is the lime one.

---

## 6. Components and kit classes

### Buttons — `.g-btn`

| Variant | When |
|---|---|
| `primary` | The one main action on the screen or in a panel. **Lime.** Max one per view |
| (none) | Black. Secondary actions that still matter (Review, Post again) |
| `outline` / `ghost` | Low-emphasis actions (Find more jobs, Edit, Cancel). `ghost` has a lighter border |
| `white` | Default action inside `.g-card.dark` (applied automatically) |
| `danger` | Destructive confirmation inside a modal |
| `locked` | Disabled-looking button with a reason underneath |
| sizes | `sm` 36px, default 44px, `lg` 52px; `block` for full width |

Text-only actions use `button.g-link` (add `danger` for red). On touch screens these get a 44px tap area automatically.

`blue` and `lime` are older names for `primary`. Don't use them in new code.

### Cards

- `g-card`: white, 1px line, 16px radius.
- `g-card dark`: **the one action panel per screen** (pay, confirm, claim). It goes first in the side column.
- `g-card tight`: compact cards (person card, progress).
- Never nest a card inside a card.

### Lists and rows

- `TaskRow`: a task with its price stub and `StatusBadge`. Use it for every task list.
- `g-list` + `g-list-row`: generic rows such as notifications.
- `g-kv-list` + `g-kv`: label/value pairs (add `boxed` for a framed list, `center` to align rows, `dd.stack` to stack values).

### Status and tags

- `StatusBadge`: the only way to show task status.
- `CategoryPill`: neutral grey tag with the category name.
- `g-chip`: a filter or choice. Add `active` for the selected one, and put chips in `g-chips`. Keep filters to 3–6 options.

### Forms

```razor
<label class="g-field">
    <span class="g-label">Title</span>
    <input class="g-input" … aria-invalid="@Invalid("title")" />
    <span class="g-hint">Max 70 characters</span>
</label>
```

Use `g-input-group` + `g-prefix` for "Rp" or "+62", `g-choice` for radio cards, `g-switch` for toggles (with `role="switch"` and `aria-checked`), and `g-fieldset` to reset a `<fieldset>`. Inputs are 48px tall.

### Feedback

- `g-notice`, `g-error` and `g-hint`: guides and errors are plain text that starts with `*`. No box, no background, no icon. The CSS adds the star, so don't type it. A hint inside a `span` needs `g-hint note`. Errors are red.
- `g-empty`: an empty state. Give it one heading, one sentence and at most one button.
- `Toasts.Show(...)`: confirmations after an action.
- `g-sandbox`: demo-only controls. Remove these when the real API lands.

### Modals

Use `Modal` with `@bind-Open`, `Title` and an optional `Subtitle`. One task per modal, with the primary button at the bottom and full width.

---

## 7. Responsive rules

| Breakpoint | What changes |
|---|---|
| ≤ 1000px | Navbar switches to the compact menu. On signed-in screens the app header hides its page links and the bottom tab bar appears |
| ≤ 960px | `g-split` stacks into one column |
| ≤ 640px | Phone: `--gb-edge` 16px, card padding 20px, smaller header spacing, 44px tap areas |
| ≤ 560px | Task rows shrink the price stub |

Use these breakpoints. Don't invent new ones in a page stylesheet unless the layout really breaks at a specific width, and if you do, write a comment explaining why.

**Before you open a PR, check every page you touched at:**

- 320 × 700 (small phone)
- 375 × 812 (phone)
- 768 × 1024 (tablet)
- 1024 × 768 (small laptop)
- 1366 × 900 (laptop)
- 1920 × 1080 (wide)

At each size, look for:

- [ ] No sideways scroll (`document.documentElement.scrollWidth <= innerWidth`).
- [ ] Logo, page title and footer text start on the same vertical line.
- [ ] Every button and link is at least 44px tall on phones.
- [ ] Long titles wrap; they don't push prices or buttons off-screen.
- [ ] Nothing is lime except the primary action.

---

## 8. Accessibility

- Exactly one `<h1>` per page (`AppPage` renders it from `Title`).
- Every icon-only button gets an `aria-label`. Decorative images get `alt=""`.
- Filters use `role="tablist"`/`tab` or `radiogroup`/`radio`, with `aria-selected` or `aria-checked`.
- Live counts ("7 results") use `aria-live="polite"`.
- Never remove the focus outline from interactive elements.

---

## 9. Code conventions

- Pages and data-driven components inherit `AppComponent`. Call `RequireSignIn()` in `OnInitialized` on signed-in pages.
- Talk to services (`Market`, `Account`, `Payments` …), never to `LocalBackend` directly. The real API replaces it behind the same interfaces (see `02-architecture.md`).
- **Shared styles** go in `wwwroot/css/ui.css` with a `g-` prefix. **Page-only styles** go in that page's `.razor.css`, using tokens only.
- If you need the same page-only rule twice, move it into `ui.css` and add it to `/design-system`.
- Don't add CSS frameworks, icon fonts or JS libraries. Icons come from `Icon.razor`. Ask before adding one.
- **.NET 10 compresses static files at build time.** After editing any `.css` file, rebuild (`dotnet build`) and restart the dev server, or the browser keeps the old stylesheet.

---

## 10. New page checklist

1. Wrap it in `AppPage` with a `Title`, and a `BackHref` if it's a detail page.
2. Put exactly one `g-btn primary`, in `Actions` or in the `g-card dark` panel.
3. Build the content from kit classes. Write a `.razor.css` only for what the kit lacks.
4. No inline spacing, no hex colours, no new breakpoints.
5. Add an empty state, and a loading or redirect state if the page needs data.
6. Check the six sizes from section 7.
7. Add the page to `Navigation/SiteMap.cs` if it belongs in the menus.

## 11. Writing

Write what a thing is or does, in words any student uses. Don't sell and don't try to sound clever.

- Say who does what: "Raka sent photos", not "Proof submitted".
- The tagline is "Help around campus, paid safely." Don't add other slogans, hype, exclamation marks or jokes.
- Only state what the app does today. Don't promise refunds, reply times or checks that aren't built.
- Labels and headings use sentence case and no full stop.
- If a requester or Tasker wouldn't say the word, don't show it. Code names can stay.
- These words are fine to use: claim, requester, Tasker, payment verified, payment released, Virtual Account, withdraw, payout account.

| Don't show | Write |
|---|---|
| escrow, held, secured | We keep your money until you confirm the job is done |
| proof, completion photos | photos of the finished job |
| sandbox, simulate | Test, Pretend |
| dashboard | Home |
| SSO | Log in with UGM Google |

## 12. Motion

The app should feel smooth and quick, like an installed app. Motion shows what changed; it never makes people wait.

- Every new screen and part enters and leaves with motion. Nothing pops in or vanishes.
- Tokens only: `--gb-dur` (press, hover, close), `--gb-dur-enter` (appear, slide), `--gb-ease`.
- Move only `opacity` and `transform`. CSS only, no animation library.
- Pages enter by themselves through `AppPage`. Add `g-swap` with a `@key` to a list that changes with a filter.
- Dialogs slide up from the bottom on phones and scale in on laptops. Use `Modal`, which also animates closing.
- A change of state moves in place: the role pill slides, the step bar fills, a message grows from the sender's side.
- While data loads, show the shape of the page (skeleton), not a blank screen. A button that is working shows it and can't be pressed twice.
- No endless loops, bounce or parallax. People who turned motion off in their phone see none.
