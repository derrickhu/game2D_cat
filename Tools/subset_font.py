#!/usr/bin/env python3
"""构建《一裙又一裙》双字重圆体商业中文字库（Resource Han Rounded CN, SIL OFL 1.1）：
  - Assets/DressSort/Resources/Fonts/UiFont.ttf       (Heavy  — 主标题、按钮 CTA、顶栏数字、角标)
  - Assets/DressSort/Resources/Fonts/UiFontMedium.ttf (Medium — 正文、副标题、提示说明、引导文案)

自动扫描 Assets/DressSort/Scripts、Editor、Data/Items/*.asset（含 YAML \\uXXXX 转义中文名）及
wave2_catalog_manifest.json 的全部用字，并附带完整常用标点/数字/界面词汇池，确保 0 缺字方块且体积轻量。

用法：
    /usr/bin/python3 Tools/subset_font.py --heavy /tmp/rhr/ResourceHanRoundedCN-Heavy.ttf --medium /tmp/rhr/ResourceHanRoundedCN-Medium.ttf
    /usr/bin/python3 Tools/subset_font.py --check
"""
from __future__ import annotations

import argparse
import re
from pathlib import Path

from fontTools import subset
from fontTools.ttLib import TTFont

ROOT = Path(__file__).resolve().parent.parent
SCRIPTS = ROOT / "Assets" / "DressSort" / "Scripts"
EDITOR = ROOT / "Assets" / "DressSort" / "Editor"
DATA = ROOT / "Assets" / "DressSort" / "Data"
OUT_HEAVY = ROOT / "Assets" / "DressSort" / "Resources" / "Fonts" / "UiFont.ttf"
OUT_MEDIUM = ROOT / "Assets" / "DressSort" / "Resources" / "Fonts" / "UiFontMedium.ttf"

EXTRA = (
    "0123456789"
    "abcdefghijklmnopqrstuvwxyz"
    "ABCDEFGHIJKLMNOPQRSTUVWXYZ"
    " .,:;!?+-*/%()[]{}<>=_'\"#&@~|\\^$"
    "：，。！？、；「」『』（）【】《》—…·•×÷＋－±％✓★☆♪♡♥"
    "°²Δ–“”↔∈∋≈⌒"
    "第关星步件条已解锁全部收集奖励继续下一确定取消提示新手完成整理"
    "获得材料放入工坊看视频翻倍双倍领取回到首页试穿保存搭配还原穿搭"
    "游戏圈排行榜签到任务活动体力不足过一会儿再来即将开放补充设置稍后"
    "裙子发型翅膀衣橱专车上车重开返回暂停继续游戏重新开始步数用完了"
    "点击任意位置展开查看图纸制作穿戴立即换上免费解锁临时挂钩交换撤回随机"
    "今日第天已领取明日再来可领取待解锁进度距下一份礼物还差"
    "我的排名未上榜授权头像昵称微信好友总榜舞台秀台拍大片送礼"
    "鼓阔鲜贪炮贯钻久遇乎坏奏员摘泛狠赢拣晨六绳胺"
    "抵制不良游戏，拒绝盗版游戏。注意自我保护，谨防受骗上当。适度游戏益脑，沉迷游戏伤身。合理安排时间，享受健康生活。"
    "布匹发丝蕾丝染料红黄蓝绿紫粉白黑金银棕青橙柠桃樱莓薄荷抹茶"
)

VAR_TABLES = ("fvar", "gvar", "cvar", "avar", "STAT", "HVAR", "VVAR", "MVAR", "DSIG")


def collect_characters() -> set[str]:
    chars = set(EXTRA)
    for folder in (SCRIPTS, EDITOR):
        if not folder.exists():
            continue
        for path in folder.rglob("*.cs"):
            text = path.read_text(encoding="utf-8", errors="ignore")
            for literal in re.findall(r'"((?:[^"\\\n]|\\.)*)"', text):
                chars.update(literal)
            for ch in text:
                # Include Chinese outside literals, but ignore decorative comment symbols.
                if "\u3400" <= ch <= "\u9fff":
                    chars.add(ch)
    # SDK dialogs use the same bundled fonts and are outside Assets.
    runtime = ROOT.parent / "publish_sdk" / "packages" / "sdk-unity" / "Runtime"
    for src in ("UI/PublishDiagnosticDialog.cs", "Manage/GameManageClient.cs"):
        path = runtime / src
        if path.exists():
            for line in path.read_text(encoding="utf-8").splitlines():
                if '"' in line:
                    chars.update(line)
    # Scan all ScriptableObject ItemDef YAML displayName / desc (decode \uXXXX)
    if DATA.exists():
        for path in list(DATA.rglob("*.asset")) + list(DATA.rglob("*.json")):
            raw = path.read_text(encoding="utf-8", errors="ignore")
            for m in re.finditer(r"\\u([0-9a-fA-F]{4})", raw):
                chars.add(chr(int(m.group(1), 16)))
            for ch in raw:
                if ord(ch) > 0x7F:
                    chars.add(ch)
    return {c for c in chars if c.isprintable() and c != "\t"} | {" "}


def sanitize_and_rename(font: TTFont, family: str) -> None:
    for tbl in VAR_TABLES:
        if tbl in font:
            del font[tbl]
    if "glyf" in font:
        glyf = font["glyf"]
        for gname in font.getGlyphOrder():
            g = glyf[gname]
            if g.numberOfContours > 0 and hasattr(g, "flags") and len(g.flags) > 0:
                for idx in range(len(g.flags)):
                    if g.flags[idx] & 0x40:
                        g.flags[idx] &= ~0x40
    ps = family.replace(" ", "")
    for rec in font["name"].names:
        if rec.nameID in (1, 4, 16, 21):
            rec.string = family
        elif rec.nameID in (3, 6, 20):
            rec.string = ps
        elif rec.nameID in (2, 17, 22):
            rec.string = "Regular"


def build_subset(src: Path, dst: Path, text: str, family: str) -> None:
    font = TTFont(str(src))
    cmap = font.getBestCmap() or {}
    missing = [c for c in text if ord(c) not in cmap and not c.isspace() and ord(c) > 0x7F]

    opts = subset.Options()
    opts.layout_features = ["*"]
    opts.name_IDs = ["*"]
    opts.name_languages = ["*"]
    opts.notdef_outline = True
    opts.hinting = True
    opts.desubroutinize = True
    opts.drop_tables += list(VAR_TABLES)
    sub = subset.Subsetter(opts)
    sub.populate(text=text)
    sub.subset(font)

    sanitize_and_rename(font, family)
    dst.parent.mkdir(parents=True, exist_ok=True)
    font.save(str(dst))
    font.close()
    print(f"✔ {dst.relative_to(ROOT)} ({family}): {len(text)} chars, {dst.stat().st_size // 1024} KB, missing={''.join(missing[:20]) or 'none'}")


def check_bundled_fonts(chars: set[str]) -> None:
    # Editor system font fallback can mask missing glyphs on mini-game hosts.
    failed = False
    for path in (OUT_HEAVY, OUT_MEDIUM):
        with TTFont(path) as font:
            cmap = font.getBestCmap() or {}
            missing = sorted(ch for ch in chars if cmap.get(ord(ch)) in (None, ".notdef"))
        print(f"{path.name} missing = {missing}")
        failed |= bool(missing)
    if failed:
        raise SystemExit("Bundled font coverage failed. Rebuild both UI fonts with Tools/subset_font.py.")


def main() -> None:
    ap = argparse.ArgumentParser()
    ap.add_argument("--check", action="store_true", help="Verify bundled fonts without source TTFs or writes")
    ap.add_argument("--heavy", default="/tmp/rhr/ResourceHanRoundedCN-Heavy.ttf")
    ap.add_argument("--medium", default="/tmp/rhr/ResourceHanRoundedCN-Medium.ttf")
    args = ap.parse_args()

    chars = collect_characters()
    text = "".join(sorted(chars))
    cjk = sum(1 for c in chars if 0x4E00 <= ord(c) <= 0x9FFF)
    print(f"Collected {len(chars)} unique characters ({cjk} CJK)")

    if not args.check:
        build_subset(Path(args.heavy), OUT_HEAVY, text, "DressSort Rounded Heavy")
        build_subset(Path(args.medium), OUT_MEDIUM, text, "DressSort Rounded Medium")
    check_bundled_fonts(chars)


if __name__ == "__main__":
    main()
