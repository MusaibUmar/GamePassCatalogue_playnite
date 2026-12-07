
const D = require(process.argv[2]); // the data object from a built gamepass_settings.html, saved as JSON
const B = Object.fromEntries(D.bits.map((n, i) => [n, 1 << i]));
const PLANS = { essential: 'Essential', premium: 'Premium', ultimate: 'Ultimate', pcgp: 'PC Game Pass' };
const PLAN_NOTE = { essential: 'A smaller library of games on console, PC and cloud, plus online multiplayer.',
  premium: 'The main Game Pass library on console, PC and cloud.',
  ultimate: 'Everything in Premium, plus new games on day one, EA Play and Ubisoft+ Classics.',
  pcgp: 'The PC library, with new games on day one and EA Play. No console games and no cloud play.' };
const COLL = { day_one: 'Day one releases (new games the day they launch)', ea_play: 'EA Play games', ubisoft_plus: 'Ubisoft+ Classics games' };
const CLOUD_HOURS = { essential: 5, premium: 10, ultimate: 15 };
const COLL_PLANS = { day_one: ['ultimate', 'pcgp'], ea_play: ['ultimate', 'pcgp'], ubisoft_plus: ['ultimate'] };
function offer() {
  const m = D.markets[S.cc], masks = Object.values(m.m), any = (b) => masks.some((x) => x & b);
  const planBits = (p) => p === 'pcgp' ? B.pc_game_pass : B[p + '_console'] | B[p + '_pc'];
  const plans = Object.keys(PLANS).filter((p) => any(planBits(p)));
  const pb = planBits(S.plan), coll = {};
  // Offered only with the plans that include it as an extra; some EA and Ubisoft games are also in Premium's own library,
  // and those must not disappear when someone unticks the extra.
  for (const k of Object.keys(COLL)) coll[k] = COLL_PLANS[k].includes(S.plan) && masks.some((x) => x & B[k] && x & pb);
  return { m, plans, pb, coll, console: S.plan !== 'pcgp', cloud: S.plan !== 'pcgp' && any(B.cloud) };
}
const base = () => ({ cc: 'US', plan: 'ultimate', console: true, pc: true, cloud: true, players: { single: false, local: false, online: false },
  coll: { day_one: true, ea_play: true, ubisoft_plus: true }, optimized: false, age: '', stars: '', y1: '', y2: '', hideWarn: 0, genresOff: 0, coming: true });
let S;
function count() { 
  const o = offer(), m = o.m, p = S.plan;
  const age = S.age === '' ? null : +S.age, stars = S.stars === '' ? null : +S.stars;
  const y1 = parseInt(S.y1) || 0, y2 = parseInt(S.y2) || 9999;  // 'Any' = open-ended
  const P = S.players, anyP = P.single || P.local || P.online;
  const rows = [], chips = {};
  const bump = (k) => { chips[k] = (chips[k] || 0) + 1; };
  for (const [i, x] of Object.entries(m.m)) {
    const onC = S.console && o.console && x & B[p + '_console'];
    const onP = S.pc && x & (p === 'pcgp' ? B.pc_game_pass : B[p + '_pc']);
    const onCloud = S.cloud && o.cloud && x & B.cloud && x & o.pb;
    const coming = S.coming && (S.console && o.console && x & B.coming_console || S.pc && x & B.coming_pc);
    if (!(onC || onP || onCloud || coming)) continue;
    if (Object.keys(COLL).some((k) => x & B[k] && o.coll[k] && !S.coll[k])) continue;
    const [title, f, a, w, gm, y, r] = D.games[i];
    if (anyP && !(P.single && f & 1 || P.local && f & 2 || P.online && f & 4)) continue;
    if (S.optimized && o.console && !(f & 16)) continue;
    if (age !== null && a != null && a > age) continue;
    if (stars !== null && r != null && r < stars) continue;
    if (y && (y < y1 || y > y2)) continue;
    if (w & S.hideWarn) continue;
    if (gm && !(gm & ~S.genresOff)) continue;
    const where = [onC && 'Console', onP && 'PC', onCloud && 'Cloud'].filter(Boolean);
    where.forEach(bump); if (coming && !where.length) bump('Coming soon');
    for (const k of Object.keys(COLL)) if (x & B[k] && o.coll[k]) bump({ day_one: 'Day one', ea_play: 'EA Play', ubisoft_plus: 'Ubisoft+' }[k]);
    if (m.leaving[i]) bump('Leaving soon');
    rows.push({ i, title, where, coming: coming && !where.length, age: a });
  }
  return rows.length; }
const W = (n) => 1 << D.warns.indexOf(n), G = (n) => 1 << D.genres.indexOf(n);
for (const [name, tweak] of [
  ['US ultimate defaults', s => {}],
  ['US essential', s => { s.plan = 'essential'; }],
  ['US premium', s => { s.plan = 'premium'; }],
  ['US PC Game Pass', s => { s.plan = 'pcgp'; }],
  ['GB ultimate, console only, no EA Play', s => { s.cc = 'GB'; s.pc = false; s.cloud = false; s.coll.ea_play = false; }],
  ['JP premium, local players, 4 stars', s => { s.cc = 'JP'; s.plan = 'premium'; s.players.local = true; s.stars = '4'; }],
  ['BR ultimate, up to 12, no Shooter, no Violence', s => { s.cc = 'BR'; s.age = '12'; s.genresOff = G('Shooter'); s.hideWarn = W('Violence'); }],
  ['US ultimate, cloud only, optimized, 2020-2023', s => { s.console = false; s.pc = false; s.optimized = true; s.y1 = '2020'; s.y2 = '2023'; }],
  ['US ultimate, no coming, no day one', s => { s.coming = false; s.coll.day_one = false; }],
  ['IN PC Game Pass, online, single', s => { s.cc = 'IN'; s.plan = 'pcgp'; s.players.online = true; s.players.single = true; }],
]) { S = base(); tweak(S); console.log(name + ': ' + count()); }
