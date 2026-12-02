// Hand-made nation: A(I) → B(II) → C(III), D(III); C → E(IV) 10000; D → E(IV) 3000; D → F(IV); P premium.
export const A = 1, B = 2, C = 3, D = 4, E = 5, F = 6, P = 7;
const t = (id, tier, nextTanks, pricesXp, extra = {}) => ({ id, tier, nation: 'test', type: 'mediumTank', isPremium: false, isGift: false, nextTanks, pricesXp, ...extra });
export const tanks = [
  t(A, 1, { [B]: 2000 }, {}),
  t(B, 2, { [C]: 5000, [D]: 6000 }, { [A]: 2000 }),
  t(C, 3, { [E]: 10000 }, { [B]: 5000 }),
  t(D, 3, { [E]: 3000, [F]: 8000 }, { [B]: 6000 }),
  t(E, 4, {}, { [C]: 10000, [D]: 3000 }),
  t(F, 4, {}, { [D]: 8000 }),
  t(P, 3, {}, {}, { isPremium: true }),
];
const m = (name, isDefault, priceXp, nextModules = [], nextTanks = []) => ({ name, type: 'vehicleGun', tier: 1, isDefault, priceXp, priceCredit: 0, nextModules, nextTanks });
export const nationDoc = {
  schemaVersion: 1, nation: 'test',
  tanks: {
    [A]: { modulesTree: { 11: m('a-gun', true, null), 12: m('a-sus', false, 300, [], [B]) } },
    [B]: { modulesTree: { 21: m('b-tur', true, null, [22]), 22: m('b-sus', false, 700, [23]), 23: m('b-eng', false, 1500, [], [C]), 24: m('b-gun', false, 900, [], [D]) } },
    [C]: { modulesTree: { 31: m('c-gun', false, 2500, [], [E]) } },
    [D]: { modulesTree: { 41: m('d-sus', false, 1200, [], [E, F]) } },
    [E]: { modulesTree: {} }, [F]: { modulesTree: {} }, [P]: { modulesTree: {} },
  },
};
export const byId = new Map(tanks.map(x => [x.id, x]));
