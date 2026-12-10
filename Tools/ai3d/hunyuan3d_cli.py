#!/usr/bin/env python3
"""零依赖本机 CLI：远程调用免费 Colab 混元 3D (Hunyuan3D-2 / 2mini) 工作站，并可一键串联本机 Blender 5.2.1 生成 B1(FBX) + B2(32向转盘)。

1. 首次绑定 Colab 隧道地址（只需执行一次，保存在 ~/.config/hunyuan3d/endpoint.json）：
   python3 tools/ai3d/hunyuan3d_cli.py \
     --save-endpoint "https://xxxx.trycloudflare.com" --token "<TOKEN>"

2. 单图生成带贴图 3D 模型（.glb）：
   python3 tools/ai3d/hunyuan3d_cli.py \
     --image Assets/Mori/ForestSlice/Resources/ForestArt/truck_active.png \
     --output tools/ai3d/out/truck_t1_raw.glb

3. 生成 .glb 后直接自动调用本机 Blender 5.2.1 产出 B1 实时 FBX + B2 32向漫画转盘（一步到位！）：
   python3 tools/ai3d/hunyuan3d_cli.py \
     --image Assets/Mori/ForestSlice/Resources/ForestArt/truck_active.png \
     --output tools/ai3d/out/truck_t1_raw.glb \
     --auto-blender --tier 1
"""
from __future__ import annotations

import argparse
import base64
import json
import os
import subprocess
import sys
import time
import urllib.error
import urllib.request
from pathlib import Path

CFG_FILE = Path.home() / ".config" / "hunyuan3d" / "endpoint.json"
DEFAULT_BLENDER = "/Applications/Blender.app/Contents/MacOS/Blender"


class Hy3DError(RuntimeError):
    pass


def load_endpoint(explicit_url: str | None, explicit_token: str | None) -> tuple[str, str]:
    url = (explicit_url or os.environ.get("HY3D_ENDPOINT") or "").strip()
    token = (explicit_token or os.environ.get("HY3D_TOKEN") or "").strip()
    if (not url or not token) and CFG_FILE.is_file():
        saved = json.loads(CFG_FILE.read_text(encoding="utf-8"))
        url = url or saved.get("endpoint", "").strip()
        token = token or saved.get("token", "").strip()
    if not url or not token:
        raise Hy3DError(
            "缺少 Colab HY3D_ENDPOINT 或 HY3D_TOKEN。\n"
            "请先在 Google Colab 运行 tools/ai3d/colab_hunyuan3d.ipynb，然后执行：\n"
            "  python3 tools/ai3d/hunyuan3d_cli.py --save-endpoint https://xxxx.trycloudflare.com --token <TOKEN>"
        )
    return url.rstrip("/"), token


def _opener() -> urllib.request.OpenerDirector:
    proxy = os.environ.get("HTTPS_PROXY") or os.environ.get("https_proxy") or os.environ.get("HTTP_PROXY")
    if proxy:
        return urllib.request.build_opener(urllib.request.ProxyHandler({"http": proxy, "https": proxy}))
    return urllib.request.build_opener()


def api_json(method: str, url: str, token: str, payload: dict | None = None, timeout: int = 90) -> dict:
    data = None if payload is None else json.dumps(payload).encode("utf-8")
    headers = {
        "Authorization": f"Bearer {token}",
        "Accept": "application/json",
        "Connection": "close",
        "User-Agent": "mori-rosa-hy3d-cli/1.0",
    }
    if data is not None:
        headers["Content-Type"] = "application/json"
    req = urllib.request.Request(url, data=data, headers=headers, method=method)
    last_err = None
    for attempt in range(4):
        try:
            with _opener().open(req, timeout=timeout) as resp:
                return json.loads(resp.read().decode("utf-8"))
        except urllib.error.HTTPError as e:
            if e.code in (502, 503, 504, 524) and attempt < 3:
                time.sleep(2 * (attempt + 1))
                continue
            detail = e.read().decode("utf-8", errors="replace")[:800]
            raise Hy3DError(f"HTTP {e.code}: {detail}") from e
        except Exception as e:
            last_err = e
            if attempt < 3:
                time.sleep(2 * (attempt + 1))
                continue
    raise Hy3DError(f"网络请求失败（若需代理请设置 HTTPS_PROXY）: {last_err}") from last_err


def download_file(url: str, token: str, dest: Path, timeout: int = 300) -> int:
    dest.parent.mkdir(parents=True, exist_ok=True)
    tmp = dest.with_suffix(dest.suffix + ".part")
    req = urllib.request.Request(
        url,
        headers={"Authorization": f"Bearer {token}", "User-Agent": "mori-rosa-hy3d-cli/1.0"},
        method="GET",
    )
    with _opener().open(req, timeout=timeout) as resp, tmp.open("wb") as f:
        while True:
            chunk = resp.read(1024 * 256)
            if not chunk:
                break
            f.write(chunk)
    size = tmp.stat().st_size
    if size < 512:
        tmp.unlink(missing_ok=True)
        raise Hy3DError(f"下载的 GLB 文件异常（{size} bytes）")
    tmp.replace(dest)
    return size


def prepare_upload_bytes(src: Path, max_dim: int = 512) -> tuple[bytes, str]:
    """将大图无损缩放到 512px 优化 PNG（对齐 Hunyuan3D-2 原生 518px 输入，体积直降 6x，防隧道大包断连）。"""
    raw = src.read_bytes()
    if len(raw) <= 140 * 1024:
        return raw, src.suffix.lower() or ".png"
    try:
        import io
        from PIL import Image
        im = Image.open(io.BytesIO(raw))
        if max(im.size) > max_dim:
            im.thumbnail((max_dim, max_dim), Image.LANCZOS)
        buf = io.BytesIO()
        im.save(buf, format="PNG", optimize=True, compress_level=9)
        shrunk = buf.getvalue()
        if len(shrunk) < len(raw):
            return shrunk, ".png"
    except Exception:
        pass
    return raw, src.suffix.lower() or ".png"


def main() -> int:
    ap = argparse.ArgumentParser(description="调用免费 Colab Hunyuan3D 工作站生成 3D 资产")
    ap.add_argument("--endpoint", help="Colab 隧道地址")
    ap.add_argument("--token", help="Colab 打印的 HY3D_TOKEN")
    ap.add_argument("--save-endpoint", help="保存端点到 ~/.config/hunyuan3d/endpoint.json 并探活")
    ap.add_argument("--health", action="store_true", help="检查 Colab 服务状态")
    ap.add_argument("--image", default="", help="输入 2D 参考图路径（推荐透明 PNG，如 truck_active.png）")
    ap.add_argument("--output", "-o", default="tools/ai3d/out/truck_t1_raw.glb", help="输出 .glb 路径")
    ap.add_argument("--steps", type=int, default=30, help="几何扩散步数（默认 30，Turbo 可 10）")
    ap.add_argument("--octree", type=int, default=256, help="几何八叉树分辨率（T4 推荐 256，L4/A100 可 320）")
    ap.add_argument("--max-faces", type=int, default=25000, help="贴图烘焙前精简面数（省显存提速）")
    ap.add_argument("--seed", type=int, default=42)
    ap.add_argument("--no-texture", action="store_true", help="仅生成白模几何，跳过贴图阶段")
    ap.add_argument("--require-texture", action="store_true", help="若远端回退为无贴图白模则直接报错中止（防 T4 静默产白模）")
    ap.add_argument("--resume", default="", help="传入已有 job_id 继续轮询下载")
    ap.add_argument("--poll-interval", type=int, default=6)
    ap.add_argument("--timeout", type=int, default=1200)
    ap.add_argument("--auto-blender", action="store_true", help="下载完成后自动调用本机 Blender 5.2 生成 B1 FBX + B2 32向转盘")
    ap.add_argument("--tier", type=int, default=1, help="战车阶位 (1/2/3)，供 --auto-blender 命名资产")
    ap.add_argument("--yaw-offset", type=float, default=180.0, help="传给 Blender 的车头朝向修正角（度，Hunyuan3D 默认需转 180° 对齐 +Z）")
    ap.add_argument("--blender", default=DEFAULT_BLENDER, help="本机 Blender 可执行路径")
    args = ap.parse_args()

    try:
        if args.save_endpoint:
            if not args.token:
                raise Hy3DError("--save-endpoint 需要同时传入 --token")
            CFG_FILE.parent.mkdir(parents=True, exist_ok=True)
            CFG_FILE.write_text(
                json.dumps({"endpoint": args.save_endpoint.strip().rstrip("/"), "token": args.token.strip()}, indent=2),
                encoding="utf-8",
            )
            os.chmod(CFG_FILE, 0o600)
            print(f"已保存端点配置 -> {CFG_FILE}")
            info = api_json("GET", f"{args.save_endpoint.strip().rstrip('/')}/v1/health", args.token.strip())
            print("远端健康检查通过:", json.dumps(info, ensure_ascii=False))
            return 0

        endpoint, token = load_endpoint(args.endpoint, args.token)
        if args.health:
            print(json.dumps(api_json("GET", f"{endpoint}/v1/health", token), ensure_ascii=False, indent=2))
            return 0

        if args.resume:
            jid = args.resume
            print(f"继续轮询任务 {jid} ...")
        else:
            if not args.image:
                raise Hy3DError("请传入 --image <参考图路径>")
            src = Path(args.image).expanduser().resolve()
            if not src.is_file():
                raise Hy3DError(f"参考图不存在: {src}")
            img_bytes, img_ext = prepare_upload_bytes(src, max_dim=512)
            payload = {
                "image_b64": base64.b64encode(img_bytes).decode("ascii"),
                "image_ext": img_ext,
                "steps": args.steps,
                "octree_resolution": args.octree,
                "max_faces": args.max_faces,
                "seed": args.seed,
                "with_texture": not args.no_texture,
            }
            print(f"📤 上传参考图 {src.name} ({len(img_bytes) // 1024} KB) 到 Colab Hunyuan3D 工作站（texture={not args.no_texture}, octree={args.octree}）...")
            res = api_json("POST", f"{endpoint}/v1/jobs", token, payload=payload, timeout=120)
            jid = res["job_id"]
            print(f"🚀 已提交任务 job_id={jid}，开始轮询进度...")

        t0 = time.time()
        last_detail = ""
        while True:
            if time.time() - t0 > args.timeout:
                raise Hy3DError(f"任务 {jid} 超时（可稍后用 --resume {jid} 继续下载）")
            st = api_json("GET", f"{endpoint}/v1/jobs/{jid}", token, timeout=60)
            state = st.get("state", "unknown")
            detail = st.get("detail", "")
            if detail != last_detail:
                print(f"  [{int(time.time() - t0):3d}s] state={state} | {detail}")
                last_detail = detail
            if state == "success":
                if st.get("warning"):
                    print(f"⚠️ 远端提示: {st['warning']}")
                    if args.require_texture:
                        raise Hy3DError(
                            "远端贴图烘焙阶段未完成并回退为白模（常见原因：Colab 选了免费 T4 15GB 显存/12.7GB 内存不足）。\n"
                            "请在 Colab 右上角 Runtime -> Change runtime type 切换为 L4 (22.5GB VRAM / 53GB RAM) 后重跑！"
                        )
                print(f"✅ 3D 生成完成！总耗时 {st.get('elapsed_sec', '?')}s")
                break
            if state == "failed":
                raise Hy3DError(f"远端推理失败:\n{st.get('error', 'unknown error')}")
            time.sleep(args.poll_interval)

        out_path = Path(args.output).expanduser().resolve()
        nbytes = download_file(f"{endpoint}/v1/jobs/{jid}/result", token, out_path)
        print(f"💾 已下载 3D 模型 -> {out_path} ({nbytes / 1024:.1f} KB)")

        if args.auto_blender:
            script = Path(__file__).resolve().parent / "process_truck_3d_poc.py"
            cmd = [
                args.blender,
                "--background",
                "--python", str(script),
                "--",
                "--input", str(out_path),
                "--tier", str(args.tier),
                "--yaw-offset", str(args.yaw_offset),
            ]
            print("🎬 自动启动本机 Blender 5.2.1 产出 B1(FBX) + B2(32向转盘)...")
            subprocess.run(cmd, check=True)
        return 0
    except Hy3DError as e:
        print(f"❌ {e}", file=sys.stderr)
        return 1


if __name__ == "__main__":
    raise SystemExit(main())
