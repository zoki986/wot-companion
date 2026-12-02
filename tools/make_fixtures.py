#!/usr/bin/env python3
"""Generate canned Wargaming API responses used by the .NET tests and the mock API.

8 tanks in 2 nations, shaped like real /wot/encyclopedia and /wot/account responses.
Stats are realistic but NOT authoritative game data.
Usage: make_fixtures.py <out_dir>
"""
import base64, json, os, sys

OUT = sys.argv[1] if len(sys.argv) > 1 else "tests/WotCompanion.Tests/Fixtures"
os.makedirs(OUT, exist_ok=True)

ACCOUNT_ID = 500123456

def mod(mid, name, typ, tier, default, xp=None, credit=None, nxt=None, next_tanks=None):
    return dict(module_id=mid, name=name, type=typ, tier=tier, is_default=default,
                price_xp=xp, price_credit=credit, next_modules=nxt, next_tanks=next_tanks)

def gun(name, tier, cal, reload, aim, disp, dmg, pen, typ="ARMOR_PIERCING", fire_rate=None):
    fr = fire_rate or round(60 / reload, 2)
    return dict(name=name, tier=tier, caliber=cal, reload_time=reload, fire_rate=fr, aim_time=aim,
                dispersion=disp, traverse_speed=40, move_up_arc=25, move_down_arc=7, tag=name.lower().replace(" ", "_"), weight=1000), \
           [dict(type=typ, damage=[round(dmg*.75), dmg, round(dmg*1.25)], penetration=[round(pen*.75), pen, round(pen*1.25)], stun=None),
            dict(type="ARMOR_PIERCING_CR", damage=[round(dmg*.75), dmg, round(dmg*1.25)], penetration=[round(pen*1.3*.75), round(pen*1.3), round(pen*1.3*1.25)], stun=None),
            dict(type="HIGH_EXPLOSIVE", damage=[round(dmg*1.33*.75), round(dmg*1.33), round(dmg*1.33*1.25)], penetration=[round(cal/2*.75), round(cal/2), round(cal/2*1.25)], stun=None)]

def profile(tank_id, hp, weight, power, speed, turret, view, g, armor, modules, is_default):
    gun_obj, ammo = g
    return dict(tank_id=tank_id, hp=hp, hull_hp=hp - 40, weight=weight, max_weight=weight + 2000,
                speed_forward=speed, speed_backward=round(speed / 3), signal_range=600, max_ammo=60,
                is_default=is_default, profile_id="-".join(str(m) for m in modules.values()),
                armor=dict(hull=dict(front=armor[0], sides=armor[1], rear=armor[2]),
                           turret=dict(front=armor[3], sides=armor[4], rear=armor[5]) if armor[3] is not None else None),
                gun=gun_obj, ammo=ammo,
                engine=dict(name="Engine", power=power, fire_chance=0.15, tier=5, tag="eng", weight=500),
                suspension=dict(name="Suspension", traverse_speed=44, load_limit=weight + 2500, steering_lock_angle=0, tier=5, tag="sus", weight=8000),
                turret=dict(name=turret, hp=40, view_range=view, traverse_speed=46, traverse_left_arc=180, traverse_right_arc=180, tier=5, tag="tur", weight=3000),
                radio=dict(name="Radio", signal_range=600, tier=5, tag="rad", weight=50),
                siege=None, rapid=None, modules=modules)

# ---------- tanks ----------
T = {}

def tank(tid, name, short, nation, tier, typ, premium, next_tanks, prices_xp, price_credit, price_gold, tree, stock):
    T[tid] = dict(tank_id=tid, tag=short.lower().replace(" ", "_"), name=name, short_name=short, nation=nation,
                  tier=tier, type=typ, is_premium=premium, is_gift=False, is_wheeled=False,
                  next_tanks=next_tanks, prices_xp=prices_xp, price_credit=price_credit, price_gold=price_gold,
                  modules_tree={str(m["module_id"]): {k: v for k, v in m.items() if k != "tier"} for m in tree},
                  _tiers={m["module_id"]: m["tier"] for m in tree},
                  images=dict(small_icon=f"https://api.worldoftanks.eu/icons/{tid}.png",
                              contour_icon=f"https://api.worldoftanks.eu/icons/{tid}.png",
                              big_icon=f"https://api.worldoftanks.eu/icons/{tid}.png"),
                  default_profile=stock)

def single(tid, prefix):
    ids = [tid * 10 + k for k in range(5)]
    tree = [mod(ids[0], f"{prefix} turret", "vehicleTurret", 1, True), mod(ids[1], f"{prefix} gun", "vehicleGun", 1, True),
            mod(ids[2], "Engine", "vehicleEngine", 1, True), mod(ids[3], "Suspension", "vehicleChassis", 1, True),
            mod(ids[4], "Radio", "vehicleRadio", 1, True)]
    mods = dict(turret_id=ids[0], gun_id=ids[1], engine_id=ids[2], suspension_id=ids[3], radio_id=ids[4])
    return tree, mods

# USSR
MS1, T34, T3485, SU85, SU5, T127 = 3329, 1, 2049, 2817, 3089, 33
SKT50, TVP = 61953, 62209

tree, mods = single(MS1, "MS-1")
tank(MS1, "MS-1", "MS-1", "ussr", 1, "lightTank", False, {str(T34): 41000, str(SU85): 8000}, None, 0, 0, tree,
     profile(MS1, 110, 5600, 50, 32, "MS-1 turret", 270, gun("37 mm Hotchkiss", 1, 37, 2.1, 1.9, 0.5, 36, 34), (18, 16, 16, 18, 16, 16), mods, True))

# T-34: two turrets, three guns -> top = 1942 turret + 57 mm ZiS-4 (tier 6); F-34 (tier 5) is an alt gun
t34 = [mod(110, "T-34 mod. 1940", "vehicleTurret", 4, True, None, None, [111, 112]),
       mod(113, "T-34 mod. 1942", "vehicleTurret", 5, False, 4500, 12000, [114]),
       mod(111, "76 mm L-11", "vehicleGun", 4, True, None, None, [112]),
       mod(112, "76 mm F-34", "vehicleGun", 5, False, 2300, 14000, None),
       mod(114, "57 mm ZiS-4", "vehicleGun", 6, False, 9400, 35000, None),
       mod(115, "V-2", "vehicleEngine", 5, True), mod(116, "V-2-34", "vehicleEngine", 6, False, 6600, 30000),
       mod(117, "T-34 mod. 1941", "vehicleChassis", 5, True, None, None, [118]), mod(118, "T-34 mod. 1943", "vehicleChassis", 6, False, 3400, 9000, None, [T3485]),
       mod(119, "9R", "vehicleRadio", 5, True), mod(120, "9RM", "vehicleRadio", 6, False, 3500, 18000)]
t34_stock_mods = dict(turret_id=110, gun_id=111, engine_id=115, suspension_id=117, radio_id=119)
tank(T34, "T-34", "T-34", "ussr", 5, "mediumTank", False, {str(T3485): 30200}, {str(MS1): 41000}, 356700, 0, t34,
     profile(T34, 450, 28500, 500, 54, "T-34 mod. 1940", 330, gun("76 mm L-11", 4, 76, 3.7, 2.3, 0.48, 110, 68), (45, 45, 40, 52, 52, 52), t34_stock_mods, True))
T34_TOP = dict(turret_id=113, gun_id=114, engine_id=116, suspension_id=118, radio_id=120)
T34_TOP_PROFILE = profile(T34, 470, 29800, 520, 54, "T-34 mod. 1942", 350, gun("57 mm ZiS-4", 6, 57, 2.3, 1.7, 0.33, 85, 112), (45, 45, 40, 52, 52, 52), T34_TOP, False)
T34_ALT_PROFILE = profile(T34, 470, 29400, 520, 54, "T-34 mod. 1942", 350, gun("76 mm F-34", 5, 76, 3.4, 2.3, 0.46, 110, 86), (45, 45, 40, 52, 52, 52), dict(T34_TOP, gun_id=112), False)

# T-34-85: two tier-7 guns; 122 mm D-2-5T wins on damage x pen
t3485 = [mod(130, "T-34-85", "vehicleTurret", 6, True, None, None, [131, 132]),
         mod(133, "T-34-85M", "vehicleTurret", 7, False, 9300, 25000, [134, 135]),
         mod(131, "76 mm S-54", "vehicleGun", 6, True), mod(132, "85 mm ZiS-S-53", "vehicleGun", 6, False, 4000, 25000),
         mod(134, "85 mm D-5T-85BM", "vehicleGun", 7, False, 17500, 60000),
         mod(135, "122 mm D-2-5T", "vehicleGun", 7, False, 17500, 60000),
         mod(136, "V-2-34", "vehicleEngine", 6, True), mod(137, "V-2-34M", "vehicleEngine", 7, False, 9000, 32000),
         mod(138, "T-34-85", "vehicleChassis", 6, True), mod(139, "T-34-85M", "vehicleChassis", 7, False, 5300, 15000),
         mod(140, "9RM", "vehicleRadio", 6, True), mod(141, "10RK", "vehicleRadio", 7, False, 6000, 30000)]
t3485_stock = dict(turret_id=130, gun_id=131, engine_id=136, suspension_id=138, radio_id=140)
tank(T3485, "T-34-85", "T-34-85", "ussr", 6, "mediumTank", False, {}, {str(T34): 30200}, 913000, 0, t3485,
     profile(T3485, 800, 32000, 520, 54, "T-34-85", 360, gun("76 mm S-54", 6, 76, 3.6, 2.3, 0.42, 110, 110), (45, 45, 45, 90, 75, 52), t3485_stock, True))
T3485_TOP = dict(turret_id=133, gun_id=135, engine_id=137, suspension_id=139, radio_id=141)
T3485_PROFILES = {
    135: profile(T3485, 860, 33500, 600, 54, "T-34-85M", 370, gun("122 mm D-2-5T", 7, 122, 11.3, 3.4, 0.46, 370, 175, "ARMOR_PIERCING"), (45, 45, 45, 90, 75, 52), T3485_TOP, False),
    134: profile(T3485, 860, 32800, 600, 54, "T-34-85M", 370, gun("85 mm D-5T-85BM", 7, 85, 3.9, 2.3, 0.37, 160, 144), (45, 45, 45, 90, 75, 52), dict(T3485_TOP, gun_id=134), False),
}

tree, mods = single(SU85, "SU-85")
tank(SU85, "SU-85", "SU-85", "ussr", 5, "AT-SPG", False, {}, {str(MS1): 8000}, 370000, 0, tree,
     profile(SU85, 300, 29000, 500, 55, "SU-85 casemate", 330, gun("85 mm D-5S-85", 5, 85, 4.5, 2.1, 0.39, 160, 120), (45, 45, 45, None, None, None), mods, True))

# SU-5: SPG with null view range (Review Focus 1); not connected in the tree -> "others"
tree, mods = single(SU5, "SU-5")
su5 = profile(SU5, 200, 13000, 150, 30, "SU-5", None, gun("122 mm M-30", 4, 122, 22, 5, 0.75, 450, 61, "HIGH_EXPLOSIVE"), (15, 15, 15, None, None, None), mods, True)
su5["ammo"] = su5["ammo"][:1]
tank(SU5, "SU-5", "SU-5", "ussr", 4, "SPG", False, {}, None, 140000, 0, tree, su5)

tree, mods = single(T127, "T-127")
tank(T127, "T-127", "T-127", "ussr", 3, "lightTank", True, {}, None, 0, 850, tree,
     profile(T127, 290, 13000, 250, 52, "T-127", 300, gun("45 mm 20K", 3, 45, 2.1, 1.7, 0.43, 47, 51), (40, 40, 40, 45, 45, 45), mods, True))

# Czech
tree, mods = single(SKT50, "Škoda T 50")
tank(SKT50, "Škoda T 50", "Škoda T 50", "czech", 9, "mediumTank", False, {str(TVP): 182000}, None, 3570000, 0, tree,
     profile(SKT50, 1650, 34000, 860, 60, "Škoda T 50", 400, gun("90 mm Vz. 44-53", 9, 90, 5.5, 2.1, 0.35, 240, 212), (50, 35, 30, 120, 60, 50), mods, True))
tree, mods = single(TVP, "TVP T 50/51")
tank(TVP, "TVP T 50/51", "TVP T 50/51", "czech", 10, "mediumTank", False, {}, {str(SKT50): 182000}, 6100000, 0, tree,
     profile(TVP, 1900, 36000, 1000, 60, "TVP T 50/51", 400, gun("100 mm AP vz. 44", 10, 100, 2.2, 2.3, 0.37, 320, 218, fire_rate=None), (60, 40, 35, 120, 70, 50), mods, True))

# ---------- write responses ----------
def write(name, obj):
    with open(os.path.join(OUT, name), "w", encoding="utf-8") as f:
        json.dump(obj, f, ensure_ascii=False, indent=1)

ok = lambda data, **meta: dict(status="ok", meta=dict(count=len(data) if hasattr(data, "__len__") else 1, **meta), data=data)
err = lambda code, msg, field=None, value=None: dict(status="error", error=dict(code=code, message=msg, field=field, value=value))

modules = {}
for t in T.values():
    for mid, tier in t.pop("_tiers").items():
        modules[str(mid)] = dict(module_id=mid, tier=tier)
ids = list(T)
write("vehicles_p1.json", ok({str(i): T[i] for i in ids[:5]}, page_total=2, total=len(ids), limit=100, page=1))
write("vehicles_p2.json", ok({str(i): T[i] for i in ids[5:]}, page_total=2, total=len(ids), limit=100, page=2))

write("modules.json", ok(modules, page_total=1, total=len(modules), limit=100, page=1))

write("profile_t34_zis4.json", ok({str(T34): T34_TOP_PROFILE}))
write("profile_t34_f34.json", ok({str(T34): T34_ALT_PROFILE}))
write("profile_t3485_d25t.json", ok({str(T3485): T3485_PROFILES[135]}))
write("profile_t3485_d5t.json", ok({str(T3485): T3485_PROFILES[134]}))
write("profile_invalid.json", err(402, "INVALID_GUN_ID", "gun_id", "0"))
write("rate_limit.json", err(407, "REQUEST_LIMIT_EXCEEDED"))

write("account_list.json", ok([dict(nickname="sample_player", account_id=ACCOUNT_ID)]))
write("account_list_empty.json", ok([]))
write("account_tanks.json", ok({str(ACCOUNT_ID): [
    dict(tank_id=MS1, statistics=dict(battles=120, wins=63), mark_of_mastery=3),
    dict(tank_id=T34, statistics=dict(battles=85, wins=46), mark_of_mastery=2),
    dict(tank_id=SKT50, statistics=dict(battles=40, wins=22), mark_of_mastery=0)]}))
write("account_tanks_hidden.json", ok({str(ACCOUNT_ID): None}))

# 1x1 PNG
png = base64.b64decode("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mNk+M9QDwADhgGAWjR9awAAAABJRU5ErkJggg==")
with open(os.path.join(OUT, "icon.png"), "wb") as f:
    f.write(png)

print(f"wrote fixtures for {len(T)} tanks to {OUT}")
