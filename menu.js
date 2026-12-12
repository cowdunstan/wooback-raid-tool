/* ───────────────────────── Shared nav + session ─────────────────────────
   Loaded by every gated page under /legacy/ (as `../menu.js`) and by the public
   landing page at the site root, which only wants API_BASE and validSession().
   Provides the session helpers used to authorize Raid-Helper calls and to drive
   the shared hamburger menu.

   Every link it emits — NAV_LINKS, itemHref() — is a bare filename, so it
   resolves against whatever directory the calling page sits in. That is what
   lets the whole app move under /legacy/ without touching a single href. The
   two exceptions are the drawer links that cross between the TBC tools and the
   WoW Forever pages at the root, which spell out their `../` / `legacy/`.

   The session token is `base64url(payloadJSON).base64url(HMAC)`. Only the
   Worker verifies the signature (on every API call); here we just decode the
   payload to read `name`, `officer`, and `exp` for UX decisions. */

function sessionToken(){
  try{ return localStorage.getItem('vashj_session') || ''; }catch(e){ return ''; }
}
function sessionPayload(){
  const t = sessionToken();
  if(!t) return null;
  try{
    let p = t.split('.')[0].replace(/-/g,'+').replace(/_/g,'/');
    while(p.length % 4) p += '=';
    return JSON.parse(atob(p));
  }catch(e){ return null; }
}
function validSession(tok){
  if(tok === undefined) tok = sessionToken();
  if(!tok) return false;
  try{
    let p = tok.split('.')[0].replace(/-/g,'+').replace(/_/g,'/');
    while(p.length % 4) p += '=';
    const payload = JSON.parse(atob(p));
    return payload.exp && payload.exp > Math.floor(Date.now()/1000);
  }catch(e){ return false; }
}
function sessionName(){
  const p = sessionPayload();
  return p && p.name ? p.name : '';
}
function isOfficer(){
  const p = sessionPayload();
  return !!(p && p.officer);
}
/* The tools live under /legacy/, the landing page at the site root, so signing out
   climbs one level. A browser clamps `../` at the origin root, so this still lands
   on the landing page if it is ever called from a page sitting at the root. */
function logout(){
  try{ localStorage.removeItem('vashj_session'); }catch(e){}
  location.replace('../index.html');
}

/* Sliding renewal. A token expires on a fixed window, so without this an active
   raider gets bounced back to Discord the moment `exp` passes. Once a session is
   past the halfway point of its own window we quietly trade it for a fresh one
   on page load. The API caps how long a session can be renewed for; a failure
   here is silent — the existing token still works until it expires. */
function refreshSessionIfStale(){
  const p = sessionPayload();
  if(!p || !p.exp) return;
  const now = Math.floor(Date.now() / 1000);
  if(p.exp <= now) return;
  // Halfway between issue and expiry. Tokens minted before `iat` existed have no
  // issue time, so fall back to "renew inside the last day".
  const halfway = p.iat ? p.iat + (p.exp - p.iat) / 2 : p.exp - 86400;
  if(now < halfway) return;

  fetch(API_BASE + '/auth/refresh', {
    method: 'POST',
    headers: { 'Authorization': 'Bearer ' + sessionToken() }
  }).then(function(res){
    return res.ok ? res.json() : null;
  }).then(function(data){
    if(data && data.session){
      try{ localStorage.setItem('vashj_session', data.session); }catch(e){}
    }
  }).catch(function(){});
}

/* ───────────────────────── Shared API base ─────────────────────────
   Every page talks to the same .NET backend (server/WoobackVash.Api): Discord
   OAuth, board save/load, loot, attendance, and the Warcraft-Logs / Raid-Helper
   proxies all live behind this host. Localhost points at the dev server on 8080;
   everything else at the deployed Fly app. Defined here so no page redefines it. */
const API_BASE = (location.hostname === 'localhost' || location.hostname === '127.0.0.1')
  ? 'http://localhost:8080'
  : 'https://wooback-vash-api.fly.dev';

/* ───────────────────────── Shared item links ─────────────────────────
   Every item name on the site points at item.html — who has it equipped, how often
   it has dropped, and every roll on it. Wowhead still supplies the hover tooltip:
   the widget keys off `data-wowhead`, not the href, so an internal link tooltips
   exactly like an external one.

   WOWHEAD_DOMAIN is the Wowhead database a page's tooltips come from, and the site
   runs two games, so it depends on where the page lives. The TBC tools, under
   legacy/, use 'tbc': the Anniversary realms' expansion ('classic', 'tbc', 'wotlk'),
   flipped with LEVEL_CAP in groups.js when they progress. The WoW Forever pages, at
   the root, use 'forever', Wowhead's own Forever database. Neither knows the other's
   items: 'classic' has only what Forever reused (Feralheart, say), not its new items,
   and Cuffs of Devastation exists only in 'tbc'. It has to ride along in
   `data-wowhead` too: without it the widget reads the link as retail — retail
   tooltip data, and a retail href once it rewrites the link. */
const WOWHEAD_DOMAIN = /\/legacy\//.test(location.pathname) ? 'tbc' : 'forever';
var whTooltips = { colorLinks:true, iconizeLinks:true, renameLinks:true };

function whEsc(s){ return String(s == null ? '' : s).replace(/[&<>"]/g, function(c){
  return {'&':'&amp;','<':'&lt;','>':'&gt;','"':'&quot;'}[c]; }); }

/* An item's page on this site. Awards typed by hand carry no id, so those fall
   back to the name — the API resolves either. */
function itemHref(id, name){
  return id ? 'item.html?id=' + encodeURIComponent(id)
            : 'item.html?name=' + encodeURIComponent(name || '');
}

/* An item link. `html` is already-escaped markup when given (the loot history
   passes its search highlight through), otherwise `name` is escaped here. `extra`
   is the gear list's `&ench=…&gems=…` suffix, which rides along on the tooltip. */
function itemLink(id, name, extra, html){
  const inner = html != null ? html : whEsc(name || (id ? 'Item ' + id : ''));
  const tip = id ? ' data-wowhead="' + whEsc(wowheadTip(id, extra)) + '"' : '';
  if(!id && !name) return inner;
  return '<a href="' + whEsc(itemHref(id, name)) + '"' + tip + ' class="item-link">' + inner + '</a>';
}

/* Paperdoll slot order and labels, as the gear snapshots key them. The character
   sheet reads the whole list (it lays gear out in paperdoll order); the item page
   only needs one label. */
const SLOT_ORDER = [
  ['head','Head'], ['neck','Neck'], ['shoulder','Shoulder'], ['back','Back'],
  ['chest','Chest'], ['shirt','Shirt'], ['tabard','Tabard'], ['wrist','Wrist'],
  ['hands','Hands'], ['waist','Waist'], ['legs','Legs'], ['feet','Feet'],
  ['finger1','Ring 1'], ['finger2','Ring 2'], ['trinket1','Trinket 1'], ['trinket2','Trinket 2'],
  ['mainhand','Main hand'], ['offhand','Off hand'], ['ranged','Ranged']
];
function slotLabel(key){
  for(let i = 0; i < SLOT_ORDER.length; i++) if(SLOT_ORDER[i][0] === key) return SLOT_ORDER[i][1];
  return key || '';
}

/* The item on Wowhead itself — only the item page links out. */
function wowheadHref(id){ return 'https://www.wowhead.com/' + WOWHEAD_DOMAIN + '/item=' + id; }

/* The `data-wowhead` payload the widget reads. `extra` is the gear list's
   `&ench=…&gems=…` suffix. */
function wowheadTip(id, extra){
  return 'domain=' + WOWHEAD_DOMAIN + '&item=' + id + (extra || '');
}

/* Wowhead's widget rewrites the links it finds when it loads. Re-running it after
   a re-render is what attaches tooltips to the new links. */
function loadWowhead(){
  if(window.$WowheadPower && window.$WowheadPower.refreshLinks){
    window.$WowheadPower.refreshLinks();
    return;
  }
  if(document.getElementById('wh-power')) return;
  const s = document.createElement('script');
  s.id = 'wh-power';
  s.src = 'https://wow.zamimg.com/js/tooltips.js';
  document.body.appendChild(s);
}

/* ───────────────────────── Shared Raid-Helper + class helpers ─────────────────────────
   Everything two pages now need to turn a Raid-Helper signup list into draggable
   raiders: the class/spec tables, the role classifiers, the event fetchers, and
   the chip markup. board.html (app.js) imports a roster onto the Vash board;
   groups.html (groups.js) splits two signups into two 25-man groups.

   It all hangs off one `RH` object rather than bare globals on purpose: app.js
   declares `const CLASS_COLORS` at its own top level, and board.html loads this
   file first, so a global of the same name here would be a duplicate-const
   SyntaxError that kills the board outright. */
const RH = (function(){

  // Raid-Helper rejects cross-origin browser requests, so every call routes
  // through our own backend (server/WoobackVash.Api), which forwards the path
  // unchanged to https://raid-helper.xyz/api, adds the token, and returns the
  // CORS header the browser needs. The server id is fixed — nothing to enter.
  const SERVER_ID = '1462481995119722649';
  // List events whose start time is no older than this many days (upcoming
  // events are always included). Raise it to reach further back.
  const WINDOW_DAYS = 7;

  const CLASS_COLORS = {
    warrior:'#C79C6E', paladin:'#F58CBA', hunter:'#ABD473', rogue:'#FFF569',
    priest:'#FFFFFF', shaman:'#0070DE', mage:'#69CCF0', warlock:'#9482C9', druid:'#FF7D0A'
  };
  const ROLE_FALLBACK = { tank:'#8f9ba8' };

  // Tentative/Bench rows carry a spec tag but no class header, so infer the class
  // from the spec. Ambiguous specs (holy/restoration/protection) pick the most
  // common class; that only matters when no class header is present.
  const SPEC_TO_CLASS = {
    arms:'warrior', fury:'warrior', protection:'warrior',
    assassination:'rogue', combat:'rogue', subtlety:'rogue',
    beastmastery:'hunter', marksmanship:'hunter', survival:'hunter',
    arcane:'mage', fire:'mage', frost:'mage',
    affliction:'warlock', demonology:'warlock', destruction:'warlock',
    discipline:'priest', shadow:'priest', holy:'priest',
    balance:'druid', feral:'druid', guardian:'druid', restoration:'druid',
    retribution:'paladin',
    enhancement:'shaman', elemental:'shaman'
  };

  // The specs above that more than one class can hold, so SPEC_TO_CLASS's single
  // answer is a guess. A consumer disambiguating from another source (loot-prio's
  // roster) must not fall back to that guess for these — that is precisely how a
  // prot paladin was being read as a warrior.
  const AMBIGUOUS_SPECS = new Set(['protection', 'holy', 'restoration']);

  // Phase-3 (Black Temple / Hyjal) best-in-slot guides, keyed by our own internal
  // cls:spec (feral folds its role in, since bear and cat want different gear). Two
  // hubs — Wowhead and Icy-Veins — both of which publish one deterministic per-spec
  // URL; the pair here is [wowhead-slug, icyveins-slug]. Links only: bisGuides just
  // sends a raider to the list, it never scrapes or stores one. A few naming quirks
  // are baked in: Wowhead drops "protection" from the paladin tank slug, Rogue is a
  // single spec-less guide on both, and priest/shaman/druid healers collapse to one.
  const BIS_GUIDES = {
    'warrior:arms':        ['arms-warrior-dps',          'arms-warrior-dps'],
    'warrior:fury':        ['fury-warrior-dps',          'fury-warrior-dps'],
    'warrior:protection':  ['protection-warrior-tank',   'protection-warrior-tank'],
    'paladin:holy':        ['holy-paladin-healer',       'holy-paladin-healer'],
    'paladin:protection':  ['paladin-tank',              'protection-paladin-tank'],
    'paladin:retribution': ['retribution-paladin-dps',   'retribution-paladin-dps'],
    'hunter:beastmastery': ['beast-mastery-hunter-dps',  'beast-mastery-hunter-dps'],
    'hunter:marksmanship': ['marksmanship-hunter-dps',   'marksmanship-hunter-dps'],
    'hunter:survival':     ['survival-hunter-dps',       'survival-hunter-dps'],
    'rogue':               ['rogue-dps',                 'rogue-dps'],
    'priest:shadow':       ['shadow-priest-dps',         'shadow-priest-dps'],
    'priest:holy':         ['priest-healer',             'holy-priest-healer'],
    'shaman:elemental':    ['elemental-shaman-dps',      'elemental-shaman-dps'],
    'shaman:enhancement':  ['enhancement-shaman-dps',    'enhancement-shaman-dps'],
    'shaman:restoration':  ['shaman-healer',             'restoration-shaman-healer'],
    'mage:arcane':         ['arcane-mage-dps',           'arcane-mage-dps'],
    'mage:fire':           ['fire-mage-dps',             'fire-mage-dps'],
    'mage:frost':          ['frost-mage-dps',            'frost-mage-dps'],
    'warlock:affliction':  ['affliction-warlock-dps',    'affliction-warlock-dps'],
    'warlock:demonology':  ['demonology-warlock-dps',    'demonology-warlock-dps'],
    'warlock:destruction': ['destruction-warlock-dps',   'destruction-warlock-dps'],
    'druid:balance':       ['balance-druid-dps',         'balance-druid-dps'],
    'druid:feral:dps':     ['feral-druid-dps',           'feral-druid-dps'],
    'druid:feral:tank':    ['feral-druid-tank',          'feral-druid-tank'],
    'druid:restoration':   ['druid-healer',              'restoration-druid-healer']
  };
  const BIS_WH_SUFFIX = '-bt-hyjal-phase-3-best-in-slot-gear-burning-crusade';
  const BIS_IV_SUFFIX = '-pve-gear-best-in-slot';

  // Fold a shaped character's cls/spec/role onto a BIS_GUIDES key, or null when we
  // can't name a spec guide (a class with no detected spec — Rogue aside, which has
  // one guide regardless). Guardian is TBC-feral's tank side; discipline shares the
  // holy healer guide.
  function bisKey(cls, spec, role){
    if(cls === 'rogue') return 'rogue';
    if(cls === 'druid' && spec === 'guardian') return 'druid:feral:tank';
    if(cls === 'druid' && spec === 'feral')  return role === 'tank' ? 'druid:feral:tank' : 'druid:feral:dps';
    if(cls === 'priest' && spec === 'discipline') spec = 'holy';
    if(!cls || !spec) return null;
    return cls + ':' + spec;
  }

  // { wowhead, icyveins } absolute BIS-guide URLs for a shaped character
  // ({ cls, spec, role }), or null when there's no guide to point at.
  function bisGuides(ch){
    const cls  = String(ch && ch.cls  || '').toLowerCase().replace(/[^a-z]/g, '');
    const spec = String(ch && ch.spec || '').toLowerCase().replace(/[^a-z]/g, '');
    const g = BIS_GUIDES[bisKey(cls, spec, String(ch && ch.role || '').toLowerCase())];
    if(!g) return null;
    return {
      wowhead:  'https://www.wowhead.com/tbc/guide/' + g[0] + BIS_WH_SUFFIX,
      icyveins: 'https://www.icy-veins.com/tbc-classic/' + g[1] + BIS_IV_SUFFIX
    };
  }

  // The two BIS links for a character, ready to drop beside where its spec is shown.
  // Empty string when bisGuides finds none, so a spec-less character adds nothing.
  // URLs are static (no user text), so they need no escaping.
  function bisGuidesHTML(ch){
    const g = bisGuides(ch);
    if(!g) return '';
    return '<span class="bis-links">' +
      '<a class="bis-link" href="' + g.wowhead + '" target="_blank" rel="noopener">Wowhead BIS</a>' +
      '<a class="bis-link" href="' + g.icyveins + '" target="_blank" rel="noopener">Icy-Veins BIS</a>' +
      '</span>';
  }

  // Raid-Helper signup buttons that represent a status rather than a class.
  const STATUS_MAP = {
    bench:'bench', standby:'bench',
    tentative:'tentative', late:'tentative',
    absence:'absence', absent:'absence', declined:'absence'
  };

  // Specs decide the role when the roster provides them; otherwise fall back to class.
  const HEALING_SPECS = ['holy','restoration','discipline'];
  const HEALER_CLASSES = ['priest','paladin','druid','shaman'];
  const RANGED_SPECS = ['shadow','elemental','balance','arcane','fire','frost',
                        'affliction','demonology','destruction','beastmastery',
                        'marksmanship','survival'];
  const PURE_RANGE = ['mage','warlock','hunter'];

  // The role bucket a Raid-Helper signup was made under — the raider's own choice,
  // and the one thing that settles a bear tank (feral/guardian, indistinguishable
  // from a feral cat by spec) or a spec-less shadow priest that class alone gets
  // wrong. RH names them "Tanks"/"Healers"/"Melee"/"Ranged"; a status row (Absence,
  // Bench) carries none. Maps onto the four groups-page tally buckets.
  const SIGNUP_ROLE = { tanks:'tank', healers:'healer', melee:'melee', ranged:'ranged' };

  function isTank(m){
    return m.role === 'tank' || m.spec === 'protection' || m.spec === 'guardian';
  }
  function isHealer(m){
    if(isTank(m)) return false;
    // The logged raid role is authoritative, the way isTank honours it: a shadow
    // priest or ret paladin logs as dps, and without this the class fallback below
    // would read any spec-less priest/paladin/druid/shaman as a healer.
    if(m.role === 'healer') return true;
    if(m.role === 'dps') return false;
    if(m.spec) return HEALING_SPECS.includes(m.spec);
    return HEALER_CLASSES.includes(m.cls);
  }
  function isRanged(m){
    if(isTank(m) || isHealer(m)) return false;
    if(m.spec) return RANGED_SPECS.includes(m.spec);
    return PURE_RANGE.includes(m.cls);
  }

  // The session, as the Authorization header the gated proxy wants.
  function headers(){
    const t = sessionToken();
    return t ? { 'Authorization': 'Bearer ' + t } : {};
  }

  // Human-readable date for an event, for the picker labels.
  function fmtEventDate(ev){
    const t = Number(ev.startTime || ev.startTimestamp || 0);
    if(t){
      const d = new Date(t * 1000);
      if(!isNaN(d.getTime())){
        return d.toLocaleDateString(undefined, { month:'short', day:'numeric' }) +
               ' ' + d.toLocaleTimeString(undefined, { hour:'2-digit', minute:'2-digit' });
      }
    }
    return [ev.date, ev.time].filter(Boolean).join(' ');
  }

  // One fetch against the proxy. HTTP failures throw an Error carrying `.status`
  // so each page can phrase its own message (401 → sign out, 403 → no token set,
  // 404 → gone); a network failure throws with `.status` unset.
  async function get(path){
    let res;
    try {
      res = await fetch(API_BASE + path, { headers: headers() });
    } catch(err){
      const e = new Error('Could not reach the proxy — is the backend up and is this origin allowed?');
      e.cause = err;
      throw e;
    }
    if(!res.ok){
      const e = new Error('Raid-Helper returned HTTP ' + res.status + '.');
      e.status = res.status;
      throw e;
    }
    return res.json();
  }

  // Every event on the server, newest first, cut to the last WINDOW_DAYS
  // (upcoming events always survive the cut). `total` is the unfiltered count,
  // so a page can say "none recent, but the server has N".
  async function listEvents(){
    const data = await get('/v4/servers/' + encodeURIComponent(SERVER_ID) + '/events');
    // Verified against a live token (2026-07): the array is `postedEvents`, and
    // the response is paginated — `eventsOverall` is the server's true total, of
    // which one page (currentPage/pages) rides in `postedEvents`. The other
    // field names stay as harmless fallbacks; the debug log keeps an odd shape
    // easy to diagnose.
    console.debug('Raid-Helper server-events response:', data);
    const all = data.postedEvents || data.events || data.scheduledEvents ||
                (Array.isArray(data) ? data : []);
    const cutoff = Date.now() / 1000 - WINDOW_DAYS * 86400;
    const events = all.filter(function(ev){
      return Number(ev.startTime || ev.startTimestamp || 0) >= cutoff;
    });
    events.sort(function(a,b){ return Number(b.startTime || 0) - Number(a.startTime || 0); });
    events.total = all.length;
    return events;
  }

  // One event, signups included.
  function fetchEvent(eventId){
    return get('/v4/events/' + encodeURIComponent(eventId));
  }

  // Turn Raid-Helper signups into the internal roster shape the pages use.
  // `makeId` mints each raider's id: the board threads its own counter through
  // because that counter rides along in its saved snapshots.
  function mapSignups(signups, makeId){
    let n = 0;
    const nextId = makeId || function(){ return 'rh' + (n++); };
    const out = [];
    const seen = new Set();
    (signups || []).forEach(function(s){
      const name = String(s.name || '').replace(/[`:]/g,'').replace(/^\[|\]$/g,'').trim();
      if(!name) return;

      const classKey = String(s.className || '').toLowerCase().trim();
      const spec = String(s.specName || '').toLowerCase().replace(/[^a-z]/g,'');

      // status may live in className (Bench/Late/Tentative/Absence) or a status field
      const status = STATUS_MAP[classKey]
                  || STATUS_MAP[String(s.status || '').toLowerCase()]
                  || 'active';
      if(status === 'absence') return;           // absent raiders never reach a board

      // The class the header actually names, empty when the header was a status
      // word or missing. `cls` may go further and *infer* a class from the spec so
      // a tentative row still gets a colour; `classNamed` never guesses, so a
      // consumer with a better source (loot-prio's roster) can tell a real class
      // from an inference — and not read an ambiguous "protection" tentative, which
      // SPEC_TO_CLASS resolves to warrior, as a warrior when it's a paladin.
      const classNamed = CLASS_COLORS[classKey] ? classKey : '';
      const cls  = classNamed
                 || (CLASS_COLORS[SPEC_TO_CLASS[spec]] ? SPEC_TO_CLASS[spec] : '');
      const role = cls || classKey || SPEC_TO_CLASS[spec] || '';
      // The role the raider signed up under, kept apart from the class-derived
      // `role` above so it stays authoritative — the groups tally trusts it over
      // any spec/class guess.
      const pickedRole = SIGNUP_ROLE[String(s.roleName || '').toLowerCase().trim()] || '';

      const key = name.toLowerCase();
      if(seen.has(key)) return;                  // de-dupe by name, first signup wins
      seen.add(key);

      // The Discord user id of whoever signed up. Worth carrying: it identifies
      // the raider outright, where a character name only matches if the roster
      // already knows that character. `id` on a signup is the signup's own id,
      // not a user id, so it is never a fallback here.
      const userId = String(s.userId || s.userid || '').trim();

      out.push({ id:nextId(), userId, name, cls, classNamed, role, pickedRole, spec, num:null, status });
    });
    return out;
  }

  // A draggable raider. `tag` is an optional extra pill (the groups page marks
  // MAIN / ALT / UNLINKED); `status` renders the tentative/bench pill.
  function chipHTML(member){
    const color = CLASS_COLORS[member.cls] || ROLE_FALLBACK[member.role] || '#e8b84d';
    const num = member.num != null ? `<span class="num">${member.num}</span>` : '';
    const roleTag = member.cls ? member.cls.slice(0,3).toUpperCase()
                  : (member.role ? member.role.slice(0,3).toUpperCase() : '');
    const tag = member.tag
      ? `<span class="stag ${String(member.tag).toLowerCase().replace(/[^a-z]+/g,'-')}">${whEsc(member.tag)}</span>` : '';
    const status = (member.status && member.status !== 'active')
      ? `<span class="stag ${member.status}">${member.status === 'tentative' ? 'TENT' : 'BENCH'}</span>` : '';
    return `<span class="chip" draggable="true" data-id="${member.id}" style="--class-color:${color}">
              ${num}${whEsc(member.name)}${roleTag?`<span class="cls">${roleTag}</span>`:''}${tag}${status}
            </span>`;
  }

  // Drag-out on every chip inside `el`, and drop-onto-`el` handled by `onDrop`.
  function wirePoolDrag(el, onDrop){
    el.querySelectorAll('.chip').forEach(function(c){
      c.addEventListener('dragstart', function(e){
        e.dataTransfer.setData('text/plain', c.dataset.id);
        e.dataTransfer.effectAllowed = 'move';
      });
    });
    el.ondragover = function(e){ e.preventDefault(); el.style.background='rgba(232,184,77,.08)'; };
    el.ondragleave = function(){ el.style.background=''; };
    el.ondrop = function(e){
      e.preventDefault();
      el.style.background='';
      const id = e.dataTransfer.getData('text/plain');
      if(id) onDrop(id);
    };
  }

  return {
    SERVER_ID, WINDOW_DAYS, CLASS_COLORS, ROLE_FALLBACK, SPEC_TO_CLASS, AMBIGUOUS_SPECS, STATUS_MAP,
    HEALING_SPECS, HEALER_CLASSES, RANGED_SPECS, PURE_RANGE,
    bisGuides, bisGuidesHTML,
    isTank, isHealer, isRanged, headers, fmtEventDate,
    listEvents, fetchEvent, mapSignups, chipHTML, wirePoolDrag
  };
})();

/* ───────────────────────── Shared nav links ─────────────────────────
   The one source of truth for the hamburger drawer, rendered on every page by
   renderNav() below. Officer-only links carry `officer:true` and are hidden for
   home-tier members by the same [data-officer-only] pass used elsewhere. */
const NAV_LINKS = [
  { href:'home.html',        label:'Home' },
  { href:'logs.html',        label:'Warcraft Logs' },
  { href:'groups.html',      label:'2 group organisation', officer:true },
  { href:'attendance.html',  label:'Attendance',           officer:true },
  { href:'character.html',   label:'Character sheet' },
  { href:'items.html',       label:'Items' },
  { href:'loot-history.html', label:'Loot history' },
  { href:'loot.html',        label:'Loot log',             officer:true },
  { href:'loot-prio.html',   label:'Loot prio' },
  { href:'sheet.html',       label:'Loot sheets' },
  { href:'loot-stats.html',  label:'Loot stats' },
  { href:'my-priority.html', label:'My raid loot priority' },
  { href:'members.html',     label:'Roster & alts' },
  { href:'board.html',       label:'Vash assignments',     officer:true },
  { href:'forever.html',     label:'WoW Forever poll' },
  { href:'../forever-home.html', label:'Switch to WoW Forever tools →' }
];

/* The WoW Forever pages' drawer. They sit at the site root beside this file, so a
   page opts into this list with `<nav id="navDrawer" data-nav="forever">` rather
   than having the legacy/ filenames above resolved against the root. apply.html is
   the public form, so it is linked here but carries no drawer of its own. */
const FOREVER_NAV_LINKS = [
  { href:'forever-home.html',      label:'Home' },
  { href:'launch.html',            label:'Launch poll' },
  { href:'launch-responses.html',  label:'Launch poll responses', officer:true },
  { href:'forever-roster.html',    label:'Roster' },
  { href:'forever-teams.html',     label:'Iron & Storm teams',    officer:true },
  { href:'forever-split.html',     label:'Split roster',          officer:true },
  { href:'forever-loot.html',      label:'Loot' },
  { href:'apply.html',             label:'Apply to wooback' },
  { href:'applications.html',      label:'Applications',          officer:true },
  { href:'application-stats.html', label:'Application stats',     officer:true },
  { href:'photobook.html',         label:'Photobook' },
  { href:'legacy/home.html',       label:'Switch to TBC tools →' }
];

/* The Forever guild's rank names. Blizzard's roster gives only the rank's number (0 is the
   guild master); the names are set in game, so they live here and change with it. */
const FOREVER_RANKS = ['Guild master', 'Officer', 'Member', 'Initiate'];
function foreverRank(n){ return FOREVER_RANKS[n] || (n == null ? '' : 'Rank ' + n); }

function renderNav(drawer){
  const here = (location.pathname.split('/').pop() || 'index.html').toLowerCase();
  const links = drawer.dataset.nav === 'forever' ? FOREVER_NAV_LINKS : NAV_LINKS;
  drawer.innerHTML = links.map(function(l){
    const active = l.href.toLowerCase() === here ? ' class="active"' : '';
    const officer = l.officer ? ' data-officer-only' : '';
    const label = l.label.replace(/&/g, '&amp;');
    return '<a href="' + l.href + '"' + active + officer + '>' + label + '</a>';
  }).join('');
}

/* ───────────────────────── Hamburger menu ───────────────────────── */
(function(){
  function ready(fn){
    if(document.readyState !== 'loading') fn();
    else document.addEventListener('DOMContentLoaded', fn);
  }
  ready(function(){
    const toggle = document.getElementById('navToggle');
    const drawer = document.getElementById('navDrawer');

    // Build the nav from the shared list before anything reads its links.
    if(drawer) renderNav(drawer);

    // Keep a long-lived session alive without a trip back to Discord.
    refreshSessionIfStale();

    // Show who's signed in, wherever a page exposes the slot.
    const who = document.getElementById('authWho');
    if(who){
      const name = sessionName();
      who.textContent = name ? 'Signed in as ' + name : '';
    }

    // Hide officer-only nav/hub items for home-tier members.
    if(!isOfficer()){
      document.querySelectorAll('[data-officer-only]').forEach(function(el){
        el.style.display = 'none';
      });
    }

    if(!toggle || !drawer) return;

    function open(){ drawer.classList.add('open'); toggle.setAttribute('aria-expanded','true'); }
    function close(){ drawer.classList.remove('open'); toggle.setAttribute('aria-expanded','false'); }
    function isOpen(){ return drawer.classList.contains('open'); }

    toggle.addEventListener('click', function(e){
      e.stopPropagation();
      isOpen() ? close() : open();
    });
    document.addEventListener('click', function(e){
      if(isOpen() && !drawer.contains(e.target) && e.target !== toggle) close();
    });
    document.addEventListener('keydown', function(e){
      if(e.key === 'Escape' && isOpen()) close();
    });
  });
})();
