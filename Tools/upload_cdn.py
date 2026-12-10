#!/usr/bin/env python3
"""校验并增量同步《一裙又一裙》微信小游戏 CDN 资源（立绘/长音频 CdnManifest + 首包资源包）。

用法：
    python3 Tools/upload_cdn.py --dry-run   # 增量预检（只读比对云端 COS）
    python3 Tools/upload_cdn.py             # 执行增量上传并校验公网可读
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
WX_KIT_CONFIG = ROOT / "wechat-minigame/minigame/wx-game-kit/config.json"
WX_GAME_JS = ROOT / "wechat-minigame/minigame/game.js"
WEBGL_DIR = ROOT / "wechat-minigame/webgl"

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


def cos_request(method: str, key: str, cred: dict, body: bytes | None = None, content_type: str | None = None):
    host = f"{BUCKET}.cos.{REGION}.myqcloud.com"
    uri = "/" + urllib.parse.quote(key, safe="/")
    headers = {"host": host}
    if cred.get("tmpToken"):
        headers["x-cos-security-token"] = cred["tmpToken"]
    if body is not None:
        headers["content-length"] = str(len(body))
        headers["content-type"] = content_type or "application/octet-stream"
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
    req = urllib.request.Request(f"https://{host}{uri}", data=body, headers=req_headers, method=method)
    try:
        with open_url(req, timeout=120) as resp:
            resp.read()
            return resp.status, resp.headers
    except urllib.error.HTTPError as err:
        return err.code, err.read().decode(errors="replace")


def parse_manifest_rels() -> list[str]:
    text = MANIFEST_CS.read_text(encoding="utf-8")
    return [m.group(2) for m in re.finditer(r'\{\s*"([^"]+)"\s*,\s*"([^"]+)"\s*\}', text)]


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


def main() -> int:
    ap = argparse.ArgumentParser()
    ap.add_argument("--dry-run", action="store_true", help="仅预检云端缺失或大小不一致的文件")
    args = ap.parse_args()

    cred = load_auth()
    rels = parse_manifest_rels()
    print(f"[CDN 预检] CdnManifest 条目数: {len(rels)} (远端前缀: {COS_PREFIX})")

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

    total_pending = len(missing_manifest) + len(missing_bundle_names)
    print(f"[CDN 预检结果] 在线通过: {len(rels) - len(missing_manifest)}/{len(rels)}，新增/更新待上传: {total_pending}")

    if args.dry_run or total_pending == 0:
        return 0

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

    if missing_bundle_names and bundle is not None:
        data = bundle.read_bytes()
        for rname in missing_bundle_names:
            print(f"[CDN 同步] 正在上传首包 {rname} ({len(data) / 1024 / 1024:.2f} MB)...")
            code, detail = cos_request("PUT", COS_PREFIX + rname, cred, data, "application/octet-stream")
            if code not in (200, 201):
                print(f"!! 首包上传失败 ({rname}): {code} {str(detail)[:160]}", file=sys.stderr)
                return 1
            req = urllib.request.Request(PUBLIC_BASE + rname, method="GET")
            req.add_header("Range", "bytes=0-15")
            with open_url(req, timeout=30) as resp:
                got = resp.read(16)
            if got != data[:16]:
                print(f"!! 公网首包字节校验不一致 ({rname})", file=sys.stderr)
                return 1
            print(f"[CDN 已上传并校验通过] {PUBLIC_BASE}{rname}")

    return 0


if __name__ == "__main__":
    sys.exit(main())
