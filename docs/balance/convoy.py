"""Isolate the two daily wardrobe deliveries from other daily sources."""

from collections import Counter
from simulate import simulate


def report(pace, cars, double, car_double):
    blocked = Counter()
    points, _, stock, peak, income, capped, _ = simulate(
        double, pace=pace, cars=cars, car_double=car_double, blocked=blocked
    )
    event = [blocked["daily", m] for m in range(8)]
    assert income["daily"] + sum(event) == cars * (1000 // pace)
    print(
        pace,
        cars,
        int(double),
        int(car_double),
        points[-1],
        sum(stock),
        peak,
        sum(capped),
        sum(event),
        "/".join(map(str, event)),
    )


if __name__ == "__main__":
    print(
        "日关数 日车数 主线翻倍 活动翻倍 制作 余量 峰值 未入库 其中活动 活动受限(布发红黄蓝黑蕾星)"
    )
    for pace in [10, 5, 20]:
        for cars in [0, 4, 8]:
            for mode in [(False, False), (False, True), (True, True)]:
                if cars == 0 and mode[1] and not mode[0]:
                    continue
                report(pace, cars, *mode)
