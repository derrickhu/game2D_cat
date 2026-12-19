"""Replay fixed reward CSVs using the crafting inventory caps. No random rolls."""

from csv import reader
from pathlib import Path
from collections import Counter


def rows(name):
    with Path(__file__).with_name(name + ".csv").open(encoding="utf-8-sig") as f:
        return list(reader(f))[1:]


levels = rows("levels")
tasks = [(int(goals), int(buttons)) for goals, buttons in rows("tasks")]
assert tasks == [(2, 3), (4, 5)]
transferred = rows("task-patterns-to-levels")
assert len(transferred) == len({row[1] for row in transferred}) == 28
assert all(levels[int(lv) - 1][13] == key for lv, key, _ in transferred)
recipes = {key: list(map(int, mats)) for key, _, _, _, *mats in rows("recipes")}
slots = {key: slot for key, _, slot, *_ in rows("recipes")}
series = dict(rows("series"))
capacity = [26, 27, 11, 11, 11, 11, 15, 15]
milestones = [int(row[0]) for row in levels if row[13]]
sources = [row[13] for row in levels if row[13]]
assert milestones[:5] == [1, 5, 10, 16, 23] and milestones[-1] == 1000
assert all(4 <= y - x <= 7 for x, y in zip(milestones, milestones[1:]))
assert all(sum(map(int, row[14:22])) > 0 for row in levels)
assert len(sources) == 189 and len(series) == 48 and set(series) <= set(sources)
assert all(slots[k] == slots[v] for k, v in series.items())
assert Counter(sources + list(series.values()) +
               ["hair_pink", "hair_milktea", "teal_sailor"]) == Counter(recipes.keys())


def simulate(
    double=False,
    daily=False,
    craft=True,
    pace=10,
    *,
    cars=None,
    car_double=None,
    blocked=None,
    trace=None,
):
    """With cars specified, isolate event income from sign-in, club and share rewards."""
    if cars is not None:
        assert not daily and 0 <= cars <= 8
    stock = [0] * 8
    earned = [0] * 8
    capped = [0] * 8
    peak = 0
    offers = Counter()
    spent = 0
    pending = []
    made = Counter()
    # ordinary, ad bonus, side activities. Daily tasks never add materials.
    income = Counter()

    def receive(mats, channel, watch=False):
        if watch:
            offers["requested"] += 1
        for m, v in enumerate(mats):
            credit = min(capacity[m] - stock[m], v)
            capped[m] += v - credit
            if blocked is not None:
                blocked[channel, m] += v - credit
            earned[m] += credit
            income[channel] += credit
            stock[m] += credit
        if watch and all(stock[m] + v <= capacity[m] for m, v in enumerate(mats)):
            offers["shown"] += 1
            receive(mats, "ad")

    def one(m, watch=False):
        receive([int(i == m) for i in range(8)], "daily", watch)

    def spend(lv):
        nonlocal peak, spent
        peak = max(peak, sum(stock))
        assert all(0 <= v <= capacity[i] for i, v in enumerate(stock))
        if not craft:
            return
        # A player may make a newly opened variant in the same workshop visit.
        queue = pending.copy()
        for key in queue:
            req = recipes[key]
            if all(a >= b for a, b in zip(stock, req)):
                pending.remove(key)
                spent += sum(req)
                for m, v in enumerate(req):
                    stock[m] -= v
                made[slots[key]] += 1
                if trace is not None:
                    trace.append((lv, key))
                if key in series:
                    pending.append(series[key])
                    queue.append(series[key])

    checkpoints = []
    for lv, row in enumerate(levels, 1):
        assert int(row[0]) == lv
        if row[13]:
            pending.append(row[13])
        receive(list(map(int, row[14:22])), "level", double)
        spend(lv)
        if cars is not None and lv % pace == 0:
            for m in [0, 1, 3, 4, 2, 5, 6, 7][:cars]:
                one(m, double if car_double is None else car_double)
            spend(lv)
        if daily and lv % pace == 0:
            day = lv // pace
            if day == 7:
                pending.append("hair_pink")
            else:
                one((day - 1) % 7, double)
            one(6)  # daily share
            # stress both club slots as materials, cycle the indices
            one((day * 3) % 8)
            one((day * 3 + 1) % 8)
            for m in [0, 1, 3, 4, 2, 5, 6, 7]:
                one(m, double)
            spend(lv)
        if lv in [5, 10, 20, 50, 100, 300, 500, 1000]:
            checkpoints.append(sum(made.values()))
    assert sum(stock) + spent == sum(earned) == sum(income.values())
    assert len(levels) == 1000 and len(recipes) == 240
    assert not income["task"]
    if not daily and not cars:
        assert income["level"] + sum(capped) == 1152
        # Only offer a double grant when all its materials fit.
        assert offers["requested"] == (1000 if double else 0)
        assert offers["shown"] <= income["ad"] <= min(2 * offers["shown"], 1152)
        if craft and pace == 10 and not double:
            assert not any(capped)
    return checkpoints, made, stock, peak, income, capped, offers


if __name__ == "__main__":
    for days in [1, 3, 7]:
        main = sum(int(row[2]) for row in levels[:10 * days])
        print(f"每天首通10关，第{days}天累计绿纽扣 | 主线 {main} | 加两项目标 {main+days*tasks[0][1]} | 加全部目标 {main+days*sum(n for _, n in tasks)}")
    print(
        "场景 | 第5/10/20/50/100/300/500/1000关累计制作 | 裙/发/翼 | 期末库存 | 峰值 | 实际入库 | 受限量 | 翻倍次数 | 第1/3/7天 | 制作最长间隔(关)"
    )
    for label, args in [
        ("只过主线", ()),
        ("纯主线全翻倍", (True,)),
        ("含每日奖励", (False, True)),
        ("含每日奖励且翻倍", (True, True)),
        ("只领不制作", (True, True, False)),
        ("每天仅过5关且全领", (True, True, True, 5)),
    ]:
        trace = []
        counts, made, stock, peak, income, capped, offers = simulate(
            *args, trace=trace)
        if label == "只过主线":
            assert trace[:3] == [(1, "lemon_print"), (11, "mint_bow"), (28, "strawberry")]
            assert all(b - a <= 35 for (a, _), (b, _) in zip(trace, trace[1:]))
            assert 65 <= len(trace) <= 75
            # Count a first clear once even when crafting and a print land together.
            moments = sorted(set(milestones).union(lv for lv, _ in trace))
            assert max(b - a - 1 for a, b in zip(moments, moments[1:])) <= 6
        types = "/".join(str(made[k]) for k in ("Dress", "Hair", "Wings"))
        videos = (
            f"{offers['shown']}/{offers['requested']}" if offers["requested"] else "—"
        )
        print(
            label,
            "/".join(map(str, counts)),
            types,
            sum(stock),
            peak,
            sum(income.values()),
            sum(capped),
            videos,
            "/".join(str(sum(lv <= day * (args[3] if len(args) > 3 else 10)
                             for lv, _ in trace)) for day in (1, 3, 7)),
            max((b - a for (a, _), (b, _) in zip(trace, trace[1:])), default=0),
            sep=" | ",
        )
    print("纯主线有图纸或完成制作的关数", len(moments), "前 30 关节点", [lv for lv in moments if lv <= 30])
