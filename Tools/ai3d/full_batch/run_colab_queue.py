#!/usr/bin/env python3
"""Resumable Colab L4 Hunyuan3D-2 Queue Runner for the 38-model Full-Game Mega-Batch.

Features:
- Skips already-downloaded valid >500KB GLBs (Tools/ai3d/out_hy3d/batch_<name>_raw.glb)
- Direct connection first, automatic fallback to HTTPS_PROXY=http://127.0.0.1:7897 on network errors
- Up to 3x retries per item on transient 502/503/504/524/tunnel hiccups
- Enforces --require-texture on every call
- Supports --drain (processes any cutouts that arrive while previous items are running!)
- Supports --only <name> --seed 77 --force for surgical single-item re-rolls after visual QA
- NEVER stops or releases Colab!

Usage:
  /usr/bin/python3 Tools/ai3d/full_batch/run_colab_queue.py --categories dresses wings
  /usr/bin/python3 Tools/ai3d/full_batch/run_colab_queue.py --drain
  /usr/bin/python3 Tools/ai3d/full_batch/run_colab_queue.py --only head_twin_tails --seed 77 --force
"""
from __future__ import annotations

import argparse
import json
import os
import subprocess
import sys
import time
from pathlib import Path
from typing import List

sys.path.insert(0, str(Path(__file__).resolve().parent))
from batch_manifest import (  # noqa: E402
    CATEGORIES,
    HY3D_CLI,
    ITEMS,
    OUT_HY3D,
    BatchItem,
    cutout_path_for,
    glb_path_for,
)

PROXY_URL = "http://127.0.0.1:7897"
MIN_VALID_GLB_BYTES = 1_000_000


def run_cli(args: List[str], use_proxy: bool = False) -> subprocess.CompletedProcess:
    env = os.environ.copy()
    if use_proxy:
        env["HTTPS_PROXY"] = PROXY_URL
        env["HTTP_PROXY"] = PROXY_URL
    else:
        env.pop("HTTPS_PROXY", None)
        env.pop("HTTP_PROXY", None)
        env.pop("https_proxy", None)
        env.pop("http_proxy", None)
    cmd = [sys.executable, str(HY3D_CLI), *args]
    return subprocess.run(cmd, env=env, text=True)


def check_health() -> bool:
    for use_proxy in (False, True):
        env = os.environ.copy()
        if use_proxy:
            env["HTTPS_PROXY"] = PROXY_URL
        else:
            env.pop("HTTPS_PROXY", None)
            env.pop("https_proxy", None)
        r = subprocess.run(
            [sys.executable, str(HY3D_CLI), "--health"],
            env=env, capture_output=True, text=True,
        )
        if r.returncode == 0 and '"texture_ready": true' in r.stdout:
            mode = "proxy" if use_proxy else "direct"
            print(f"🩺 Colab L4 healthy ({mode}): {r.stdout.strip()}", flush=True)
            return use_proxy
    raise RuntimeError("❌ Colab L4 unreachable or texture_ready != true (both direct & proxy failed)!")


def is_valid_glb(p: Path) -> bool:
    return p.is_file() and p.stat().st_size >= MIN_VALID_GLB_BYTES


def generate_one(it: BatchItem, seed: int, prefer_proxy: bool, max_retries: int = 3) -> bool:
    src = cutout_path_for(it.name)
    dst = glb_path_for(it.name)
    if not src.is_file():
        print(f"⏸️  Missing cutout for {it.name}: {src}", flush=True)
        return False

    OUT_HY3D.mkdir(parents=True, exist_ok=True)
    cli_args = [
        "--image", str(src),
        "--output", str(dst),
        "--octree", str(it.octree),
        "--steps", str(it.steps),
        "--max-faces", str(it.max_faces),
        "--seed", str(seed),
        "--require-texture",
    ]

    for attempt in range(1, max_retries + 1):
        # Attempt 1 uses prefer_proxy; if it fails, flip proxy mode on next attempt
        use_proxy = prefer_proxy if attempt == 1 else (not prefer_proxy if attempt == 2 else True)
        mode_str = "proxy" if use_proxy else "direct"
        t0 = time.time()
        print(
            f"\n🚀 [{it.category}] {it.name} (attempt {attempt}/{max_retries}, {mode_str}, "
            f"octree={it.octree}, steps={it.steps}, faces={it.max_faces}, seed={seed})",
            flush=True,
        )
        if dst.is_file() and not is_valid_glb(dst):
            dst.unlink(missing_ok=True)
        r = run_cli(cli_args, use_proxy=use_proxy)
        dt = time.time() - t0
        if r.returncode == 0 and is_valid_glb(dst):
            mb = dst.stat().st_size / (1024 * 1024)
            print(f"✅ DONE {it.name}: {mb:.2f} MB in {dt:.1f}s -> {dst.name}", flush=True)
            return True
        print(f"⚠️ Attempt {attempt} failed for {it.name} (rc={r.returncode}, elapsed={dt:.1f}s)", flush=True)
        if dst.is_file() and not is_valid_glb(dst):
            dst.unlink(missing_ok=True)
        if attempt < max_retries:
            wait_s = 6 * attempt
            print(f"   Retrying in {wait_s}s...", flush=True)
            time.sleep(wait_s)

    print(f"❌ FAILED after {max_retries} attempts: {it.name}", flush=True)
    return False


def main() -> int:
    ap = argparse.ArgumentParser()
    ap.add_argument("--all", action="store_true")
    ap.add_argument("--categories", nargs="*", choices=CATEGORIES, default=[])
    ap.add_argument("--only", nargs="*", default=[])
    ap.add_argument("--seed", type=int, default=42)
    ap.add_argument("--force", action="store_true", help="Regenerate even if valid >500KB GLB exists")
    ap.add_argument("--drain", action="store_true",
                    help="Keep scanning for newly prepared cutouts across selected scope until nothing runnable remains")
    args = ap.parse_args()

    if args.only:
        only_set = set(args.only)
        scope = [it for it in ITEMS if it.name in only_set]
    elif args.categories:
        cat_set = set(args.categories)
        scope = [it for it in ITEMS if it.category in cat_set]
    else:
        scope = list(ITEMS)

    prefer_proxy = check_health()
    t_start = time.time()
    succeeded: List[str] = []
    failed: List[str] = []
    skipped: List[str] = []

    while True:
        ran_any = False
        for it in scope:
            dst = glb_path_for(it.name)
            if is_valid_glb(dst) and not args.force:
                if it.name not in skipped and it.name not in succeeded:
                    print(f"⏭️  Skip valid GLB: {dst.name} ({dst.stat().st_size / (1024*1024):.2f} MB)", flush=True)
                    skipped.append(it.name)
                continue
            if not cutout_path_for(it.name).is_file():
                continue
            if it.name in failed:
                continue
            ran_any = True
            ok = generate_one(it, seed=args.seed, prefer_proxy=prefer_proxy)
            if ok:
                succeeded.append(it.name)
            else:
                failed.append(it.name)
            # One-shot force only applies once per item
            if args.force and it.name in succeeded:
                pass
            done_cnt = sum(1 for x in scope if is_valid_glb(glb_path_for(x.name)))
            rem_cnt = len(scope) - done_cnt
            avg_s = (time.time() - t_start) / max(len(succeeded), 1)
            print(
                f"📊 Progress: {done_cnt}/{len(scope)} complete "
                f"(new={len(succeeded)}, skipped={len(skipped)}, failed={len(failed)}, "
                f"remaining={rem_cnt}, avg={avg_s:.0f}s/item, est_rem={rem_cnt * avg_s / 60:.1f}m)",
                flush=True,
            )
        if not args.drain or not ran_any:
            break

    done_all = [x.name for x in scope if is_valid_glb(glb_path_for(x.name))]
    missing_cutout = [x.name for x in scope if not is_valid_glb(glb_path_for(x.name)) and not cutout_path_for(x.name).is_file()]
    summary = {
        "scope_total": len(scope),
        "valid_glbs": len(done_all),
        "newly_generated": succeeded,
        "skipped_existing": skipped,
        "failed": failed,
        "missing_cutouts": missing_cutout,
        "elapsed_min": round((time.time() - t_start) / 60.0, 2),
    }
    print("\n=== COLAB QUEUE SUMMARY ===", flush=True)
    print(json.dumps(summary, indent=2, ensure_ascii=False), flush=True)
    return 1 if failed else 0


if __name__ == "__main__":
    raise SystemExit(main())
