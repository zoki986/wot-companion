import { fold } from './text.js';

/**
 * Predicate for index tanks, shared by Search and the all-tanks table.
 * @param filters { tier?, nation?, type?, premium?: 'only'|'none', playedOnly? }
 */
export function tankMatcher(query, filters, playedIds) {
  const q = fold(query);
  const f = filters ?? {};
  return t => (!q || fold(t.name).includes(q) || fold(t.shortName).includes(q))
    && (!f.tier || t.tier === Number(f.tier))
    && (!f.nation || t.nation === f.nation)
    && (!f.type || t.type === f.type)
    && (f.premium !== 'only' || t.isPremium)
    && (f.premium !== 'none' || !t.isPremium)
    && (!f.playedOnly || playedIds.has(t.id));
}
