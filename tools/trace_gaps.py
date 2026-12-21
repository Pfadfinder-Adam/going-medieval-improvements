"""Analyze BepInEx/gm_goal_trace.csv (GM Tweaks 0.6.0 goal trace).
Usage: python trace_gaps.py <csv>
Prints: gap END->next START per settler (real and game seconds) by speed, by ended goal/condition,
what happens inside gaps (INIT/INITFAIL counts and failing goals), and action-switch gaps (ACTDONE->next ACT).
"""
import csv, sys, statistics as st
from collections import defaultdict, Counter

rows = []
for r in csv.DictReader(open(sys.argv[1], encoding="utf-8-sig"), delimiter=";"):
    try:  # skip a cut last line (game closed before flush)
        r["real"] = float(r["real_s"]); r["game"] = float(r["game_s"]); r["spd"] = float(r["speed"])
    except (TypeError, ValueError):
        continue
    if len(sys.argv) > 2 and not r["agent"].startswith(sys.argv[2]):  # optional filter: S settlers, A animals, N others
        continue
    rows.append(r)
by = defaultdict(list)
for r in rows:
    by[r["agent"]].append(r)

def q(xs):
    if not xs: return "n=0"
    xs = sorted(xs)
    p = lambda f: xs[min(len(xs) - 1, int(f * len(xs)))]
    return f"n={len(xs)} med={st.median(xs):.2f} p75={p(.75):.2f} p90={p(.9):.2f} max={xs[-1]:.2f} sum={sum(xs):.1f}"

gaps = []  # (speed, real, game, endgoal, cond, nextgoal, inits, fails, failgoals)
for a, rs in by.items():
    for i, r in enumerate(rs):
        if r["event"] != "END": continue
        inits = fails = 0; fg = Counter()
        for s in rs[i + 1:]:
            if s["event"] == "INIT": inits += 1
            elif s["event"] == "INITFAIL": fails += 1; fg[s["goal"]] += 1
            elif s["event"] == "START":
                gaps.append((r["spd"], s["real"] - r["real"], s["game"] - r["game"], r["goal"], r["detail"].split("/")[0], s["goal"], inits, fails, fg))
                break
            elif s["event"] == "END": break

print("== END -> next START gap, by speed")
for spd in sorted({g[0] for g in gaps}):
    G = [g for g in gaps if g[0] == spd]
    print(f"speed {spd}: real {q([g[1] for g in G])}")
    print(f"          game {q([g[2] for g in G])}")
print("\n== by end condition (real s)")
for c in sorted({g[4] for g in gaps}):
    print(c, q([g[1] for g in gaps if g[4] == c]))
print("\n== gap vs INITFAIL count inside gap (real s)")
for k in sorted({min(g[7], 10) for g in gaps}):
    print(f"fails={k}{'+' if k == 10 else ''}", q([g[1] for g in gaps if min(g[7], 10) == k]))
print("\n== goals failing init inside gaps (top)")
tot = Counter()
for g in gaps: tot.update(g[8])
for k, v in tot.most_common(15): print(v, k)
print("\n== ended goal -> gap (real s), top by total")
eg = defaultdict(list)
for g in gaps: eg[(g[3], g[4])].append(g[1])
for k, v in sorted(eg.items(), key=lambda kv: -sum(kv[1]))[:15]: print(k, q(v))
print("\n== big gaps (real > 1.5 s), first 25")
n = 0
for a, rs in by.items():
    for i, r in enumerate(rs):
        if r["event"] != "END": continue
        for j in range(i + 1, len(rs)):
            if rs[j]["event"] in ("START", "END"): break
        if rs[j]["event"] == "START" and rs[j]["real"] - r["real"] > 1.5 and n < 25:
            n += 1
            seq = " | ".join(f'{s["real"]-r["real"]:.2f} {s["event"]} {s["goal"]} {s["detail"]}' for s in rs[i:j + 1])
            print(f"agent {a} spd {r['spd']}: {seq[:600]}")

print("\n== action switch gap ACTDONE -> next ACT in same goal (real s), by next action")
sw = defaultdict(list)
for a, rs in by.items():
    for i, r in enumerate(rs[:-1]):
        s = rs[i + 1]
        if r["event"] == "ACTDONE" and s["event"] == "ACT" and r["goal"] == s["goal"]:
            sw[s["detail"]].append(s["real"] - r["real"])
allsw = [x for v in sw.values() for x in v]
print("all", q(allsw))
for k, v in sorted(sw.items(), key=lambda kv: -sum(kv[1]))[:10]: print(k, q(v))
print("\n== action durations ACT -> ACTDONE (real s), top by total")
du = defaultdict(list)
for a, rs in by.items():
    open_ = {}
    for r in rs:
        if r["event"] == "ACT": open_[r["detail"]] = r
        elif r["event"] == "ACTDONE":
            nm = r["detail"].rsplit("/", 1)[0]
            if nm in open_: du[(open_[nm]["goal"], nm)].append(r["real"] - open_.pop(nm)["real"])
for k, v in sorted(du.items(), key=lambda kv: -sum(kv[1]))[:15]: print(k, q(v))
