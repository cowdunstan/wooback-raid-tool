#!/usr/bin/env node
// Post next week's Raid-Helper signups for the WoW Forever raid teams, Iron and
// Storm, by calling the Raid-Helper API directly. Driven by
// .github/workflows/weekly-raid-events.yml on a Saturday cron, and runnable by
// hand (workflow_dispatch) to test.
//
// This is the TBC weekend-signup script brought back (removed in 281a7c9), made
// per-team. It talks to the same Raid-Helper server the backend proxies, with
// the same token: the server API key from the `/apikey` Discord command, which
// both reads signups and creates events.
//
// Each team lists its raid nights as weekday + local time, e.g.
//   RH_IRON_RAIDS="Sat 08:30, Sun 08:30"
// read in RH_TIMEZONE (default America/New_York, the guild's raid clock), so a
// raid stays at 8:30 on the clock across the DST change. A run posts the week
// that starts seven days after it: from the Saturday cron, next Saturday through
// the Friday after. Both teams raid Saturday and Sunday, so that's the weekend
// a week away, posted together with a full week of signup lead time. Posting
// only the next seven days instead would put tomorrow's Sunday raid up a day
// ahead, and next Sunday's on the same Saturday as its own weekend.
//
// Each raid is sent with an absolute unix `date`, which pins it to a real
// instant regardless of the Discord server's own Raid-Helper timezone and
// sidesteps the DD-MM vs MM-DD ambiguity of the string form.
//
// A rerun won't double-post: before creating, the script reads the server's
// posted events and skips any raid that already has an event in that channel at
// that exact start time.
//
// Config is entirely environment-driven so no private ids live in the repo:
//   RAIDHELPER_API_KEY   (secret, required)  /apikey server token
//   RH_SERVER_ID         guild id            (defaults to the wooback server)
//   RH_LEADER_ID         (required)          Discord user id shown as leader
//   RH_TEMPLATE_ID       (optional)          Raid-Helper template id
//   RH_TIMEZONE          (optional)          IANA zone for the times below (default America/New_York)
//   per team, T = IRON or STORM:
//   RH_T_RAIDS           "Day HH:MM, …"      the team's raid times; unset → team skipped
//   RH_T_CHANNEL_ID      (required if RAIDS) channel the team's events post in
//   RH_T_TITLE           (optional)          event title; replaces the default, team and day,
//                                            e.g. "Iron Saturday" / "Storm Sunday"
//   RH_T_DESCRIPTION     (optional)          event description (defaults to the title)
//   RH_T_LEADER_ID / RH_T_TEMPLATE_ID       (optional) per-team overrides

const API = 'https://raid-helper.dev/api';
const DAYS = ['sun', 'mon', 'tue', 'wed', 'thu', 'fri', 'sat'];
const DAY_NAMES = ['Sunday', 'Monday', 'Tuesday', 'Wednesday', 'Thursday', 'Friday', 'Saturday'];
const TEAMS = [
  { key: 'IRON', name: 'Iron' },
  { key: 'STORM', name: 'Storm' },
];

function fail(msg) {
  console.error(msg);
  process.exit(1);
}

function env(name) {
  const v = process.env[name];
  return v && v.trim() ? v.trim() : '';
}

function need(name) {
  return env(name) || fail(`Missing required env ${name}`);
}

// "Wed 20:00, Thu 20:00" → [{ dow: 3, h: 20, min: 0 }, …]
function parseRaids(name, raw) {
  return raw.split(',').map((part) => part.trim()).filter(Boolean).map((part) => {
    const m = /^([a-z]{3})[a-z]*\s+(\d{1,2}):(\d{2})$/i.exec(part);
    const dow = m ? DAYS.indexOf(m[1].toLowerCase()) : -1;
    const h = m && Number(m[2]);
    const min = m && Number(m[3]);
    if (!m || dow < 0 || h > 23 || min > 59) {
      fail(`${name}: "${part}" isn't "Day HH:MM" (e.g. "Sat 09:00", 24h)`);
    }
    return { dow, h, min };
  });
}

// The wall-clock fields of `ms` in `timeZone`.
function zonedParts(ms, timeZone) {
  const parts = new Intl.DateTimeFormat('en-GB', {
    timeZone, hourCycle: 'h23',
    year: 'numeric', month: '2-digit', day: '2-digit',
    hour: '2-digit', minute: '2-digit', second: '2-digit',
  }).formatToParts(new Date(ms));
  const get = (t) => Number(parts.find((p) => p.type === t).value);
  return { y: get('year'), mo: get('month'), d: get('day'), h: get('hour'), min: get('minute'), s: get('second') };
}

// Milliseconds `timeZone` is ahead of UTC at instant `ms`.
function zoneOffset(ms, timeZone) {
  const p = zonedParts(ms, timeZone);
  return Date.UTC(p.y, p.mo - 1, p.d, p.h, p.min, p.s) - Math.floor(ms / 1000) * 1000;
}

// Unix seconds for local wall-clock y-mo-d h:min in `timeZone`. Guess with the
// offset at the naive instant, then correct once with the offset at the guess,
// which settles it on either side of a DST change.
function zonedTimestamp(y, mo, d, h, min, timeZone) {
  const naive = Date.UTC(y, mo - 1, d, h, min);
  let ms = naive - zoneOffset(naive, timeZone);
  ms = naive - zoneOffset(ms, timeZone);
  return Math.floor(ms / 1000);
}

async function rh(path, apiKey, init = {}) {
  let res;
  try {
    res = await fetch(`${API}${path}`, {
      ...init,
      headers: { Authorization: apiKey, 'Content-Type': 'application/json; charset=utf-8' },
    });
  } catch (err) {
    fail(`${init.method || 'GET'} ${path}: request failed — ${err.message}`);
  }
  const text = await res.text();
  if (!res.ok) fail(`${init.method || 'GET'} ${path}: Raid-Helper returned HTTP ${res.status} — ${text}`);
  return text;
}

// "channelId@startTime" for each event already posted, so a rerun skips them.
// The list is paginated (see listEvents in menu.js); the first page holds the
// newest events, which is where next week's would be.
async function postedKeys(serverId, apiKey) {
  let data = {};
  try {
    data = JSON.parse(await rh(`/v4/servers/${serverId}/events`, apiKey));
  } catch {
    console.warn('Could not read posted events; posting without the duplicate check.');
  }
  const all = data.postedEvents || data.events || data.scheduledEvents || (Array.isArray(data) ? data : []);
  return new Set(all.map((ev) => `${ev.channelId}@${Number(ev.startTime || ev.startTimestamp || 0)}`));
}

const apiKey = need('RAIDHELPER_API_KEY');
const serverId = env('RH_SERVER_ID') || '1462481995119722649';
const timeZone = env('RH_TIMEZONE') || 'America/New_York';
try {
  new Intl.DateTimeFormat('en-GB', { timeZone });
} catch {
  fail(`RH_TIMEZONE "${timeZone}" isn't an IANA time zone (e.g. America/New_York)`);
}

// Build every raid first, so a config mistake fails before anything is posted.
const today = zonedParts(Date.now(), timeZone);
const raids = [];
for (const team of TEAMS) {
  const raw = env(`RH_${team.key}_RAIDS`);
  if (!raw) {
    console.log(`${team.name}: RH_${team.key}_RAIDS not set, skipping`);
    continue;
  }
  const channelId = need(`RH_${team.key}_CHANNEL_ID`);
  const leaderId = env(`RH_${team.key}_LEADER_ID`) || need('RH_LEADER_ID');
  const templateId = env(`RH_${team.key}_TEMPLATE_ID`) || env('RH_TEMPLATE_ID');
  const titleOverride = env(`RH_${team.key}_TITLE`);
  const descriptionOverride = env(`RH_${team.key}_DESCRIPTION`);

  for (const r of parseRaids(`RH_${team.key}_RAIDS`, raw)) {
    // Days 7–13 after today: from a Saturday run, next weekend, not this one.
    for (let k = 7; k <= 13; k++) {
      const day = new Date(Date.UTC(today.y, today.mo - 1, today.d + k));
      if (day.getUTCDay() !== r.dow) continue;
      const date = zonedTimestamp(day.getUTCFullYear(), day.getUTCMonth() + 1, day.getUTCDate(), r.h, r.min, timeZone);
      // Named by team and day ("Iron Saturday"), so a signup says which night it is.
      const title = titleOverride || `${team.name} ${DAY_NAMES[r.dow]}`;
      const description = descriptionOverride || title;
      const body = { leaderId, channelId, title, description, date: String(date) };
      if (templateId) body.templateId = templateId;
      raids.push({ label: `${team.name} ${DAYS[r.dow]}`, channelId, date, body });
    }
  }
}

if (!raids.length) fail('No raids configured: set RH_IRON_RAIDS and/or RH_STORM_RAIDS.');
raids.sort((a, b) => a.date - b.date);

const posted = await postedKeys(serverId, apiKey);
for (const r of raids) {
  const when = new Date(r.date * 1000).toISOString();
  if (posted.has(`${r.channelId}@${r.date}`)) {
    console.log(`${r.label}: already posted (${when}), skipping`);
    continue;
  }
  // Sequential on purpose: ordered log lines, and one clear failure point.
  // eslint-disable-next-line no-await-in-loop
  const text = await rh(`/v4/servers/${serverId}/channels/${r.channelId}/event`, apiKey, {
    method: 'POST',
    body: JSON.stringify(r.body),
  });
  console.log(`${r.label}: created (${when}) — ${text}`);
}
