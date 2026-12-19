#!/usr/bin/env python3
"""只发布微信播放器实际使用的背景音乐。3D 分包由 ArtPackBuilder 独立生成。"""
from __future__ import annotations

import hashlib
import shutil
import sys
from pathlib import Path

ROOT = Path(__file__).resolve().parents[1]
SRC = ROOT / "CdnArt"
OUT = ROOT / "Library" / "CdnOut" / "StreamingAssets"
MANIFEST = ROOT / "Assets" / "DressSort" / "Scripts" / "Platform" / "CdnManifest.cs"
BASE_URL = "https://726f-rosa-env-d7grf78r5dbd37323-1414200063.tcb.qcloud.la/dresssort/StreamingAssets/"
TRACKS = ("bgm_event", "bgm_lobby", "bgm_play")


def main() -> int:
    sources = [SRC / "Audio" / (name + ".mp3") for name in TRACKS]
    for src in sources:
        if not src.is_file():
            raise FileNotFoundError(src)
    # Only replace generated audio, preserving independently built AssetBundles.
    audio = OUT / "Audio"
    audio.mkdir(parents=True, exist_ok=True)
    entries = []
    for src in sources:
        digest = hashlib.md5(src.read_bytes()).hexdigest()
        rel = f"Audio/{src.stem}_{digest}.mp3"
        shutil.copyfile(src, OUT / rel)
        entries.append((f"Audio/{src.stem}", rel, src.stat().st_size))
    current = {OUT / rel for _, rel, _ in entries}
    for old in audio.glob("bgm_*_*.mp3"):
        if old not in current:
            old.unlink()

    lines = [
        "// 由 Tools/cdn_build.py 生成，别手改。",
        "using System.Collections.Generic;",
        "",
        "namespace DressSort",
        "{",
        "    public static class CdnManifest",
        "    {",
        f"        public const string BaseUrl = \"{BASE_URL}\";",
        "",
        "        // 逻辑名 -> 云上相对路径",
        "        public static readonly Dictionary<string, string> Files =",
        "            new Dictionary<string, string>",
        "            {",
    ]
    for name, url, _ in entries:
        lines.append(f"                {{ \"{name}\", \"{url}\" }},")
    lines += [
        "            };",
        "",
        "        public static string Url(string name)",
        "        {",
        "            string rel;",
        "            return Files.TryGetValue(name, out rel) ? BaseUrl + rel : null;",
        "        }",
        "    }",
        "}",
        "",
    ]
    MANIFEST.write_text("\n".join(lines), encoding="utf-8")

    total = 0
    for name, url, size in entries:
        total += size
        print(f"{size / 1024:7.1f} KB  {name}  ->  {url}")
    print(f"{len(entries)} files, {total / 1024 / 1024:.2f} MB -> {OUT}")
    return 0


if __name__ == "__main__":
    sys.exit(main())
