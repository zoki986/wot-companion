// Played tanks of any EU player, looked up through the host's /api/player.

const UNAVAILABLE = "Player lookup isn't available right now.";

export const normalizeNickname = s => String(s ?? '').trim();

/** Wargaming's rule: 3–24 letters, digits or underscores. */
export const isValidNickname = s => typeof s === 'string' && /^[A-Za-z0-9_]{3,24}$/.test(s);

/**
 * @returns {{ ok: true, account, message? } | { ok: false, message }}
 *   account = { nickname, accountId, fetchedUtc, hidden, tanks: { [tankId]: { battles, wins, markOfMastery } } }
 */
export async function lookupPlayer(name, fetchFn = fetch) {
  let res;
  try {
    res = await fetchFn(`api/player?name=${encodeURIComponent(name)}`);
  } catch {
    return { ok: false, message: UNAVAILABLE };
  }
  if (res.ok) {
    const account = await res.json().catch(() => null);
    if (!account || typeof account.nickname !== 'string') return { ok: false, message: UNAVAILABLE };
    return account.hidden ? { ok: true, account, message: `${account.nickname} keeps their tank data private.` } : { ok: true, account };
  }
  if (res.status === 404) return { ok: false, message: `No EU player named ${name}.` };
  if (res.status === 400) return { ok: false, message: "That isn't a valid nickname (3–24 letters, digits or _)." };
  if (res.status === 429) {
    const wait = Number(res.headers?.get('retry-after'));
    return { ok: false, message: `Too many lookups. Try again ${Number.isFinite(wait) && wait > 0 ? `in ${wait} s` : 'shortly'}.` };
  }
  return { ok: false, message: UNAVAILABLE };
}

/** Puts a player's played tanks where every view reads them (core.account, core.played). Hidden or none → no player. */
export function setPlayer(core, account) {
  const usable = account && !account.hidden ? account : null;
  core.account = usable;
  core.played = new Set(Object.keys(usable?.tanks ?? {}).map(Number).filter(id => core.tanks.has(id)));
}

/** Runs async jobs; a job's answer is `stale` when a newer job started after it. */
export function createLatest() {
  let seq = 0;
  return {
    async run(factory) {
      const mine = ++seq;
      const value = await factory();
      return { stale: mine !== seq, value };
    },
  };
}
