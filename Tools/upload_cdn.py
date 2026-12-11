#!/usr/bin/env python3
"""校验并增量同步《一裙又一裙》微信小游戏 CDN 资源（立绘/长音频 CdnManifest + ArtPacks AssetBundles + 首包资源包）。

强门禁（Fail-Closed）：
- 严格校验 `wechat-minigame/minigame/wx-game-kit/config.json` 中解压后 `launch.data.fileSize < 96 MiB`
  （微信 `readCompressedFile` 单次 Native Buffer 硬上限为 100 MiB = 104,857,600 B），超限立即非零退出熔断！
- 单一共享 CDN 前缀 `dresssort/StreamingAssets/`，同时承载首包 `*.data.bin.br`、旧立绘/BGM 与 `ArtPacks/*.bundle`。

用法：
    python3 Tools/upload_cdn.py --dry-run   # 增量预检（只读比对云端 COS + 96 MiB 门禁校验）
    python3 Tools/upload_cdn.py             # 执行增量上传并校验公网 HTTP 200 可读
"""

from __future__ import annotations

import argparse
import hashlib
import hmac
import json
import os
import re
import sys
import time
import urllib.error
import urllib.parse
import urllib.request
import uuid
from concurrent.futures import ThreadPoolExecutor, as_completed
from pathlib import Path

ROOT = Path(__file__).resolve().parents[1]
MANIFEST_CS = ROOT / "Assets/DressSort/Scripts/Platform/CdnManifest.cs"
CDN_OUT = ROOT / "Library/CdnOut/StreamingAssets"
ARTPACKS_DIR = CDN_OUT / "ArtPacks"
SHADOW_ARTPACKS_DIR = ROOT / "wechat-minigame/cdn_artpacks"
ARTCDN_SRC_DIR = ROOT / "Assets/DressSort/ArtCdn"
WX_KIT_CONFIG = ROOT / "wechat-minigame/minigame/wx-game-kit/config.json"
WX_GAME_JS = ROOT / "wechat-minigame/minigame/game.js"
WEBGL_DIR = ROOT / "wechat-minigame/webgl"
WEBGL_RAW_DATA = WEBGL_DIR / "Build/webgl.data"

# 微信 readCompressedFile 单次 Native Buffer 硬上限 100 MiB (104,857,600 B)，保留 4 MiB 安全缓冲熔断线
MAX_DATA_FILE_SIZE_BYTES = 96 * 1024 * 1024  # 100,663,296 B

AUTH = Path.home() / ".config/.cloudbase/auth.json"
ENV_ID = "rosa-env-d7grf78r5dbd37323"
REGION = "ap-shanghai"
BUCKET = "726f-rosa-env-d7grf78r5dbd37323-1414200063"
COS_PREFIX = "dresssort/StreamingAssets/"
PUBLIC_BASE = f"https://{BUCKET}.tcb.qcloud.la/{COS_PREFIX}"

DIRECT_DOMAINS = (
    ".myqcloud.com",
    ".qcloud.la",
    ".qcloud.com",
    ".tencent.com",
    ".tencentcloudapi.com",
)
_DIRECT_OPENER = urllib.request.build_opener(urllib.request.ProxyHandler({}))


def open_url(req: urllib.request.Request, timeout: float):
    host = (urllib.parse.urlparse(req.full_url).hostname or "").lower()
    if any(host == d.lstrip(".") or host.endswith(d) for d in DIRECT_DOMAINS):
        return _DIRECT_OPENER.open(req, timeout=timeout)
    return urllib.request.urlopen(req, timeout=timeout)


def mac_hash() -> str:
    node = uuid.getnode()
    mac = ":".join(f"{(node >> shift) & 0xFF:02x}" for shift in range(40, -1, -8))
    return hashlib.md5(mac.encode()).hexdigest()


def refresh_cred(cred: dict) -> dict:
    body = {
        "tmpSecretId": cred["tmpSecretId"],
        "tmpSecretKey": cred["tmpSecretKey"],
        "tmpToken": cred["tmpToken"],
        "tmpExpired": cred["tmpExpired"],
        "expired": cred["expired"],
        "authTime": cred["authTime"],
        "refreshToken": cred["refreshToken"],
        "uin": cred["uin"],
        "hash": mac_hash(),
        "envId": ENV_ID,
    }
    req = urllib.request.Request(
        "https://iaas.cloud.tencent.com/tcb_refresh",
        data=json.dumps(body).encode(),
        headers={"Content-Type": "application/json"},
        method="POST",
    )
    with open_url(req, timeout=20) as resp:
        payload = json.loads(resp.read().decode())
    if payload.get("code") not in (0, None) or not payload.get("data"):
        raise SystemExit("CloudBase 临时凭证刷新失败，请先重新登录 CloudBase")
    merged = dict(cred)
    merged.update(payload["data"])
    return merged


def load_permanent_secret() -> dict | None:
    """兼容工作室共用永久 COS 密钥文件（Tools/.cdn_secret、../code_2/tools/.cdn_secret、../xiaochu2/scripts/.cdn_secret）。"""
    env = dict(os.environ)
    candidates = [
        ROOT / "Tools/.cdn_secret",
        ROOT.parent / "code_2/tools/.cdn_secret",
        ROOT.parent / "xiaochu2/scripts/.cdn_secret",
    ]
    for f in candidates:
        if f.is_file():
            for line in f.read_text(encoding="utf-8").splitlines():
                m = re.match(r"^\s*([A-Z0-9_]+)\s*=\s*(.+?)\s*$", line)
                if m and m.group(1) not in env:
                    env[m.group(1)] = m.group(2).strip().strip("'\"")
            break
    sid = env.get("TENCENTCLOUD_SECRET_ID", "").strip()
    skey = env.get("TENCENTCLOUD_SECRET_KEY", "").strip()
    if sid and skey:
        return {"tmpSecretId": sid, "tmpSecretKey": skey, "tmpToken": ""}
    return None


def load_auth() -> dict:
    # 优先使用长期 COS 密钥（与 code_2 / xiaochu2 共用同一个 CloudBase 桶，永不过期）
    perm = load_permanent_secret()
    if perm is not None:
        return perm
    if not AUTH.is_file():
        raise SystemExit(f"找不到 CloudBase 登录凭证或 .cdn_secret: {AUTH}")
    data = json.loads(AUTH.read_text(encoding="utf-8"))
    cred = data["credential"]
    now = int(time.time() * 1000)
    if cred.get("tmpExpired", 0) - now < 5 * 60 * 1000:
        cred = refresh_cred(cred)
        data["credential"] = cred
        tmp = AUTH.with_suffix(".json.tmp")
        tmp.write_text(json.dumps(data, ensure_ascii=False, indent=2) + "\n", encoding="utf-8")
        os.replace(tmp, AUTH)
    return cred


def sign_cos(secret_id: str, secret_key: str, method: str, uri: str, headers: dict) -> str:
    now = int(time.time())
    key_time = f"{now};{now + 3600}"
    sign_key = hmac.new(secret_key.encode(), key_time.encode(), hashlib.sha1).hexdigest()
    items = [f"{k}={urllib.parse.quote(str(headers[k]), safe='-_.~')}" for k in sorted(headers)]
    header_list = ";".join(sorted(headers))
    http_string = f"{method.lower()}\n{uri}\n\n{'&'.join(items)}\n"
    hashed = hashlib.sha1(http_string.encode()).hexdigest()
    string_to_sign = f"sha1\n{key_time}\n{hashed}\n"
    signature = hmac.new(sign_key.encode(), string_to_sign.encode(), hashlib.sha1).hexdigest()
    return (
        "q-sign-algorithm=sha1"
        f"&q-ak={secret_id}"
        f"&q-sign-time={key_time}"
        f"&q-key-time={key_time}"
        f"&q-header-list={header_list}"
        "&q-url-param-list="
        f"&q-signature={signature}"
    )


def cos_request(
    method: str,
    key: str,
    cred: dict,
    body: bytes | None = None,
    content_type: str | None = None,
    cache_control: str | None = None,
):
    host = f"{BUCKET}.cos.{REGION}.myqcloud.com"
    uri = "/" + urllib.parse.quote(key, safe="/")
    headers = {"host": host}
    if cred.get("tmpToken"):
        headers["x-cos-security-token"] = cred["tmpToken"]
    if body is not None:
        headers["content-length"] = str(len(body))
        headers["content-type"] = content_type or "application/octet-stream"
    if cache_control:
        headers["cache-control"] = cache_control
    auth = sign_cos(cred["tmpSecretId"], cred["tmpSecretKey"], method, uri, headers)
    req_headers = {
        "Host": host,
        "Authorization": auth,
    }
    if cred.get("tmpToken"):
        req_headers["x-cos-security-token"] = cred["tmpToken"]
    if body is not None:
        req_headers["Content-Length"] = headers["content-length"]
        req_headers["Content-Type"] = headers["content-type"]
    if cache_control:
        req_headers["Cache-Control"] = cache_control
    req = urllib.request.Request(f"https://{host}{uri}", data=body, headers=req_headers, method=method)
    try:
        with open_url(req, timeout=120) as resp:
            resp.read()
            return resp.status, resp.headers
    except urllib.error.HTTPError as err:
        return err.code, err.read().decode(errors="replace")


def check_data_size_gate() -> tuple[bool, int | None, str]:
    """Fail-closed 校验解压后 launch.data.fileSize < 96 MiB (100,663,296 B)。"""
    if WX_KIT_CONFIG.is_file():
        try:
            cfg = json.loads(WX_KIT_CONFIG.read_text(encoding="utf-8"))
            file_size = cfg.get("launch", {}).get("data", {}).get("fileSize")
            if not isinstance(file_size, int) or file_size <= 0:
                return False, None, f"无法解析 {WX_KIT_CONFIG} 中的 launch.data.fileSize（fail-closed 拦截）"
        except Exception as exc:
            return False, None, f"读取 {WX_KIT_CONFIG} 失败: {exc}（fail-closed 拦截）"
        if file_size >= MAX_DATA_FILE_SIZE_BYTES:
            mib = file_size / (1024 * 1024)
            return (
                False,
                file_size,
                f"launch.data.fileSize = {file_size:,} B ({mib:.2f} MiB) >= 96.00 MiB ({MAX_DATA_FILE_SIZE_BYTES:,} B)！"
                "微信 readCompressedFile 硬上限 100 MiB，继续上传必在真机报 native buffer exceed size limit！",
            )
        return True, file_size, "wx-game-kit/config.json"

    if WEBGL_RAW_DATA.is_file():
        file_size = WEBGL_RAW_DATA.stat().st_size
        if file_size >= MAX_DATA_FILE_SIZE_BYTES:
            mib = file_size / (1024 * 1024)
            return (
                False,
                file_size,
                f"webgl.data = {file_size:,} B ({mib:.2f} MiB) >= 96.00 MiB ({MAX_DATA_FILE_SIZE_BYTES:,} B)！",
            )
        return True, file_size, "webgl/Build/webgl.data"

    return True, None, "no-export"


def parse_manifest_rels() -> list[str]:
    text = MANIFEST_CS.read_text(encoding="utf-8")
    return [m.group(2) for m in re.finditer(r'\{\s*"([^"]+)"\s*,\s*"([^"]+)"\s*\}', text)]


def resolve_artpacks_dir() -> Path | None:
    """自动选择最新的有效 ArtPacks 产物目录（兼容主仓 Library/CdnOut 与影子导出回传 wechat-minigame/cdn_artpacks）。"""
    candidates: list[tuple[float, Path]] = []
    for d in (ARTPACKS_DIR, SHADOW_ARTPACKS_DIR):
        if not d.is_dir():
            continue
        manifest = d / "ArtPackManifest.json"
        bundles = list(d.glob("*.bundle"))
        if bundles or manifest.is_file():
            mtime = manifest.stat().st_mtime if manifest.is_file() else max(b.stat().st_mtime for b in bundles)
            # 优先有真实 bundle 的目录；同有 bundle 时取更新的那个
            score = (1e12 if bundles else 0.0) + mtime
            candidates.append((score, d))
    if not candidates:
        return None
    candidates.sort(key=lambda x: x[0], reverse=True)
    return candidates[0][1]


def collect_local_artpacks() -> tuple[list[Path], Path | None, Path | None]:
    """扫描最新 ArtPacks 目录下的 *.bundle 和 ArtPackManifest.json。"""
    active_dir = resolve_artpacks_dir()
    if active_dir is None:
        return [], None, None
    bundles = sorted(p for p in active_dir.glob("*.bundle") if p.is_file())
    manifest = active_dir / "ArtPackManifest.json"
    return bundles, (manifest if manifest.is_file() else None), active_dir


def has_artcdn_source_assets() -> bool:
    if not ARTCDN_SRC_DIR.is_dir():
        return False
    for p in ARTCDN_SRC_DIR.rglob("*"):
        if p.is_file() and p.suffix.lower() in (".fbx", ".png", ".jpg"):
            return True
    return False


def detect_wx_cdn_bundle() -> Path | None:
    """若导出包采用 CDN 加载首包资源（loadFromSubpackage == false），返回待上传的首包路径。"""
    if WX_KIT_CONFIG.is_file():
        cfg = json.loads(WX_KIT_CONFIG.read_text(encoding="utf-8"))
        launch_data = cfg.get("launch", {}).get("data", {})
        subpkg = launch_data.get(
            "loadFromSubpackage",
            cfg.get("loadDataPackageFromSubpackage", cfg.get("loadDataFromSubpackage")),
        )
        if subpkg is True or str(subpkg).lower() == "true":
            return None
        md5 = launch_data.get("fileMD5") or cfg.get("dataFileMd5") or cfg.get("DATA_FILE_MD5")
        if md5 and WEBGL_DIR.is_dir():
            for cand in WEBGL_DIR.glob(f"{md5}*"):
                if cand.is_file():
                    return cand
    if WX_GAME_JS.is_file():
        js = WX_GAME_JS.read_text(encoding="utf-8")
        if re.search(r"loadDataPackageFromSubpackage\s*:\s*true", js):
            return None
        m = re.search(r"DATA_FILE_MD5\s*:\s*['\"]([^'\"]+)['\"]", js)
        if m and WEBGL_DIR.is_dir():
            md5 = m.group(1)
            for cand in WEBGL_DIR.glob(f"{md5}*"):
                if cand.is_file():
                    return cand
    return None


def verify_public_prefix(rel: str, expected_prefix: bytes) -> bool:
    req = urllib.request.Request(PUBLIC_BASE + rel, method="GET")
    req.add_header("Range", f"bytes=0-{max(0, len(expected_prefix) - 1)}")
    with open_url(req, timeout=30) as resp:
        got = resp.read(len(expected_prefix))
    return got == expected_prefix


def main() -> int:
    ap = argparse.ArgumentParser()
    ap.add_argument("--dry-run", action="store_true", help="仅预检云端缺失或大小不一致的文件，并执行 96 MiB 门禁校验")
    args = ap.parse_args()

    # 1. Fail-Closed 96 MiB 首包解压体积门禁（无论 dry-run 还是正式上传均强制执行）
    gate_ok, data_size, gate_info = check_data_size_gate()
    if not gate_ok:
        print(f"!! [FATAL 96MiB 门禁拦截] {gate_info}", file=sys.stderr)
        print("!! 请先将大型头模/高定裙贴图/章节场景拆入 Assets/DressSort/ArtPacks/ 走 CDN，再重新导出。", file=sys.stderr)
        return 2
    if data_size is not None:
        mib = data_size / (1024 * 1024)
        spare = (MAX_DATA_FILE_SIZE_BYTES - data_size) / (1024 * 1024)
        print(f"[首包门禁 PASS] {gate_info}: launch.data.fileSize = {data_size:,} B ({mib:.2f} MiB / 96.00 MiB，安全余量 {spare:.2f} MiB)")
    else:
        print("[首包门禁] 尚未生成 wechat-minigame 导出目录，导出后将自动校验 < 96 MiB")

    cred = load_auth()
    rels = parse_manifest_rels()
    print(f"[CDN 预检] CdnManifest 条目数: {len(rels)} (共享远端前缀: {COS_PREFIX})")

    missing_manifest: list[str] = []

    def check_one(rel: str) -> tuple[str, int]:
        code, _ = cos_request("HEAD", COS_PREFIX + rel, cred)
        return rel, code

    with ThreadPoolExecutor(max_workers=12) as pool:
        futs = [pool.submit(check_one, rel) for rel in rels]
        for f in as_completed(futs):
            rel, code = f.result()
            if code != 200:
                missing_manifest.append(rel)

    # 2. 检查 ArtPacks/*.bundle + ArtPackManifest.json（共享前缀下 ArtPacks/）
    artpack_bundles, artpack_manifest, artpack_dir = collect_local_artpacks()
    if has_artcdn_source_assets() and not artpack_bundles:
        print(
            "!! [FATAL ArtPacks 门禁拦截] 检测到 Assets/DressSort/ArtCdn/ 已有 Phase 1 资产，但本地未找到任何已构建的 *.bundle！\n"
            "!! 请先运行 ArtPackBuilder.BuildAllArtPacks()（或重新执行 WxMiniGameMenu.ConvertNow 影子导出）再同步 CDN！",
            file=sys.stderr,
        )
        return 3
    missing_artpacks: list[Path] = []
    manifest_dirty = False
    if artpack_bundles or artpack_manifest is not None:
        rel_dir = artpack_dir.relative_to(ROOT) if artpack_dir is not None else Path("ArtPacks")
        print(f"[CDN 预检] 本地 ArtPacks ({rel_dir}): {len(artpack_bundles)} 个 .bundle" + (" + ArtPackManifest.json" if artpack_manifest else ""))

        def check_artpack(path: Path) -> tuple[Path, bool]:
            rel = f"ArtPacks/{path.name}"
            code, headers = cos_request("HEAD", COS_PREFIX + rel, cred)
            remote_size = int(headers.get("Content-Length", "0")) if code == 200 else -1
            return path, (code == 200 and remote_size == path.stat().st_size)

        if artpack_bundles:
            with ThreadPoolExecutor(max_workers=12) as pool:
                for p, ok in pool.map(check_artpack, artpack_bundles):
                    if not ok:
                        missing_artpacks.append(p)
                        print(f"[CDN 预检] ArtPack 待上传: ArtPacks/{p.name} ({p.stat().st_size / 1024:.1f} KB)")

        if artpack_manifest is not None:
            local_md5 = hashlib.md5(artpack_manifest.read_bytes()).hexdigest()
            code, headers = cos_request("HEAD", COS_PREFIX + "ArtPacks/ArtPackManifest.json", cred)
            remote_etag = (headers.get("ETag", "") if code == 200 else "").strip('"').lower()
            if code != 200 or remote_etag != local_md5:
                manifest_dirty = True
                print(f"[CDN 预检] ArtPackManifest.json 待更新 (local md5={local_md5[:8]})")
            else:
                print(f"[CDN 预检] ArtPackManifest.json 已同步 (md5={local_md5[:8]})")
    else:
        print("[CDN 预检] 本地尚无 ArtPacks/*.bundle（Phase 0 首包模式，跳过分包上传）")

    # 3. 检查微信首包 data.bin.br
    bundle = detect_wx_cdn_bundle()
    bundle_remote_names: list[str] = []
    if bundle is not None:
        bundle_remote_names.append(bundle.name)
        # WXGameKit V3 通用模板规范可能按 <MD5>.data.bin 或 <MD5>.data.bin.br 拉取首包，双名同步确保 0 404
        if bundle.name.endswith(".data.bin.br"):
            bundle_remote_names.append(bundle.name[:-3])
    missing_bundle_names: list[str] = []
    if bundle is not None:
        for rname in bundle_remote_names:
            code, headers = cos_request("HEAD", COS_PREFIX + rname, cred)
            remote_size = int(headers.get("Content-Length", "0")) if code == 200 else -1
            if code != 200 or remote_size != bundle.stat().st_size:
                missing_bundle_names.append(rname)
                print(f"[CDN 预检] 微信首包资源待上传: {rname} ({bundle.stat().st_size / 1024 / 1024:.2f} MB)")
            else:
                print(f"[CDN 预检] 微信首包资源已在云端: {rname} ({remote_size / 1024 / 1024:.2f} MB)")
    else:
        if WX_KIT_CONFIG.is_file() or WX_GAME_JS.is_file():
            print("[CDN 预检] 微信首包资源采用「小游戏分包内加载 (data-package)」，无需额外传首包至 CDN")
        else:
            print("[CDN 预检] 尚未生成 wechat-minigame 导出目录，打包后将复检首包模式")

    total_pending = (
        len(missing_manifest)
        + len(missing_artpacks)
        + (1 if manifest_dirty else 0)
        + len(missing_bundle_names)
    )
    print(
        f"[CDN 预检结果] CdnManifest 通过: {len(rels) - len(missing_manifest)}/{len(rels)}，"
        f"ArtPacks 待传: {len(missing_artpacks) + (1 if manifest_dirty else 0)}，"
        f"首包待传: {len(missing_bundle_names)}，总计新增/更新: {total_pending}"
    )

    if args.dry_run or total_pending == 0:
        return 0

    # 4. 上传 CdnManifest 缺失文件
    if missing_manifest:
        if not CDN_OUT.is_dir():
            print("[CDN 同步] 正在生成本地 CdnOut 产物...")
            os.system(f'"{sys.executable}" "{ROOT / "Tools/cdn_build.py"}"')
        for rel in sorted(missing_manifest):
            local_file = CDN_OUT / rel
            if not local_file.is_file():
                print(f"!! 找不到本地待传文件: {local_file}", file=sys.stderr)
                return 1
            ctype = "audio/mpeg" if rel.endswith(".mp3") else "image/png"
            data = local_file.read_bytes()
            code, detail = cos_request("PUT", COS_PREFIX + rel, cred, data, ctype)
            if code not in (200, 201):
                print(f"!! 上传失败 {rel}: {code} {str(detail)[:160]}", file=sys.stderr)
                return 1
            print(f"[CDN 已上传] {PUBLIC_BASE}{rel} ({len(data) // 1024} KB)")

    # 5. 先传全部 ArtPacks/*.bundle（内容寻址强缓存），全部校验通过后再原子更新 ArtPackManifest.json
    for p in missing_artpacks:
        rel = f"ArtPacks/{p.name}"
        data = p.read_bytes()
        code, detail = cos_request(
            "PUT",
            COS_PREFIX + rel,
            cred,
            data,
            "application/octet-stream",
            cache_control="public, max-age=31536000, immutable",
        )
        if code not in (200, 201):
            print(f"!! ArtPack 上传失败 ({rel}): {code} {str(detail)[:160]}", file=sys.stderr)
            return 1
        if not verify_public_prefix(rel, data[:16]):
            print(f"!! ArtPack 公网字节校验不一致 ({rel})", file=sys.stderr)
            return 1
        print(f"[CDN 已上传并校验通过] {PUBLIC_BASE}{rel} ({len(data) / 1024:.1f} KB)")

    if manifest_dirty and artpack_manifest is not None:
        rel = "ArtPacks/ArtPackManifest.json"
        data = artpack_manifest.read_bytes()
        code, detail = cos_request(
            "PUT",
            COS_PREFIX + rel,
            cred,
            data,
            "application/json; charset=utf-8",
            cache_control="no-cache",
        )
        if code not in (200, 201):
            print(f"!! ArtPackManifest.json 上传失败: {code} {str(detail)[:160]}", file=sys.stderr)
            return 1
        if not verify_public_prefix(rel, data[:16]):
            print("!! ArtPackManifest.json 公网字节校验不一致", file=sys.stderr)
            return 1
        print(f"[CDN 已上传并校验通过] {PUBLIC_BASE}{rel} ({len(data)} B)")

    # 6. 上传微信首包 data.bin.br
    if missing_bundle_names and bundle is not None:
        data = bundle.read_bytes()
        for rname in missing_bundle_names:
            print(f"[CDN 同步] 正在上传首包 {rname} ({len(data) / 1024 / 1024:.2f} MB)...")
            code, detail = cos_request("PUT", COS_PREFIX + rname, cred, data, "application/octet-stream")
            if code not in (200, 201):
                print(f"!! 首包上传失败 ({rname}): {code} {str(detail)[:160]}", file=sys.stderr)
                return 1
            if not verify_public_prefix(rname, data[:16]):
                print(f"!! 公网首包字节校验不一致 ({rname})", file=sys.stderr)
                return 1
            print(f"[CDN 已上传并校验通过] {PUBLIC_BASE}{rname}")

    return 0


if __name__ == "__main__":
    sys.exit(main())
