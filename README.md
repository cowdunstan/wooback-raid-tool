# wooback-raid-tools

Guild tools for the wooback Discord server, gated behind Discord access in **two
tiers**: a **home** hub open to any member with the home role, and the officer
tools (the Lady Vashj assignment **board**, the **attendance** and **loot** logs,
and the **roster**) reserved for **officers**.

The site is a static frontend on **GitHub Pages** (`wooback.info`) talking to a
**.NET 8 backend** (`server/`) hosted on **Fly.io** with **Postgres**. The backend
handles Discord OAuth, proxies Raid-Helper and Warcraft Logs, and persists the
board, identity links, loot, and attendance.

> The backend replaced an earlier Cloudflare Worker. See `server/` for the API and
> `dotnet-migration-plan.md` for the migration history.

## Frontend (GitHub Pages)

### Site layout: a public root, the tools under `/legacy/`

The root of the site is **public**; everything that needs a Discord session lives
under **`/legacy/`**.

```
/index.html          public landing — sign in, or (already signed in) a way through to the tools
/apply.html          public — WoW Forever application form, no session, one anonymous POST
/applications.html   officers — review of those applications (WoW Forever, so not in legacy/)
/application-stats.html  officers — the same applications collated into charts
/forever-home.html   any signed-in member — the WoW Forever hub, an app card per Forever page
/launch.html         any signed-in member — the WoW Forever launch poll
/launch-responses.html  officers — review of the launch poll
/photobook.html      any signed-in member — the guild photobook, moderated and AI-tagged
/forever-roster.html any signed-in member — the WoW Forever guild roster, live from Blizzard
/forever-teams.html  officers — assigning Forever characters to the Iron and Storm raid teams
/forever-split.html  officers — one Iron or Storm channel's Raid-Helper signup split into two 10-mans
/forever-loot.html   any signed-in member — the WoW Forever loot log; officers import and edit it
/styles.css /menu.js /app.js /groups.js /loot-prio.js /my-priority.js /loot-sheet.js
/apply-questions.js  the application's question list, shared by apply, applications, application-stats
/launch-questions.js the launch poll's question list, shared by launch + launch-responses
/logo.png            the guild crest (landing + apply header); favicon.png and
                     apple-touch-icon.png are cut from the same art for every real page
/<page>.html × 16    redirect stubs, one per moved page → legacy/<page>.html
/legacy/<page>.html  the gated apps, listed below
```

The tools were at the root until the site needed somewhere to put public-facing
recruitment. They moved wholesale rather than one at a time, which cost nothing:
**every link in the app is a bare relative filename** — `NAV_LINKS` and `itemHref()`
in `menu.js`, the app cards on `home.html`, the officer gates' `location.replace('home.html')`
— so they all resolve inside whatever directory the page is served from. Only the
three links that *cross* the boundary needed spelling out: each page's `../styles.css`
and `../menu.js`, and the session gate's `location.replace('../index.html')`.

**The shared assets deliberately stayed at the root** rather than moving into
`legacy/`. The landing page and `apply.html` want `styles.css`, and the landing wants
`API_BASE` + `validSession()` from `menu.js`; a copy under `legacy/` would mean
maintaining two. It also keeps a browser holding a cached pre-move page (see *Asset
caching*) from 404-ing its own CSS and JS for ten minutes.

GitHub Pages has no server-side redirects, so **each moved page leaves a stub behind
at the root** — two lines of `location.replace('legacy/<page>.html' + search + hash)`,
so a bookmark or a link pasted in Discord years ago still lands, query string and
fragment intact. The target is written out per stub rather than read off
`location.pathname`, which a server is free to rewrite (`npx serve` locally does
exactly that, stripping both the extension and the query).

Post-login, the backend redirects to the landing page, **`/#session=…`**
(`Auth/AuthEndpoints.cs`), the same place its `denied` / `error` redirects go: it
stores the session and offers the way through to the Forever and TBC tools.

### The pages

Everything below `index.html` and `apply.html` lives under **`legacy/`** and requires a
session.

- **`index.html`** *(root, public)* — landing page. "Sign in with Discord" for a
  stranger, with a note under it that access needs membership of the wooback Discord
  server. It is where sign-in lands (`#session=…`, stored on arrival); for someone holding a
  session the button is swapped for **Open WoW Forever tools →** (`forever-home.html`), with a smaller **Open TBC tools →** link into
  `legacy/home.html` under it, rather than redirecting, so the Apply link stays reachable
  for a member pointing a recruit at it.
- **`apply.html`** *(root, public)* — the **WoW Forever application form**. The one page
  with **no gate script at all**: an applicant has no Discord session and no guild role
  yet. It makes a single anonymous call, `POST /api/applications` (see the API list). The
  questions live in **`apply-questions.js`** (`APPLY_SECTIONS`), shared with
  `applications.html` so the form and the review can't drift. Where a question is also on
  the members' poll (class, role, focus, commitment) its ids match
  `legacy/forever.html`'s `QUESTIONS`, so an applicant lines up against the guild's own
  answers. We're going Alliance, so there's no faction or race question. Applicants say where they play
  from and, separately, which timezone they'd prefer to raid in (`raidTimezone`).
  Starred questions are checked by the form; the server only insists on the Discord
  username. An optional slider (`sweaty`, 1–5) counts as unanswered until it is moved.
  Once the application is in, the thank-you panel hands the applicant the guild's Discord
  invite (**discord.gg/wooback**) as a button, so they can join while an officer gets to
  their application rather than waiting to be found.
- **`applications.html`** *(root, officers only)* — review of those applications, newest
  first: a summary line per applicant (class · role · commitment · timezone · sweaty), every
  answer behind a toggle, and Delete for spam. It sits at the root rather than `legacy/`
  because `legacy/` is the TBC tools; for the same reason it isn't in the `legacy/` nav.
  Officers reach it from the Discord ping's link. The page's officer gate is cosmetic; the
  routes are `RequireOfficer`.
- **`application-stats.html`** *(root, officers only)* — the same applications, collated:
  headline tiles (total, last 7 days, how many can raid both Sat & Sun, how many want to
  raid, average sweatiness, logs linked), applications per week (per month once there are
  more than ~6 months of them), a class × role grid, raid-day availability with the main
  raid days highlighted, the sweatiness spread, and a bar chart for every other choice
  question. It has no endpoint of its own: it reads `GET /api/applications` and tallies in
  the browser, taking every question and label off `APPLY_SECTIONS`, so a question added to
  the form charts itself. An All time / 90 / 30 days filter applies to everything except the
  over-time chart. Linked from `applications.html`'s header; its gate is cosmetic too.
- **`forever-home.html`** *(root, any signed-in tier)* — the **WoW Forever hub**: the
  crest, a **Switch to TBC tools** button, and an app card per Forever page (officer
  cards hidden from members). The old interest poll (`legacy/forever.html`) is no longer
  carded here; it is still in the `legacy/` nav. Every signed-in Forever page — this
  one, `launch.html`, `launch-responses.html`, `applications.html`,
  `application-stats.html`, `photobook.html`, `forever-roster.html`, `forever-teams.html`, `forever-split.html`, `forever-loot.html` — carries the hamburger with `data-nav="forever"`, which
  makes `menu.js` render `FOREVER_NAV_LINKS` (the root pages, plus a link across to the
  TBC tools) instead of the `legacy/` `NAV_LINKS`. `apply.html` is public and has none.
- **`launch.html`** *(root, any signed-in tier)* — the **WoW Forever launch poll**, for
  planning the launch raid groups: main class (or not sure), main spec and off spec (tank /
  healer / DPS — coarser than the application's melee/ranged split on purpose), up to two
  professions, an optional character name, alts (free text), whether they expect to be 60 when raids open on
  9 December (yes / no / unsure), which raid group they want — the **sweaty parsing group**
  (up to 5 hours a day Saturday and Sunday mornings, minimum performance requirements, a bench policy)
  or the **semi-hardcore group** (show up when signed up, with consumes, knowing the fights)
  — who they want to stick with to raid together (`raidWith`, free text), whether they plan
  to PvP (`pvp`, optional: yes / a little / no), and an optional
  "anything else". One response per member, pre-filled on return and editable any time.
  **Main class, main spec, off spec and raid group are public, as counts**: a "Who's answered so far"
  table with **Main spec** / **Off spec** / **Class** tabs (a row per option, a column per raid group plus everyone, and a total row; off spec also counts "No off spec") so a
  member can see which group is short of what before choosing. It never names anyone, and
  every other answer is officers-only. Which questions are public is decided by the
  server (`PublicQuestions` in `LaunchPollEndpoints.cs`), mirrored by `public: true` in the
  question list. The questions live in
  **`launch-questions.js`** (`LAUNCH_SECTIONS`), shared with `launch-responses.html`; `class`
  uses the same option ids as the application and the WoW Forever poll. The gate is
  `home.html`'s, bouncing to `index.html`. Reached from the landing page and a card on
  `legacy/home.html`; not in the `legacy/` nav, like `applications.html`.
- **`launch-responses.html`** *(root, officers only)* — review of the launch poll. Filter
  chips per raid group, plus *Returning from TBC* (members with a TBC main linked to their
  Discord), scope everything below them except the group table: headline numbers
  (responses and updates this week, tanks / healers / DPS with how many more could cover each on
  off spec, % expecting 60 on 9 December, % with a class decided); a table of each raid group by
  main spec (off-spec cover alongside) with how many expect to be 60, always every group; a
  class × main spec grid and a main × off spec grid; bars for level-60 readiness, professions
  and class; who each member wants to raid with, and their planned alts; and, mirroring the
  form's last section, *Everything else*: PvP plans and every "Anything else?" note. Then one card per
  member (class · spec / off spec ·
  60 by 9 Dec · group · who they raid with, every answer behind a toggle, their linked TBC main if any, and
  Delete). A member who opens it is sent to `launch.html`. The gate is cosmetic; the routes
  are `RequireOfficer`.
- **`forever-roster.html`** *(root, any signed-in tier)* — the **WoW Forever guild roster**,
  live from Blizzard (`GET /api/forever/roster`): character, level, class, guild rank and
  player. Blizzard sends ranks as numbers; `FOREVER_RANKS` in `menu.js` names them (Guild master,
  Officer, Member, Initiate) and needs changing if the ranks are renamed in game. The list is filtered by level 60 (the default), everyone, your own, or class, and searchable by
  name or player. Clicking a row opens the character's live gear underneath, with Wowhead
  tooltips. For **officers**, ticking up to four characters opens **Compare gear** above the table: their gear
  slot by slot in columns, a slot where everyone wears the same item with the same enchant
  dimmed (or hidden with *Only differences*), and an *Overall* line counting epic, rare and
  uncommon pieces and enchanted slots, since Blizzard gives Forever items no item level. The
  ticked characters live in the URL (`#compare=slug,slug`), so a comparison can be shared
  as a link. It reads the same equipment route as the gear row, so there is nothing new on
  the API. Officers only, and cosmetically so: the tick boxes and panel are hidden from members
  and a `#compare` link does nothing for them, but a member can still open each character's
  gear one row at a time, so there is nothing for the API to refuse. **That's me** claims an unclaimed character as yours and **Not me** lets it go;
  a character someone else has claimed is an officer's to change. Officers also get
  **Refresh from Blizzard**, which skips the roster cache. Teams aren't shown here.
  The open row also lists the character's **loot**: what it has won, and the items it bid
  on and lost (its bid, and who took it), read once from `GET /api/forever/loot` on the
  first row opened.
- **`forever-teams.html`** *(root, officers only)* — assigning Forever characters to the two
  raid teams: **Iron**, the sweaty parsing group, and **Storm**, the semi-hardcore one, each
  with its own bench. The launch poll asks for those groups by their old names (`sweaty`,
  `semi`). Five columns: unassigned (level 60 by default, or everyone, and searchable), Iron,
  Iron bench, Storm and Storm bench, each team with a tank / healer / DPS tally. A card is
  moved by dragging or by its team menu, and an officer sets its **role** there too: the role
  is the officer's call, not the poll's. Each change saves at once (`PUT
  /api/forever/characters/{slug}`). A card shows its linked player's poll answers: spec and
  off spec, their main if it's another class, and which team they asked for, in amber when
  it isn't the one they're on. **link to a player** links an unclaimed character, or fixes a
  wrong claim, from a list of every member and poll respondent. A character that has left
  the guild stays on its team, dashed, until an officer moves it. A member who opens the page
  is sent to the roster. The gate is cosmetic; the routes are `RequireOfficer`.
- **`forever-split.html`** *(root, officers only)* — divides one 20-man Raid-Helper signup into
  two even **10-mans**. It opens on the nearest upcoming **Iron** or **Storm** signup (one that
  started up to three hours ago still counts); the team buttons jump to that team's nearest, and
  the dropdown offers every upcoming signup, then recent ones. An event's team is the Discord
  channel it was posted in (Raid-Helper's `channelName`): `#iron-signups` or `#storm-signups`,
  named in `TEAM_CHANNELS` on the page, so a renamed channel is renamed there too. The title
  plays no part. A signup in any other channel shows only under **Any signup**. Each signup is matched to
  a Forever character by the Discord id that made it (its owner) or else by name, and the role
  an officer set on `forever-teams.html` decides tank and healer over the one signed up under;
  DPS split melee/ranged from the signup, then spec and class. A raider who isn't on that raid's
  team there is tagged with the team they are on. **Auto-split** deals firm signups role by role
  to whichever group has fewer of that role, then of that class; tanks and healers go first, so
  past 20 it's DPS left in the pool. Tentative and bench stay out until dragged in. The two groups are
  laid out as one table, a **row per role** (tanks, healers, melee, ranged) and a column per
  group, with each row's two counts beside it in amber when they differ. Drag to move, drop
  onto a name to swap, double-click to send back. Dropping a raider into another role's row
  makes them count as that role for this split (a bear signed up as melee), tagged with what
  they signed up as. **Copy groups** puts both groups on the clipboard, role by role. The
  split, role changes included, is kept per event in this browser's `localStorage`
  (`forever_split:<eventId>`), nowhere on the server. `#event=<id>` links a signup. Reads only: the Raid-Helper proxy and `GET
  /api/forever/teams`, whose officer gate is the real one; without it the page falls back to
  Raid-Helper's roles.
- **`forever-loot.html`** *(root, any signed-in tier; writes are officers only)* — the
  **WoW Forever loot log**, the TBC `legacy/loot.html` and `loot-history.html` in one page.
  Everyone sees every award newest first — item (a Wowhead Forever tooltip when it has an
  id), winner in their class colour or *Disenchanted*, when and by whom, and the bids behind
  a toggle — and can search it by item, winner or bidder. **Officers** also get the two cards
  that write: **Import from Gargul**, the same *Detailed (JSON)* `/gl export` paste the TBC
  log takes, and **Add an award by hand**, with the winner picked from the Forever roster,
  plus a delete on each row. The cards are hidden from members cosmetically; the routes are
  `RequireOfficer`. Forever loot is its own tables, never the TBC log, history or stats.
  The Gargul import is written against the TBC export's shape and has **not** been tried
  with a real Forever export yet: if Forever's Gargul names winners differently, the name
  matching (below) is the place to adjust.
- **`photobook.html`** *(root, any signed-in member)* — the guild photobook.
  **Upload a photo** opens a dialog for a screenshot or photo and an optional caption. Dropping
  or pasting (Ctrl+V) an image anywhere on the page opens it with that image already in; dragging
  a file in opens it to aim at, and dragging back out closes it again. A touch screen gets a tap
  prompt instead. A refused upload keeps the dialog open with the reason. The page resizes it to 1600px (plus
  a 480px thumbnail) and re-encodes it as JPEG before sending, which also strips EXIF, phone
  GPS included. The API runs it past OpenAI moderation and either refuses it (nothing is
  kept), holds it in the **Review queue** tab (borderline scores, or flagged only for
  violence), or publishes it, then a small vision model
  picks tags from a fixed list, plus where it was taken and which boss it shows (from
  `PhotoPlaces`: raids and their bosses, world bosses, dungeons, battlegrounds, cities and
  zones — Classic's dungeons, battlegrounds, cities and zones, which Forever keeps, plus
  Forever's new ones and its launch raids: Onyxia's Lair, Barrow Deeps and Hyjal Summit). It uses the strongest clue there is, and says which: a place name on screen (the
  minimap), a name floating over an NPC ("Stormwind City Guard"), a landmark it recognises, or
  the caption — so it works on screenshots taken with the interface hidden. Those AI picks show dashed
  with a ✦ until someone reviews them — **Looks right** confirms them, **Fix them** opens the
  editor — and a **✦ Needs tag review** chip over the grid finds the ones nobody has. The book runs newest upload first, in justified rows that keep
  every photo's own shape (`justify()`, sized from each photo's stored width and height, never
  taller than the target row height); the caption and uploader show on hover, or always on a
  touch screen, with the place and boss. Filter it by tag, by place (only places in use,
  grouped by kind), and by boss within a raid. A photo opens in a full-screen lightbox that steps through
  whatever the grid is showing — arrows, ←/→, or a swipe — showing the thumbnail at once and
  sharpening to the full image, with a side panel (below the photo on narrow screens) for the
  uploader, where (place and boss) and tags (all of which link back to the filters), the AI
  description and the moderation result. Editing the caption, place, boss and tags sits behind
  **Edit**; **✦ Re-tag with AI** runs the tagging again with the current prompt; a held photo
  carries **Approve and publish**; and there's **Delete**. A **Tag
  accuracy** tab scores the AI against review, on reviewed photos only: tag precision (of the
  tags it suggested, how many were kept) and recall (of the tags photos ended up with, how many
  it had suggested), per tag and overall, and how often its place and boss picks — "none"
  included — survived review, were changed, cleared, or filled in where it had nothing, with the
  place picks also split by the clue the AI used, to show whether scene-only guesses hold up.
  Its **Re-tag every photo** re-runs the tagging on every stored photo, one at a time with progress
  and a Stop, for after a prompt or place-list change. A **Rejected** tab lists everything the content check refused — refused
  uploads and refused caption edits — with who tried, when, the caption, the flagged
  categories and the top scores, newest first, each with **Dismiss**. There's no image there:
  a refused one is never kept. Images are fetched with the session and shown as object URLs, since an
  `<img src>` can't carry the Bearer token. Every member can browse the book and upload, but a
  member's **Edit**, **Delete**, **Looks right** and **Fix them** show only on their own photos;
  their queue tab is **Your held photos** (just their own, and only when there are some), and
  **Approve and publish**, **✦ Re-tag with AI**, and the **Rejected** and **Tag accuracy** tabs
  are officers'. Hiding those is cosmetic; the API enforces it (see *Photobook* under the routes).
- **`home.html`** — the TBC tools hub: a welcome hub with a hamburger, a **Switch to WoW Forever tools** button,
  menu and app cards. Open to any signed-in tier.
- **`logs.html`** — the **Warcraft Logs** app: the guild's uploaded reports
  (newest first). Each report expands on click to reveal links opening that raid on
  Warcraft Logs, **tbc-audit**, and **This Is Fine** (the latter two audit gear,
  enchants and consumables). Any signed-in tier.
- **`board.html`** — the Lady Vashj assignment board (**officers only**); `app.js`
  + `styles.css` power it. Imports rosters from Raid-Helper, and **saves/loads**
  the whole board (roster + slot counts + assignments + hand-placed orb
  **positions**) to the backend per raid. Orbs auto-lay-out along the range arcs
  and the healer circle, but an officer can **drag any orb** to reposition it
  freely on the arena; the moved positions ride along in the saved snapshot.
- **`groups.html`** — **2 group organisation** (**officers only**): the guild runs
  the same raid twice at different times — one Raid-Helper signup for **mains**, a
  second for **alts** — so this page loads *both* signups, resolves them against
  the roster links, and splits them into two 25-man groups by drag-and-drop or one
  **Auto-allocate** press (balancing tanks / healers / ranged / melee, spreading
  classes, and evening **mains against alts** so each raid draws a like number of
  each). Roles come from the **role the raider signed up under** in Raid-Helper
  (`roleName` — Tanks / Healers / Melee / Ranged), matched to each character by class;
  it's what settles a feral bear tank from a cat, or a shadow priest whose spec the
  roster never recorded, where a spec/class guess falls back only when no signup names
  that class. Each group's tally heads its **Mains** and **Alts** lines with that
  group's count of each. Dropping one chip **onto another swaps their places** — the way to
  trade a pair or rebalance two *full* groups, since a swap leaves each group's
  headcount unchanged where a plain drag onto a full group is refused; two characters
  of the **same raider** may trade too, flipping which group (which raid) their main
  and alt each play in. **One person holds at most one slot per group**: someone
  signed up to
  both raids contributes a chip per character they own and takes a slot in each
  group, never two in the same one. Identity is the **Discord user id** the
  Raid-Helper signup carries, matched against `Member.discordUserId` — so a
  raider is recognised even when they sign up on an alt the roster has never
  seen; a character-name match against `/api/members` is the fallback for a
  signup with no user id. A signup that matches no member is flagged `UNLINKED`
  on its chip, though its Discord id still pairs that person's two signups so
  they can't be double-booked either. Someone signed up to only one raid appears as their main. Only **max-level** characters (level 70, the current expansion cap — `LEVEL_CAP` in `groups.js`) are pooled, so a raider's sub-cap bank and leveling alts don't clutter the picker; a character whose level was never synced (0/unknown) is kept rather than dropped. An **item
  check** answers "who has Dragonspine Trophy, and which group are they in?":
  type any comma-separated item names and every wearer is pilled on their chip
  and listed by group, read from each character's latest gear snapshot via
  `/api/items/list`. The arrangement is saved in the browser (`localStorage`),
  not on the server.
- **`attendance.html`** — **attendance** app (**officers only**): imports a
  Warcraft Logs report and marks its guild-tagged players present. Characters not
  yet linked to a member are created **unclaimed** for the roster to adopt.
- **`loot.html`** — **loot** log (**officers only**): every awarded item, saved to
  the guild database. Paste a **Gargul** export to import a whole raid night at once —
  winners (class-coloured), disenchants, and every bid (stored per-character as rolls);
  re-importing is idempotent (deduped on Gargul's per-award checksum). One-off items
  can still be added by hand. Awards stand alone — they don't need a raid event.
- **`members.html`** — **roster & alts**, readable by any signed-in tier and
  **editable by officers only**: the Discord↔main↔alts identity links; set mains,
  add/reassign characters, and **claim** the unclaimed characters that attendance
  & loot create. Everyone else sees the same lists with every control that writes
  hidden — the API is what enforces it, since both GETs take any session while
  every write stays officer-gated (or self-only).
  **Import from Discord** seeds the roster
  by creating a link row for every Discord member holding the member or officer role
  (needs the bot token below), so officers don't have to wait for each raider to
  sign in first.
- **`character.html`** — the **character sheet**, open to any signed-in tier:
  one character's raid setup (class/spec/role), the gear it last raided in —
  every item with its **enchant and gems** — plus everything it has won, every
  roll it has made, and its attendance, with an alt switcher across the member's
  characters. Each won or rolled item carries a **P2 / P3 tag** where the loot sheets
  place it (the shared `LootPhases` classifier the loot-stats toggle uses), so a phase
  is legible per item; an item the sheets don't list shows no tag. Reached from a name
  anywhere on the roster, loot history or loot
  stats; opened bare (`character.html`) it resolves to your own main. **Spec** can be
  set by hand from the header (owner or officer) — for a character no log has reported
  a spec for yet, or when the log-derived one is wrong; a later attendance import can
  still overwrite it from a log, the same as the roster editor's spec field.
  Gear comes from two places. The attendance import stores a **Warcraft Logs**
  snapshot per character per report (see below), so the sheet reads the database and
  older nights stay browsable in a picker. And a **Refresh gear** button (owner or
  officer) pulls a fresh snapshot on demand, so gear isn't frozen at the last night
  they raided with us: it tries **Blizzard's live equipment** first (whatever they're
  wearing now, no raid needed) and falls back to the character's most recent Warcraft
  Logs report anywhere — a pug or another guild counts. A live Blizzard snapshot is
  labelled as such and has no log link. The log names each
  item and spells out its enchant ("+7 Spell Power and +4 Critical Strike") —
  that text exists nowhere else, since an enchant id is not a spell id — while
  **gems** arrive as bare item ids and are named by **Wowhead**, which also
  supplies every hover tooltip. `WOWHEAD_DOMAIN` in `menu.js` selects the
  Wowhead database by where the page lives: `tbc` under `legacy/` (the expansion
  the Anniversary realms are on, changed as they progress) and `forever` for the
  WoW Forever pages at the root. Neither database has the other game's items. Item names link to `item.html`, not out to Wowhead. A slot can list more than one item: `playerDetails` covers the whole
  night, so a mid-raid swap shows up as "also worn".
- **`item.html`** — the **item page**, open to any signed-in tier: which guild
  characters have the item equipped in their latest logged raid (a gem matches the
  piece it is socketed into), how many times it has dropped, who it was awarded to
  and every roll on it, plus its icon, hover tooltip and a Wowhead link. Every item
  name on the site links here — the loot log, loot history, loot stats, and each
  item, gem and "also worn" entry on a character sheet.
- **`forever.html`** — the **WoW Forever poll**, open to any signed-in tier: a short
  interest survey ahead of a possible move to WoW Forever — whether you're playing,
  faction, role, race (the vanilla eight plus **Skyborne**, the new race, playable by
  either faction), preferred class, what you're looking forward to, server type,
  commitment, and whether you'd stick with the guild, plus a free-text comment. One
  response per Discord user, editable — a re-vote upserts, it doesn't pile up. Everyone
  who can open the page sees the **running tallies** (a bar per option) and the anonymous
  comments; the raw per-person answers stay private from the rank and file. **Officers**
  get an extra drill-down section on the same page — *Who voted for what* — listing, per
  option, who picked it, plus each comment attributed to its author. Voters show as their
  WoW **main** (resolved from their Discord id and linked to the character sheet), not their
  Discord name, falling back to the Discord name only where no main is linked. The section
  is hidden for non-officers and its data comes from an officer-gated route, so it's the
  API that keeps it private, not the page. The question set lives entirely in
  `forever.html`'s `QUESTIONS` array — the backend (`/api/poll`) is generic and tallies
  whatever it's sent, so tweaking a question is a frontend-only edit.
- **`sheet.html`** — a read-only `<iframe>` of the guild's loot / BIS sheets
  (`SHEET_DOCS`, one per phase with a button to switch between them), open to any
  signed-in tier. Reads the live sheets via their "anyone with the link" share
  setting, so the sign-in gate here is for the app's flow, not a data barrier.
- **`loot-prio.html`** — **loot prio** (**read-only to any signed-in member**; the
  Gargul export, text copy, per-item mutes and the **Update Blizzard gear** button are
  **officer-only**): the join between the
  loot sheets and who is actually raiding. Pick one Raid-Helper signup and a raid
  — **Black Temple** or **Mount Hyjal** from the P3 sheet, **Serpentshrine
  Cavern** or **Tempest Keep** from the P2 one — and every boss's items come back
  with the characters signed up that hold prio, in the sheet's own order. Both
  sheets write prio as **spec tokens**
  (`Cuffs of Devastation → Arcane > Balance > Ele > Destro`); the shared
  `loot-sheet.js` maps
  those to specs (`SPEC_TOKENS`) and matches them against the spec each raider
  signed up with, falling back to the spec a Warcraft Logs import last saw for
  that character. The name Raid-Helper carries isn't trusted outright: when it
  matches a roster character that character holds the prio, but when it doesn't
  (a Discord nick, an alt spelled differently, a bare class) the **Discord id**
  resolves the member and the **class the signup names** picks the character of
  theirs it fits — their main breaking a tie — so the loot the page shows lands on
  the character who would actually take it, with the **HAS** / **WON** pills keyed
  to it. A **tank** row names the *role*, not the class (Raid-Helper sends `Tank`),
  so there the **role signed up under** picks the character — their prot-paladin
  *Teroz*, not a same-named *Tero* alt that would otherwise bind by name and leave
  them class-less. A *status* row (Tentative/Bench) names no class, only a spec, so it picks
  by spec instead: an ambiguous spec — `protection`, `holy`, `restoration`, each
  held by two classes — must not be guessed into a class, or a tentative prot
  paladin reads as a warrior and rolls on the wrong prio. P2 spells the same specs out where P3 abbreviates
  (`Retribution` for `Ret`, `Feral Tank` for `Bear`), so one table carries both —
  its longer keys are matched exactly before any P3 key is tried as a substring.

  Two of the guild's tokens are ambiguous as text — `Resto` is the druid *or* the
  shaman, `Holy` the paladin *or* the priest — and the sheet settles them with
  **cell colour**: every token is filled with that class's colour. So the page
  reads the tab's **embedded view** (`/sheet/loot`, which keeps the fills) rather
  than the CSV export (which doesn't), maps each fill to a class
  (`SHEET_CLASS_FILLS`, nearest-colour so a shade off still lands) and narrows the
  token to it. That is what lets *Bracers of Martydom* (`Holy` in white → priests)
  and *Howling Wind Bracers* (`Resto` in blue → the shaman) come out as different
  people, and why a repeated chain like `Holy > Resto > Holy > Resto` reads
  correctly as pally, resto sham, priest, resto druid. If the embedded view ever
  stops parsing the page falls back to the CSV, says so in its status line, and
  marks the tokens it can no longer separate with a `?`. A token the table doesn't
  know is reported rather than silently dropped.
  `MS > OS` items are shown as open to everyone. Each candidate carries **HAS**
  (already wearing it, from the gear snapshots) and **WON** (already awarded it); a
  tie inside a tier still breaks on who has won least in the last 28 days, though
  that count is no longer shown as a pill. **Copy as text** dumps the whole plan for
  pasting into Discord. Which tabs make up which raid is `RAID_TABS` in `loot-sheet.js`.

  At the top, **What you can roll on** runs the *signed-in user's own* character —
  the one they signed up with tonight (found by the session's Discord id against the
  roster, then narrowed to this raid's signup, so alts they didn't bring stay out) —
  over the same parsed sheet and lists the items on this raid they hold **named** prio on and
  don't already have — `MS > OS` is left out, since the point is where you actually
  have priority. The items are grouped by how many raiders actually stand in front —
  **prio 1** is where they're first in line (listed inline), and each **prio 2+** tier
  puts every item on its own line with the **raiders signed up tonight** who outrank
  them on it named underneath, each coloured by class and linking to their character
  page. Those contenders are read off who is *here*, not off the sheet's class tokens:
  a higher tier nobody signed up for puts no one in front, so the item counts as prio 1,
  and anyone already holding the item is left out. It is what makes the page worth
  opening for a member, not just an officer. Each character named in this summary carries two
  **BIS-guide links** — the Wowhead and Icy-Veins Phase-3 (Black Temple / Hyjal)
  best-in-slot guides for its detected spec, from `RH.bisGuides` in `menu.js`.
  Officers can **mute** a character on a single item with the ✕ beside their
  name — persisted server-side (`/api/loot-prio/exclusions`) and scoped to the raid
  being shown, it drops that character from that one item across this raid (the tier
  list, the text copy, the Gargul export, and everyone's personal section) until an
  officer lifts it from the *Muted here* line. Scoping it to the raid keeps a tier
  token that drops in both raids of a phase from carrying the mute across.
  The built list is cached in `localStorage`, so a mid-raid reload restores it
  instantly with no refetch; **Refresh** re-reads the sheet and signup. **Update
  Blizzard gear** (officer-only) refreshes the gear snapshot for every signed-up
  character in one go (`/api/characters/sheet/refresh-bulk`, Blizzard-first) and
  rebuilds, so the **HAS** pills read off current gear rather than the last night
  each raider logged with us. The two sheets
  are shaped differently and the entry says so: a P3 raid is **one tab** that
  banners each boss inside it, a P2 raid is **one tab per boss** (plus its trash
  tab, plus the shared tier-set tab) and each names the section it belongs to. A
  P2 boss tab writes its tier drop as the bare token (`Vanquished Defender`) and
  leaves the slot to the boss, so the entry also carries a `tierSlot` that expands
  it to the real item (`Gloves of the Vanquished Defender`); the tier-set tab
  banners the slot itself and needs none.

  **Tier tokens** get special handling, because a token drops as one item and is
  redeemed into a class-specific piece: the sheet names the token (`Chestguard of
  the Forgotten Conqueror`), but the winner wears the piece (`Lightbringer
  Chestguard`), which is all the gear snapshots see. `TIER_TOKENS` in `loot-sheet.js`
  maps each token to the item ids of every class piece it turns into, so **a raider
  wearing the upgrade counts as holding the token** — HAS fires, they are struck out
  and prio moves past them on the page. The match is
  per class and per slot: a paladin holding the Conqueror shoulder is detected by the
  paladin shoulder piece, not the priest's or a helm. P3 names its tier tokens in
  full; P2's shared tier-set tab writes them bare under a slot banner (`Tier sets —
  Helms` → `Vanquished Champion`), so `loot-sheet.js` rejoins banner and label into
  the real item name (`Helm of the Vanquished Champion`) before parsing — otherwise
  all five slots collapse to one lookup and never resolve to an item id.

  **Gargul SR string** turns the plan into a soft-reserve import. It **does not name
  raiders**: instead of resolving the sheet's chain down to whoever is signed up, each
  item is reserved under its **priority chain as the reserver name** — the tokens the
  way the sheet wrote them, tiers joined by `>` and ties by `=`
  (`resto druid > holy priest = holy paladin`). Gargul shows that string against the
  item when it drops, and the loot master reads the prio straight off it and applies
  judgement to who is actually in the room. Attendance, per-item mutes and who already
  holds the item don't enter into a list of specs. An item the sheet leaves open (bare
  `MS > OS`, a named chain that opens to the room after it, or a row with no chain) is
  filed under `MS > OS`. Items that share a chain merge into one reserve entry, since
  Gargul keys reservers by name.

  This differs from the on-screen walk, which still resolves the chain to the raiders
  holding each item tonight (top tier minus anyone who already has it, dropping a tier
  when one empties). The page is the officer's view; the export is the prio the loot
  master applies by hand.

  The string is `base64(zlib(JSON))` — the current format from Gargul's
  `Classes/SoftRes.lua` (`importGargulData`), not the CSV one it warns is
  deprecated. `CompressionStream('deflate')` supplies the zlib wrapper
  `LibDeflate:DecompressZlib` expects. `class` is always `priest` (Gargul rewrites any
  class it doesn't know, and a prio chain is not one). Item **ids** come from
  `POST /api/items/resolve`, because the sheet carries names only. `plusOnes` is
  0 for everyone since we track none — Gargul asks before overwriting plus-ones
  it already has, and the page says to answer **No**.
- **`my-priority.html`** — **my raid loot priority** — what can I roll on (**open to any signed-in member**;
  the only officer-only affordance is the *View as* picker): the member-facing twin of
  `loot-prio.html` with **no Raid-Helper signup**. Pick a raid and every boss's
  items come back with a badge on each one saying whether *you* can roll on it —
  your **named prio tier** where the sheet names your spec, or open **MS > OS** for
  anything the sheet leaves open (either `MS > OS` outright or a named chain that
  opens to the room after it). Eligibility is your own roster characters (all of
  them, found by the session's Discord id — not narrowed to a signup) run against
  the sheet with the same `SPEC_TOKENS` / `matchesSpec` the prio page uses. An item a
  character **already holds drops out** — you wouldn't roll on gear you have — judged
  by the same HAS check the prio page uses (tier tokens counted as their redeemed
  piece); an item every character owns reads **You have this** rather than a roll. A
  member with more than one character gets a **Character** dropdown (their main the
  default) and the whole page — badges and the summary — is about the one they pick;
  with a single character there's nothing to choose and the dropdown is hidden. Up
  top, **What you have prio on** is the same by-tier personal summary `loot-prio.html`
  shows — but with no signup there are no raiders to stand in front of you, so each
  **prio 2+** item names the **classes and specs** ahead of you off the sheet rather than
  the signed-up raiders `loot-prio.html` can name. It needs no event picked, and it leads with a **Detected as** line
  naming the spec each character's prio was worked out from and a note to take a wrong
  one to an officer. Each **Detected as** chip carries two **BIS-guide links** — the
  Wowhead and Icy-Veins Phase-3 (Black Temple / Hyjal) best-in-slot guides for that
  character's detected spec (`RH.bisGuides` in `menu.js`); a character with no detected
  spec gets none. A **only what I can roll on** toggle
  hides the items your specs can't take (and the ones you already have); officers can
  point the whole page at another raider with **View as**. It reads the mutes an
  officer set on `loot-prio.html` (`/api/loot-prio/exclusions`) so a muted character
  drops from their own list, but sets none — there is no Gargul export, text copy or
  mute control here. The built list is cached in `localStorage`. `my-priority.js` is
  the page; all the sheet reading and matching is the shared `loot-sheet.js` (below).
- **`loot-sheet.js`** — the *pure* half of the loot-sheet machinery, shared by
  `loot-prio.js` and `my-priority.js` (both load it after `menu.js`). It fetches a raid's
  tabs through `/sheet/loot` and parses them into bosses → items → prio tiers
  (`RAID_TABS`, `parseRaidTab`, the colour-fill class inference `SHEET_CLASS_FILLS`,
  the tier-token table `TIER_TOKENS`), maps sheet tokens to specs (`SPEC_TOKENS`)
  and matches them against a character (`matchesSpec`), and shapes a member's roster
  characters for that matcher (`buildCharsFor`). No page DOM, no signup, no per-page
  state — it depends only on `menu.js`. The two pages add their own rendering on top:
  `loot-prio.js` joins it to a Raid-Helper signup, `my-priority.js` runs your own
  characters against it. Kept as plain globals (there is no module system here), so
  it must load before either page script.
- **`menu.js`** — shared session helpers, the `API_BASE` constant, the hamburger
  menu, the item-link helpers (`itemLink`, `loadWowhead`, `SLOT_ORDER`,
  `WOWHEAD_DOMAIN`) every page renders items with, and the **`RH`** module: the
  Raid-Helper event fetchers (`listEvents`, `fetchEvent`, `mapSignups`), the
  class/spec tables, the role classifiers (`isTank`/`isHealer`/`isRanged`) and the
  draggable-chip markup shared by `board.html` and `groups.html`. It is one `RH`
  object rather than bare globals because `app.js` declares names like
  `CLASS_COLORS` itself — a global of the same name here would be a duplicate-
  `const` SyntaxError.

### Asset caching

Assets are referenced with plain URLs — no `?v=` stamps. **Changing `menu.js`,
`app.js` or `styles.css` is a one-file change; no HTML needs touching.**

GitHub Pages serves every file, HTML included, with `Cache-Control: max-age=600`
plus an `ETag`. So a stale copy lives at most ~10 minutes, after which the
browser revalidates and gets a cheap `304` or the new bytes. Version stamps in
the HTML wouldn't shrink that window — the *HTML* carrying the stamp is cached
for the same 600s — so they only cost a rewrite of every page per JS change.

The one real exposure is skew: a page loaded fresh can pull a `menu.js` cached
up to 10 minutes earlier. Keep that in mind for a change that breaks the
contract between HTML and `menu.js` (renaming `API_BASE`, changing what
`renderNav` expects) — ship it, wait out the window, then rely on it. For
anything urgent, a hard refresh (Ctrl-F5) bypasses the cache immediately.

The same window is why `styles.css` and the JS stayed at the **root** when the apps
moved under `/legacy/` (see *Site layout*). For ten minutes after that ship a browser
could still be holding the pre-move `home.html` at the root, which asks for
`styles.css` and `menu.js` as siblings; leaving them there means such a page renders
rather than losing its CSS and nav. A root `<page>.html` is a redirect stub now, so
the same skew can also serve someone the old real page one last time — harmless, it
still works.

Every page reaches the backend through `API_BASE` — defined once, in `menu.js`, and
resolving to `http://localhost:8080` on localhost and `https://wooback-vash-api.fly.dev`
everywhere else. It is the only place the backend host is written down.

## Backend (`server/WoobackVash.Api`)

A .NET 8 Minimal-API app (EF Core + Npgsql). Routes:

- **Discord OAuth** — `/auth/login`, `/auth/callback`. Reads the signed-in user's
  guild roles and issues an HMAC-signed session token whose `officer` flag records
  their tier. The token format is `base64url(payload).base64url(HMAC)` with payload
  `{ uid, name, officer, exp, iat }`; pages decode it client-side.
- **Session renewal** — `POST /auth/refresh`, any valid session. Returns a token
  with a fresh `exp` (same uid/name/officer, original `iat`), so an active raider
  is never bounced back to Discord. `menu.js` calls it on page load once a session
  is past the halfway point of its window. Sessions last `Session:TtlSeconds`
  (7 days) and can be renewed until `Session:MaxLifetimeSeconds` (30 days) after
  the original sign-in — that cap is what bounds how stale the `officer` flag can
  get, since roles are only re-read at login.
- **Raid-Helper proxy** — `GET /v4/*`, any valid session. The Raid-Helper token is
  attached server-side (`RaidHelper__Token`) and never reaches the browser. Opened
  from officer-only to any member so the now member-visible `loot-prio.html` can read
  a signup; the events it exposes are the guild's own (board/groups still gate their
  *pages* to officers).
- **Warcraft Logs proxy** — `GET /wcl/reports`, any valid session (logs are
  public). Server-side v2 API credentials, a cached report list (officers can
  force a refresh), and an officer-only `/wcl/ratelimit` budget check.
- **Persistence** (officer-gated) — `/api/board` (save/load the board snapshot as
  jsonb), `/api/members` + `/api/characters` (Discord↔main↔alts identity links,
  incl. `?linked=false` for unclaimed characters, `POST /api/members/import-discord`
  to seed link rows from the guild's member/officer roster via a bot token, and the
  guild-roster import — `POST /api/characters/sync-guild` stamps each character's guild
  and **level** (both also carried on each character in the `/api/members` payload) and
  stages the roster names we hold no character for into a scratch table, which
  `GET /api/characters/import-candidates` lists and `POST /api/characters/import-guild`
  turns into unclaimed characters (guild fields stamped, gear pulled per the sheet's
  refresh) for the ones an officer selects),
  `/api/loot` (awards; `POST /import` bulk-loads a Gargul export, deduped on checksum),
  and `/api/attendance` — `POST /import` pulls a WCL report's guild-tagged roster
  into present rows (creating unclaimed characters), with `GET /events` and
  `GET ?code=` to browse it. The same import makes a second WCL call for the
  report's `playerDetails`, storing each character's **gear snapshot** (items,
  enchants, gems) for that night and refreshing their spec/role; a failure there
  is reported back but never costs the attendance rows.
- **Character sheet** (any signed-in session) — `GET /api/characters/sheet`
  (`?id=`, `?name=`, or nothing for the caller's own main) returns the character,
  its alts, the newest gear snapshot with the list of earlier ones, its loot,
  rolls and attendance, and `canRefreshGear` / `canEditSetup` (both owner-or-officer —
  whether the caller may refresh gear and set the spec by hand);
  `GET /api/characters/sheet/history?id=&code=` returns one earlier snapshot.
  `POST /api/characters/sheet/refresh?id=` (**owner or officer**) refreshes gear on
  demand: Blizzard's live character-equipment route first, falling back to the
  character's most recent Warcraft Logs report when Blizzard has nothing. A snapshot's
  `Source` is `"wcl"` or `"blizzard"`; a Blizzard row is keyed by a `"blizzard"`
  sentinel report code, so it stays a single live row per character.
  `POST /api/characters/sheet/refresh-bulk` (**officer only**) is the same refresh over
  a whole signup: a `{ "ids": [ … ] }` body of character ids (the ones `loot-prio.html`
  resolved from a Raid-Helper signup, capped at 60) each run that Blizzard-first/WCL-fallback
  path and commit on their own, so one character failing never sinks the rest; it returns
  `{ total, updated, results: [{ id, name, ok, source, note, error }] }`.
  `POST /api/characters/sheet/spec?id=` (**owner or officer**) sets the character's
  spec from a `{ "spec": "…" }` body — a blank value clears it back to unset. A later
  attendance import can still overwrite it from a log.
- **Item page** (any signed-in session) — `GET /api/items?id=` or `?name=` returns
  the item (name, icon, quality, item level), who has it equipped in their latest
  gear snapshot, how often it dropped, and every award with its rolls. An id also
  picks up hand-typed awards that carry only the name, so both reach one page.
- **Loot stats** (any signed-in session) — `GET /api/loot/stats` is the loot "Hall of
  shame" (`loot-stats.html`): every leaderboard and one-off record — most rolls lost,
  best and worst luck, the greediest, rivalries, the most-disenchanted item, the item
  the guild fights over most — aggregated server-side from the whole award/roll history
  and returned as ready-to-render cards (typed refs for names, items and plain text).
  Each card carries both a joke `blurb` and a plain `desc` line saying what the number
  actually measures. The page is a pure renderer; all the copy, thresholds, ranking and
  formatting live in `Api/LootStatsEndpoints.cs`. The **competitive** cards — win rate,
  most rolls lost, dry spell, the 99 club, death by inches, cheekiest win, so close, and
  the nemesis/taxman/rivalry web — count **main-spec rolls only** (an unclassified bid
  counts as main-spec); an off-spec bid plays a lower-priority game where its number isn't
  comparable, so folding it in was misleading. The dice-luck cards (100s, 1s, average,
  spread), the greed/attendance cards and the win counts still read every roll, and the
  off-spec/robbery cards stay about off-spec by design. A **P2 / P3 / All** toggle on the page passes `?phase=p2`
  or `?phase=p3` (anything else, including the default, is the whole history), narrowing
  the hall of shame to one of the two raids the guild runs at once. An award records no
  phase, and item level can't recover it — SSC/TK's final bosses drop ilvl-141 gear that
  BT/MH sits on too — so the split reads two **baked item-name sets** (`P2Items` /
  `P3Items` in `Services/LootPhases.cs`, shared with the character sheet's tag below):
  an award is in a phase when that phase lists its item, matched on a folded name. The
  sets are the loot sheets' item column lifted once, since a raid's drop table never
  changes — **regenerate them from the sheets when the guild changes raids** (a code
  change either way). An item neither set carries — an off-list drop, or a name typed a
  little differently — shows only in the All view.
  `GET /api/loot/history` (also any session) is the same
  rows newest-first that back the read-only `loot-history.html`. Ignored characters and
  their rolls are out of both.
- **Loot-sheet proxy** — `GET /sheet/loot?doc=&gid=`, any valid session (opened from
  officer-only now that `loot-prio.html` is member-visible). Returns one
  tab of one of the guild's Google loot sheets (cached 10 min per doc/tab/view)
  for `loot-prio.html`. `?doc=` names a phase — `p3` (the default, so an older
  client keeps working) or `p2` — and must be a key of `LootSheet:Docs`;
  `?format=html` (the default) is the embedded view, which keeps the cell colours
  the sheets encode class in, and `?format=csv` is the plain export, ~9 KB against
  ~140 KB but with no formatting at all. There
  is no credential here — the docs are link-shared, so both answer an
  anonymous GET; the proxy exists only because Google sends no CORS header. The
  document ids are `LootSheet:Docs` in `appsettings.json`, the same docs
  `SHEET_DOCS` in `sheet.html` embeds — **change both together**, and keep
  their General access on "Anyone with the link → Viewer" or both pages break.
- **Item-name lookup** — `POST /api/items/resolve` `{ names: [...] }`, any valid session,
  max 500 names. Returns `{ resolved: { name: id }, unresolved: [...] }`. Bridges the
  loot sheet (names) to ids — the Gargul soft reserve is keyed by id, and every item on
  the prio page needs one to show a Wowhead tooltip. Opened from officer-only when the
  page went member-visible; the ids come from the static item table and are cached, so a
  member can't outspend the budget the first build already did. Blizzard's item search on
  the **static** classicann namespace (`Blizzard:StaticNamespace`) — TBC's item
  table, so "Cuffs of Devastation" is 30870 and not the retail item that reused the
  name. That search is fuzzy, so results are re-matched against the name asked for:
  exact, then one-typo (the sheet has a few — `Bracers of Martydom`,
  `Antonida's Aegis`, `Mymidon's Treads`), then again with trailing words dropped,
  which resolves annotated rows like `Shroud of the Highborne Healer Prio`. The
  Warglaives are the one place the sheet distinguishes two items sharing a name,
  as `(MH)` / `(OH)`; those are picked apart by id. Ids are cached for the process
  lifetime — an item's id never changes. Currently 203 of the sheet's 209 names
  resolve; the rest are reported, never guessed.
- **Loot-prio mutes** — `GET /api/loot-prio/exclusions?raid=` (any valid session, so the
  member-visible prio page and everyone's personal section reflect the mutes; `?raid=`
  narrows to one raid's), `POST`/`DELETE /api/loot-prio/exclusions` (officer-gated). A
  mute is a `(character, raid, item name)` row (`LootPrioExclusion`, unique on the
  triple) that drops one character from one item **within one raid** (a `RAID_TABS`
  key). Keyed by the sheet's item name, lowercased — the identity the sheet and page use
  throughout — and scoped by raid so an item name shared across two raids of a phase (a
  tier token) doesn't carry the mute across.
- **WoW Forever poll** (any signed-in session) — `GET /api/poll` returns the caller's own
  response (to pre-fill the form), the guild-wide tallies (`results[questionId][optionId]`
  = count), the total respondent count, and the anonymous free-text comments; `POST /api/poll`
  `{ answers, comment }` upserts the caller's response on their Discord uid (one per user).
  Tallies are computed server-side in memory so individual rows never reach the browser.
  The endpoint is question-agnostic — the answer map (`{ questionId: [optionId, …] }`) is
  stored as jsonb and `forever.html` owns the question set; see it above.
  `GET /api/poll/detail` (**officer only**) returns the raw per-voter rows
  (`voters[] = { name, mainName, mainId, answers, comment, updatedAt }`, ordered by the
  shown name) for the officer drill-down — each voter's Discord uid resolved to their
  linked WoW main (`mainName`/`mainId`), with `name` (Discord) kept as a fallback. This is
  the only route that lets individual answers leave the server.
- **Applications** — `POST /api/applications` is **anonymous**, the one write on the API
  that takes no session (an applicant isn't in the Discord yet). Body:
  `{ discord, choices: { questionId: [value, …] }, text: { questionId: "…" }, website }`.
  `discord` is required (≤ 64 chars). Answers are bounded like the poll's (≤ 40 keys, ids
  ≤ 64 chars, ≤ 4000 chars per text answer), blank text answers are dropped, and every
  submission is a new `GuildApplication` row, since there's no identity to upsert on.
  `website` is a **honeypot**: if it's filled in, the reply is `200 {ok:true}` and nothing is
  stored. Standing in for auth is a **rate limit** of 3 submissions per IP per hour (the
  `Fly-Client-IP` header behind Fly, else the socket address) → `429`. After saving, the API
  pings the officers' Discord channel through `Recruitment:DiscordWebhookUrl`. That's a
  short embed (handle, class, role, commitment, sweaty, raid nights, timezone, and a link to
  `applications.html`), sent with `allowed_mentions.parse = []` so applicant text can't ping
  anyone. It's fire-and-forget: a webhook failure is logged and never fails the submission,
  and with no URL configured it's skipped. `GET /api/applications` (**officer only**)
  returns `{ total, applications[] = { id, discord, choices, text, submittedAt } }`, newest
  first. `DELETE /api/applications/{id}` (**officer only**) removes one.
- **Launch poll** (any signed-in session) — `GET /api/launch-poll` returns
  `{ total, mine, answers }`: how many members have answered, the caller's own
  `{ choices, text, updatedAt }` (or `null`) to pre-fill the form, and `answers[]` — one
  entry per response holding **only** the public questions (`class`, `spec`, `offspec`, `group`),
  with no id, name or timestamp, sorted by the answers themselves so the order gives nothing
  away about who saved last. `POST /api/launch-poll` with `{ choices: { questionId: [value, …] }, text:
  { questionId: "…" } }` upserts the caller's `LaunchPollResponse` on the unique `Uid`;
  bounds as the applications' (≤ 40 keys, ids ≤ 64 chars, ≤ 2000 chars per text answer),
  blank text dropped. Question-agnostic: `launch-questions.js` owns the set.
  `GET /api/launch-poll/responses` (**officer only**) returns `{ total, responses[] = { id,
  name, mainName, mainId, choices, text, updatedAt } }`, most recently updated first, with
  each member's linked TBC main resolved as `/api/poll/detail` does.
  `DELETE /api/launch-poll/responses/{id}` (**officer only**) removes one.
- **Photobook** (any session; `tag-stats`, `rejections`, `retag` and `approve` are **officer
  only**) — `GET /api/photos`
  returns `{ tags[] = { id, label }, kinds[] = { id, label }, places[] = { id, label, kind,
  bosses[] = { id, label } }, pending, rejected, photos[] }`: the tag vocabulary (`PhotoTags`),
  the place list (`PhotoPlaces`), the review-queue and rejection counts, and the approved photos newest first, or the queue itself with
  `?status=pending`. For a member the queue and its count are only their own held photos, and
  `rejected` is null. A held photo is invisible to anyone but officers and its uploader — its
  images, `PUT` and `DELETE` are a 404 to them — and `PUT` and `DELETE` on someone else's
  published photo are a **403** unless the caller is an officer. Each photo is `{ id, uploaderUid, uploaderName, caption, tags, place, boss,
  aiTagged, aiTags, aiPlace, aiPlaceEvidence, aiBoss, tagsConfirmed, altText, status, moderation: { checked,
  flagged, reason, top[] = { category, score } }, width, height, createdAt }` — the `ai*` fields
  are what the model suggested at upload, never edited, and `tagsConfirmed` whether a person has
  reviewed them since. `GET /api/photos/{id}/thumb` and `/full` return the JPEG bytes.
  `POST /api/photos` with `{ image, thumb, caption, width, height }` — base64 JPEGs (≤ 5 MB and
  ≤ 512 KB, checked by magic bytes), caption ≤ 300 chars — sends the image and caption to
  OpenAI moderation (`Photobook:ModerationModel`). Flagged → **422**, the image is not stored,
  and a `PhotoRejection` records who tried and why — unless every flagged category is in
  `Photobook:HoldInsteadOfRefuse` (just `violence`, which fantasy-combat screenshots trip), when
  it's stored as `pending` with `moderation.flagged` true for an officer to decide. Gore
  (`violence/graphic`), sexual, self-harm and the rest, or violence plus anything else, are
  still refused. Caption edits aren't affected: a flagged caption is always a 422;
  any category at or above `Photobook:ReviewThreshold` (0.2) — or its own number in
  `Photobook:CategoryReviewThresholds`, where `violence` is 0.7 because WoW screenshots are full
  of skulls and weapons (`violence/graphic` stays at 0.2) — or no verdict at all (no API key,
  OpenAI unreachable) → stored as `pending`; otherwise `approved`. A stored photo is then tagged
  by `Photobook:TaggingModel` (`gpt-5-nano`, at `Photobook:TaggingImageDetail` — `high` by
  default, since a low-detail image is too small to read the minimap — and
  `Photobook:TaggingReasoningEffort`, `low` by default, with a JSON schema whose enums are the tag
  vocabulary, the place ids plus `none`, the clues (`caption` only offered when there is one) and
  the boss ids plus `none`). Each tag goes to the model with a one-line meaning (`PhotoTags`). A
  place the model gives without a valid clue is dropped as a guess, unless a boss pick implies it;
  the model's raw reply is logged before that cleanup. A failure there just leaves it untagged
  and out of the accuracy numbers. `PUT /api/photos/{id}` with
  `{ caption?, tags?, place?, boss?, confirm? }` corrects any of them (null leaves a field alone;
  `""` clears place or boss); a changed caption is re-moderated on its own (a flagged
  one is a 422 and a `PhotoRejection` too), tags are cut to known ids, at most 6, and place and
  boss to known ids — a boss sets its own place, and a new place drops a boss that isn't fought
  there. Touching tags, place or boss, or sending `confirm: true` alone, marks the AI's picks
  reviewed. `GET /api/photos/tag-stats` returns `{ aiTagged, reviewed, awaitingReview, tags[] =
  { id, label, kept, removed, added }, place, boss }`, counted over reviewed AI-tagged photos only,
  where `place` and `boss` are `{ judged, right, changed, cleared, filledIn }`, plus
  `placeByEvidence[] = { evidence, judged, right }` — the AI's place picks split by
  `aiPlaceEvidence` (`screen-text`, `npc-name`, `landmark`, `caption`, or `unknown`).
  `GET /api/photos/rejections` returns `{ total, rejections[] = { id, uploaderUid, uploaderName,
  kind: "upload"|"caption", photoId, caption, categories[], scores[] = { category, score },
  createdAt } }`, newest first; `DELETE /api/photos/rejections/{id}` dismisses one. Rejections
  never hold an image, and outlive the photo a caption edit was refused on.
  `POST /api/photos/{id}/retag` runs the tagging model again on a stored photo with the current
  prompt and settings (moderation isn't re-run): it refreshes the `ai*` fields and alt text, and on
  a photo nobody has reviewed also replaces its tags, place and boss; a reviewed photo keeps the
  person's, so its refreshed suggestion re-scores the new prompt in `/tag-stats`. If the model
  can't be reached it's a **502** and nothing changes.
  `POST /api/photos/{id}/approve` publishes a held
  photo; `DELETE /api/photos/{id}` removes it with its bytes. The images live in Postgres
  (`PhotoImages`, `bytea`, kept apart from `Photos` so listing never reads them). Now that every
  member can upload, object storage such as Cloudflare R2 is the move if the database grows
  uncomfortably.
- **Forever roster and teams** — the roster is Blizzard's, fetched live; what the guild adds
  (who a character belongs to, its team and role) is the `ForeverCharacters` table, keyed on
  Blizzard's `name-surname` slug and kept apart from the TBC `Characters` so a Forever
  character never reaches a TBC report. A row exists only once a character is claimed, linked
  or assigned. Any signed-in session: `GET /api/forever/roster` returns `{ persistence,
  members: [{ name, surname, slug, rank, level, class, raceId, owner, mine }] }`, highest rank
  first, cached for `CacheTtlSeconds` (`?refresh=1` skips the cache for an **officer** and is
  ignored for anyone else). `owner` is the claimant's name, the same one the rest of the site
  shows (server nickname, then display name). It reads without the database, just with no
  owners, and `persistence: false` says so. `GET /api/forever/character/{slug}/equipment`
  returns a character's live gear in the character sheet's `PlayerGear` shape. A **404** there
  can mean no such character, one under level 10 or not yet logged out, or a player who has
  switched off Battle.net's *Community Sites and Apps* privacy setting — Blizzard doesn't say
  which. `POST /api/forever/characters/{slug}/claim` claims a roster character as the
  caller's; **409** if someone else holds it. `DELETE` on the same path lets go: the owner's
  own, or anyone's for an officer, keeping its team and role. **Officers**: `GET
  /api/forever/teams` returns every roster character with its owner, team and role, plus
  stored ones that have left the roster but are still claimed or on a team (`onRoster:
  false`), and `people`: every `Member` and launch poll respondent, by Discord id, with their
  poll's class, spec, off spec, group and character name. `PUT /api/forever/characters/{slug}`
  `{ team, role, ownerUid }` replaces all three (null clears); team is `iron`, `iron-bench`,
  `storm` or `storm-bench`, role `tank`, `healer` or `dps`. Teams and roles reach no member
  route. See *Blizzard credentials* for the namespaces.
- **Forever loot** — `ForeverLootAwards` and `ForeverLootRolls`, the Forever twins of
  `LootAwards`/`LootRolls`, apart from them for the same reason `ForeverCharacters` is. A
  winner or bidder is stored by the **name** the export or officer gave, and by a roster
  **slug** when that name pins one character down: the whole name as `name-surname` (hyphen
  or space), else its first word — so Gargul's `Name-Realm` works — as a first name only one
  roster character has. A first name two characters share matches neither, on purpose. The
  slug is not a foreign key (a `ForeverCharacters` row exists only once claimed or assigned).
  Unmatched names stay by name and are retried on every import. Any signed-in session: `GET
  /api/forever/loot` returns every award newest first, `{ id, itemName, itemId, note,
  disenchanted, winner, winnerSlug, winnerClass, offSpec, awardedBy, awardedAt, rolls: [{
  player, playerSlug, cls, amount, classification, priority }] }`, names and classes taken
  from the live roster when resolved. **Officers**: `POST /api/forever/loot/import` takes a
  Gargul export (`{ items: [...] }`, the TBC import's DTOs), deduped on Gargul's checksum, and
  returns `{ imported, skipped, disenchants, rollsRecorded, relinked, unmatched, rosterError
  }` — a Blizzard failure doesn't fail the import, it just matches nobody that time. `POST
  /api/forever/loot` `{ itemName, itemId, winnerSlug | winnerName, disenchanted, note,
  awardedAt }` adds one by hand (a `winnerSlug` must be on the roster). `DELETE
  /api/forever/loot/{id}` removes one with its bids.
- **Health** — `/healthz` (liveness), `/readyz` (DB reachability + error detail).

Non-secret config (Discord client id, guild id, role ids, WCL guild identity)
lives in `server/WoobackVash.Api/appsettings.json`.

## How the gate works

1. Landing page sends the user to `<API_BASE>/auth/login`.
2. The backend redirects to Discord (`identify guilds.members.read` scope — no bot
   needed), then Discord calls back to `<API_BASE>/auth/callback`.
3. The backend reads the user's roles via `/users/@me/guilds/{guild}/member`:
   - holds an `OFFICER_ROLE_IDS` role → officer session (`officer: true`);
   - holds `HOME_ROLE_ID` (or is an officer) → home session (`officer: false`);
   - neither → redirected back to the landing page with a "no access" message.
   On success it upserts the member, mints a signed session, and redirects to
   the landing page, `/#session=…`.
4. Pages store the session and send it as `Authorization: Bearer <token>`. The
   backend rejects officer routes with no session (`401`) or a non-officer session
   (`403`). Client-side checks only decide what to *show*; the real enforcement is
   the backend refusing data without a valid signature.
5. On each page load a session past its halfway point is swapped for a fresh one
   via `POST /auth/refresh`, so steps 1–3 only repeat after 30 days of renewals
   (or a week away from the site).

Because tokens are signed with `Session__Secret`, changing that value logs
everybody out at once — keep it stable across deploys.

## Setup

### 1. Discord application
- https://discord.com/developers/applications → your app.
- **OAuth2 → Redirects** → add exactly:
  `https://wooback-vash-api.fly.dev/auth/callback`
- **OAuth2** → copy the **Client Secret** (set as a backend secret below).
- The **Application ID**, `GUILD_ID`, `OFFICER_ROLE_IDS`, and `HOME_ROLE_ID` are
  already in `appsettings.json`.

### 2. Deploy the backend to Fly.io
From `server/`:
```
fly launch --no-deploy            # first time; creates the app from fly.toml
fly postgres create               # a Postgres cluster
fly postgres attach <pg-app> -a wooback-vash-api    # sets DATABASE_URL
fly deploy
```
The app applies EF Core migrations on startup, so the schema is created on first
boot against a reachable database.

### 3. Backend secrets
.NET binds nested config with **double underscores** — use these exact names
(not the flat `DISCORD_CLIENT_SECRET` style):
```
fly secrets set -a wooback-vash-api `
  "Discord__ClientSecret=<discord client secret>" `
  "Discord__BotToken=<discord bot token>" `
  "Session__Secret=<any long random string>" `
  "RaidHelper__Token=<raid-helper API token>" `
  "WarcraftLogs__ClientId=<wcl v2 client id>" `
  "WarcraftLogs__ClientSecret=<wcl v2 client secret>" `
  "Blizzard__ClientId=<battle.net client id>" `
  "Blizzard__ClientSecret=<battle.net client secret>" `
  "Recruitment__DiscordWebhookUrl=<officer channel webhook URL>" `
  "Photobook__OpenAiApiKey=<openai API key>"
```
`Photobook__OpenAiApiKey` powers the photobook's moderation (free) and tagging (a nano model,
fractions of a cent a photo). Leave it unset and uploads still work, but every one is held for
an officer, untagged. Locally it's the `Photobook:OpenAiApiKey` user-secret.
`Recruitment__DiscordWebhookUrl` is the officer-channel webhook pinged for each new
application (channel settings → **Integrations → Webhooks → New Webhook → Copy URL**).
It's a secret, since anyone holding it can post to that channel. Leave it unset and
applications are still stored; only the ping is skipped. Locally it's the
`Recruitment:DiscordWebhookUrl` user-secret; a throwaway test channel is the way to try it.
`Discord__BotToken` powers **Import from Discord** on the roster page. Create a bot
under the same Discord application (**Bot → Reset Token**), enable the **Server
Members Intent** (Bot → Privileged Gateway Intents), and add the bot to the guild.
It's only used to list members server-side; OAuth login itself needs no bot.
`DATABASE_URL` is set by `fly postgres attach`. Setting secrets restarts the app.
Verify with `curl https://wooback-vash-api.fly.dev/readyz` → `{"db":"ok"}`.

### 4. Warcraft Logs credentials
Create a v2 API client at https://www.warcraftlogs.com/api/clients/ (any name; the
redirect URL is unused for the Client Credentials flow) and set its id/secret as
the `WarcraftLogs__*` secrets above. The guild identity — wooback on the **Fresh**
(Classic Anniversary) realm **Dreamscythe (US)**, so the route targets
`fresh.warcraftlogs.com` — is in `appsettings.json` (`WarcraftLogs` section); a
Fresh guild is not visible on the retail `www` API. The OAuth token endpoint stays
on `www.warcraftlogs.com` (shared across game versions).

### 5. Blizzard credentials
**Sync guild from Blizzard** on the roster page pulls the wooback guild roster from
the Blizzard Game Data API and stamps each character with the guild it's in, so
officers can see who has left and ignore them. The same sync also stages every roster
character we hold no record of into a scratch table; the **On the Blizzard roster, not
imported** card lets an officer tick which of those to import, creating each as an
unclaimed character (guild rank stamped) and pulling its gear the way Refresh gear does.
The same credentials power the
character sheet's **Refresh gear** button, which reads a character's live equipment
from the Blizzard character-profile API (falling back to Warcraft Logs when that
profile route comes up empty on the Anniversary realm). Create a client at
https://develop.battle.net/access/clients (the redirect URL is unused for the Client
Credentials flow) and set its id/secret as the `Blizzard__*` secrets above. The guild
identity lives in `appsettings.json` (`Blizzard` section): wooback on **Dreamscythe
(US)** via the `profile-classicann-us` namespace. Dreamscythe is a Classic
**Anniversary** realm and only that namespace can see it — retail (`profile-us`) and
Classic Era (`profile-classic1x-us`) both 404 on the guild, and the realm is missing
from their realm indexes entirely. Officer-gated. The sync itself never creates,
deletes, or ignores a character — it only updates guild fields and refills the import
scratch table; characters are created solely by the explicit **Import selected** step.

**WoW Forever** has its own namespaces, under `Blizzard:Forever`, and shares the
credentials, host and locale above. Blizzard hasn't documented them; the community found
them by probing. They are `profile-forever-us` for characters and guilds, and
`static-forever-us` for game data. `dynamic-forever-us` exists too, but nothing reads it
yet. Forever is **realmless**: the realm index is a 404 and always will be. A guild is
`/data/wow/guild/{slug}`, and a character is `/profile/wow/character/{name}-{surname}`,
lowercase. A character appears from level 10, once it has logged out. The guild is
`wooback`, Alliance. These feed the `/api/forever/*` routes behind the Forever roster and teams pages. The TBC sync,
import and **Refresh gear** still speak only `classicann`.

### 6. Loot sheets
- One document per phase: **P3** (Black Temple, Hyjal) and **P2** (SSC, Tempest
  Keep). Both are listed in `SHEET_DOCS` in `sheet.html` and in `LootSheet:Docs`
  in the backend's `appsettings.json` — **keep the two lists in step**.
- No "Publish to web" needed. `sheet.html` builds each embed from the document id
  with `/preview`, which is the sheet's own share link minus `/edit?usp=sharing`.
  Swap an id to point a phase at a different sheet.
- Each sheet's **General access must be "Anyone with the link → Viewer"** so
  members see it without a Google login. Anyone with the link can read its
  contents, so don't put anything guild-private on a tab of either sheet.

### 7. CORS / origins
The backend's allowed browser origins (`wooback.info`, `www.wooback.info`,
`cowdunstan.github.io`) are in `appsettings.json` (`AllowedOrigins`). The board's
API calls only work from those origins, not a bare `localhost` preview.

### 8. Weekly Iron & Storm raid signups
Every Saturday at 11:07 UTC, `.github/workflows/weekly-raid-events.yml` runs
`scripts/create-weekly-events.mjs`. The script posts the **following weekend's**
Raid-Helper events for the two Forever raid teams by calling Raid-Helper's
`POST /v4/servers/{server}/channels/{channel}/event` directly. The backend has no
part in it.

| Team | Raids (US Eastern) |
|---|---|
| Iron | Saturday and Sunday, 8:30 am |
| Storm | Saturday and Sunday, 9:00 am |

These times are set as defaults in the workflow file. They are read in
`America/New_York`, so they stay at the same clock time through daylight saving. A run
posts the week that starts seven days after it. From the Saturday cron, that is the
next Saturday and Sunday, both put up a full week ahead. It does not post the weekend
the run falls on. Before creating anything, it reads the server's posted events and
skips any raid that already has an event in that channel at the same start time, so
**Run workflow** is safe to repeat.

Configure it under *Settings → Secrets and variables → Actions*:

| Name | Kind | |
|---|---|---|
| `RAIDHELPER_API_KEY` | secret | The `/apikey` server token. It is the same token as the backend's `RaidHelper__Token`. |
| `RH_LEADER_ID` | variable | The Discord user id shown as leader. Required. |
| `RH_IRON_CHANNEL_ID` / `RH_STORM_CHANNEL_ID` | variable | The channel each team's events post in. Required. |
| `RH_TEMPLATE_ID` | variable | The Raid-Helper template. Optional; `RH_IRON_TEMPLATE_ID` / `RH_STORM_TEMPLATE_ID` override it per team. |
| `RH_IRON_RAIDS` / `RH_STORM_RAIDS` | variable | Optional. Overrides the team's times above, e.g. `Sat 08:30, Sun 08:30`. |
| `RH_TIMEZONE` | variable | Optional. Overrides `America/New_York`. |
| `RH_IRON_TITLE`, `RH_IRON_DESCRIPTION`, `RH_IRON_LEADER_ID` (and `STORM_`) | variable | Optional per-team overrides. The default title is the team and the day: `Iron Saturday`, `Iron Sunday`, `Storm Saturday`, `Storm Sunday`. A title override replaces it on both days. |
| `RH_SERVER_ID` | variable | The Discord server. Defaults to wooback's. |

The ids (`RH_LEADER_ID`, the channel ids, the template ids, `RH_SERVER_ID`) can be
saved either as variables or as secrets. If both exist, the variable is used. They
aren't sensitive, but people often save them under Secrets, and a run that can't
see a required one fails with `Missing required env`. The times, timezone, titles and
descriptions are read only from variables.

A config mistake, such as a malformed time or a missing channel, fails the run before
anything is posted. After setting the variables, run the workflow once by hand and
check the times in Discord before relying on the schedule.

## Local development
The backend needs a local Postgres and secrets via user-secrets. See
`server/WoobackVash.Api` — `dotnet run` with a `ConnectionStrings:Default` and
`dotnet user-secrets set "Discord:ClientSecret" …`. Docker builds behind a
TLS-inspecting proxy/AV need the extra root CA in `server/ca-certs/`
(see `server/ca-certs/README.md`).
