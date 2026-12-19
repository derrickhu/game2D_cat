#!/usr/bin/env python3
"""校验并增量同步《一裙又一裙》微信小游戏 CDN 资源（长音频 CdnManifest + ArtPacks AssetBundles + 首包资源包）。

强门禁（Fail-Closed）：
- 严格校验 `wechat-minigame/minigame/wx-game-kit/config.json` 中解压后 `launch.data.fileSize < 96 MiB`
  （微信 `readCompressedFile` 单次 Native Buffer 硬上限为 100 MiB = 104,857,600 B），超限立即非零退出熔断！
- 单一共享 CDN 前缀 `dresssort/StreamingAssets/`，同时承载首包 `*.data.bin.br`、BGM 与 `ArtPacks/*.bundle`。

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
# 旧客户端仍读取 ArtPackManifest.json，保留其分包索引。新旧版本共用同一批按内容命名的模型文件。
REMOTE_MANIFEST = "ArtPacks/ArtPackManifest.v3.json"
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
    pairs = re.findall(r'\{\s*"([^"]+)"\s*,\s*"([^"]+)"\s*\}', text)
    tracks = {f"Audio/bgm_{key}" for key in ("lobby", "play", "event")}
    if set(key for key, _ in pairs) != tracks or len(pairs) != len(tracks):
        raise ValueError("CdnManifest 应只包含当前三首背景音乐")
    for key, rel in pairs:
        if not re.fullmatch(re.escape(key) + r"_[a-f0-9]{32}\.mp3", rel):
            raise ValueError(f"散文件与音乐名不匹配 {key}")
    return [rel for _, rel in pairs]


def validate_artpacks(directory: Path) -> list[Path]:
    """只允许本次构建索引内、内容匹配且仍有来源的穿戴资源。"""
    doc = json.loads((directory / "ArtPackManifest.json").read_text(encoding="utf-8"))
    if doc.get("version") != 3 or doc.get("baseUrl") != PUBLIC_BASE + "ArtPacks/":
        raise ValueError("分包清单版本或 CDN 路径与当前客户端不匹配")
    files, assets = set(), set()
    ids = set()
    for entry in doc["packs"]:
        pack_id = entry["id"]
        # The long hairstyle retains its original model/save ID after moving to Heads.
        head = pack_id == "hair_milktea_long" or re.fullmatch(r"head_[a-z0-9_]+", pack_id)
        if pack_id in ids or not (head or re.fullmatch(r"atelier_\d+|wings_wave2(?:_[ab])?|dresses_wave2", pack_id)):
            raise ValueError(f"重复或已停用的分包 {pack_id}")
        if head:
            base = f"Assets/DressSort/ArtCdn/Heads/{pack_id}/{pack_id}"
            if set(entry["assets"]) != {base + suffix for suffix in (".fbx", "_albedo.png", "_expr.png")}:
                raise ValueError(f"发型分包必须含对应的模型、贴图和表情 {pack_id}")
        ids.add(pack_id)
        digest = entry["md5"]
        if not re.fullmatch("[a-f0-9]{32}", digest) or entry["file"] != f"{pack_id}_{digest}.bundle":
            raise ValueError(f"无效的分包名 {pack_id}")
        f = directory / entry["file"]
        if f.stat().st_size != entry["bytes"] or hashlib.md5(f.read_bytes()).hexdigest() != digest:
            raise ValueError(f"分包内容与索引不一致 {f.name}")
        files.add(f)
        if not entry["assets"]:
            raise ValueError(f"空分包 {pack_id}")
        for source in entry["assets"]:
            if source in assets or not re.fullmatch(
                r"Assets/DressSort/ArtCdn/(Heads|Wings|Dresses)/[a-zA-Z0-9_]+/[a-z0-9_]+(?:\.fbx|_albedo\.png|_expr\.png)", source
            ) or not (ROOT / source).is_file():
                raise ValueError(f"重复、缺失或已停用的资源 {source}")
            assets.add(source)
    if not files or files != set(directory.glob("*.bundle")):
        raise ValueError("分包目录为空或有未登记文件，请重新导出")
    expected = {p.relative_to(ROOT).as_posix() for folder in ("Heads", "Wings", "Dresses")
                for p in (ARTCDN_SRC_DIR / folder).rglob("*") if p.suffix.lower() in (".fbx", ".png")}
    if assets != expected:
        raise ValueError(f"清单与在用穿戴源文件不一致 {sorted(assets ^ expected)[:3]}")
    return sorted(files)


def collect_local_artpacks() -> tuple[list[Path], Path | None, Path | None]:
    # 微信导出只使用随本次导出回传的目录，避免编辑器旧缓存的时间戳覆盖它。
    directory = SHADOW_ARTPACKS_DIR if WX_KIT_CONFIG.is_file() or SHADOW_ARTPACKS_DIR.is_dir() else ARTPACKS_DIR
    if not directory.is_dir():
        return [], None, None
    return validate_artpacks(directory), directory / "ArtPackManifest.json", directory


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


def detect_dy_cdn_bundle() -> Path | None:
    """跟随本次字节导出的配置，避免把微信的首包写到抖音的文件名下。"""
    out = ROOT / "douyin-minigame"
    entry = out / "tt-minigame/game.js"
    if not entry.is_file():
        return None
    js = entry.read_text(encoding="utf-8")
    digest = re.search(r'DATA_FILE_MD5\s*:\s*"([0-9a-f]{16,32})"', js)
    base = re.search(r'DATA_CDN\s*:\s*"([^"]+)"', js)
    if not digest or not base or base.group(1) != PUBLIC_BASE:
        raise ValueError("抖音 game.js 的 DATA_CDN 或 DATA_FILE_MD5 与本项目配置不一致")
    bundle = out / "webgl" / (digest.group(1) + ".webgl.data.unityweb.bin.br")
    if not bundle.is_file() or not 0 < bundle.stat().st_size <= MAX_DATA_FILE_SIZE_BYTES:
        raise ValueError(f"抖音首包缺失或超出限制: {bundle}")
    return bundle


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

    try:
        rels = parse_manifest_rels()
        artpack_bundles, artpack_manifest, artpack_dir = collect_local_artpacks()
    except (OSError, ValueError, KeyError, TypeError) as err:
        print(f"!! 本地资源检查未通过，取消同步 {err}", file=sys.stderr)
        return 3
    cred = load_auth()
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

    # 2. 检查本次导出的分包与版本化清单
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
            code, headers = cos_request("HEAD", COS_PREFIX + REMOTE_MANIFEST, cred)
            remote_etag = (headers.get("ETag", "") if code == 200 else "").strip('"').lower()
            if code != 200 or remote_etag != local_md5:
                manifest_dirty = True
                print(f"[CDN 预检] {REMOTE_MANIFEST} 待更新 (local md5={local_md5[:8]})")
            else:
                print(f"[CDN 预检] {REMOTE_MANIFEST} 已同步 (md5={local_md5[:8]})")
    else:
        print("[CDN 预检] 本地尚无 ArtPacks/*.bundle（Phase 0 首包模式，跳过分包上传）")

    # 3. 两端共享静态资源，首包各自按导出的文件名上传。
    bundles: dict[str, Path] = {}
    wx = detect_wx_cdn_bundle()
    if wx:
        bundles[wx.name] = wx
        if wx.name.endswith(".data.bin.br"):
            bundles[wx.name[:-3]] = wx
    dy = detect_dy_cdn_bundle()
    if dy:
        bundles[dy.name] = dy
    missing_bundle_names: list[str] = []
    for rname, bundle in bundles.items():
        code, headers = cos_request("HEAD", COS_PREFIX + rname, cred)
        remote_size = int(headers.get("Content-Length", "0")) if code == 200 else -1
        if remote_size != bundle.stat().st_size:
            missing_bundle_names.append(rname)
            print(f"[CDN 预检] 首包待上传: {rname} ({bundle.stat().st_size / 1024 / 1024:.2f} MB)")
        else:
            print(f"[CDN 预检] 首包已在云端: {rname} ({remote_size / 1024 / 1024:.2f} MB)")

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
        if any(not (CDN_OUT / rel).is_file() for rel in missing_manifest):
            print("[CDN 同步] 正在生成本地 CdnOut 产物...")
            os.system(f'"{sys.executable}" "{ROOT / "Tools/cdn_build.py"}"')
        for rel in sorted(missing_manifest):
            local_file = CDN_OUT / rel
            if not local_file.is_file():
                print(f"!! 找不到本地待传文件: {local_file}", file=sys.stderr)
                return 1
            ctype = "audio/mpeg"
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
        rel = REMOTE_MANIFEST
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

    # 6. 在分包资源就绪后同步平台首包
    for rname in missing_bundle_names:
        data = bundles[rname].read_bytes()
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
