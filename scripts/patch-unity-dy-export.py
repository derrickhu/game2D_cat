#!/usr/bin/env python3
"""一裙又一裙 · 抖音首包、共享 CDN 与启动页校验。"""
import argparse
import json
import os
import re
import shutil
import subprocess
import sys
from pathlib import Path

PROJECT_NAME = "dresssort"
ROOT = Path(__file__).resolve().parents[1]
PLATFORM = ROOT / "Assets/DressSort/Scripts/Platform"


def constant(file, name):
    text = (PLATFORM / file).read_text(encoding="utf-8")
    return re.search(r'const string ' + name + r'\s*=\s*"([^"]*)"', text).group(1)


DOUYIN_APP_ID = constant("DouyinConfig.cs", "AppId")
SHARED_DATA_CDN = constant("CdnManifest.cs", "BaseUrl")


MODAL_GUARD_MARKER = "__DRESSSORT_DY_PERF_MODAL_GUARD__"
MODAL_GUARD_SNIPPET = """/* __DRESSSORT_DY_PERF_MODAL_GUARD__ */
(function () {
  try {
    var host = (typeof tt !== 'undefined' && tt) || (typeof GameGlobal !== 'undefined' && GameGlobal && GameGlobal.tt);
    if (!host || typeof host.showModal !== 'function' || host.__dressSortModalGuarded) return;
    var rawShowModal = host.showModal.bind(host);
    var wrappedShowModal = function (opts) {
      try {
        var title = String((opts && opts.title) || '');
        var content = String((opts && opts.content) || '');
        var merged = title + '\\n' + content;
        if (/wasm编译耗时|callMain耗时|总加载耗时/.test(merged)) {
          if (typeof console !== 'undefined' && console.info) {
            console.info('[UnityPlugin:perf]', merged.replace(/\\s+/g, ' ').trim());
          }
          if (opts && typeof opts.success === 'function') {
            opts.success({ confirm: true, cancel: false });
          }
          if (opts && typeof opts.complete === 'function') {
            opts.complete({ confirm: true, cancel: false });
          }
          return;
        }
      } catch (e) {}
      return rawShowModal(opts);
    };
    try {
      host.showModal = wrappedShowModal;
    } catch (eAssign) {
      try {
        Object.defineProperty(host, 'showModal', {
          configurable: true,
          writable: true,
          value: wrappedShowModal
        });
      } catch (eDef) {}
    }
    try { host.__dressSortModalGuarded = true; } catch (eMark) {}
  } catch (eOuter) {}
})();
"""


def find_minigame_dir(out_dir: Path) -> Path:
    candidates = [
        out_dir / "tt-minigame",
        out_dir / "minigame",
        out_dir,
    ]
    for c in candidates:
        if (c / "game.json").is_file() and (c / "game.js").is_file():
            return c
    # 兜底：向下查找 2 层
    for p in sorted(out_dir.rglob("game.json")):
        if (p.parent / "game.js").is_file():
            return p.parent
    raise SystemExit(f"未在 {out_dir} 中找到抖音小游戏输出目录 (game.json + game.js)")


def patch_project_config(mg_dir: Path) -> None:
    cfg_path = mg_dir / "project.config.json"
    cfg = {}
    if cfg_path.is_file():
        cfg = json.loads(cfg_path.read_text(encoding="utf-8"))
    cfg["appid"] = DOUYIN_APP_ID
    cfg["projectname"] = PROJECT_NAME
    pack = cfg.setdefault("packOptions", {})
    ignores = pack.setdefault("ignore", [])
    needed = [
        {"type": "file", "value": "webgl.symbols.json"},
        {"type": "folder", "value": "native"},
        {"type": "folder", "value": "__MACOSX"},
    ]
    for item in needed:
        if not any(isinstance(x, dict) and x.get("value") == item["value"] for x in ignores):
            ignores.append(item)
    cfg_path.write_text(json.dumps(cfg, ensure_ascii=False, indent=2) + "\n", encoding="utf-8")
    print(f"  patched project.config.json (appid={DOUYIN_APP_ID})")


def patch_game_json(mg_dir: Path) -> None:
    gj_path = mg_dir / "game.json"
    gj = json.loads(gj_path.read_text(encoding="utf-8"))
    gj["deviceOrientation"] = "portrait"
    gj["usePrivacyCheck"] = True
    subs = gj.get("subpackages")
    if not isinstance(subs, list):
        subs = []
    # UnityPlugin 4.46.0 硬契约：必须同时声明 wasmcode 与 data-package 双分包
    if not any(isinstance(s, dict) and s.get("name") == "wasmcode" for s in subs):
        subs.append({"name": "wasmcode", "root": "wasmcode/"})
    if not any(isinstance(s, dict) and s.get("name") == "data-package" for s in subs):
        subs.append({"name": "data-package", "root": "data-package/"})
    gj["subpackages"] = subs
    gj_path.write_text(json.dumps(gj, ensure_ascii=False, indent=2) + "\n", encoding="utf-8")
    print("  patched game.json (usePrivacyCheck=true, wasmcode + data-package)")


def ensure_data_package_cdn_contract(out_dir: Path, mg_dir: Path) -> None:
    dp_dir = mg_dir / "data-package"
    dp_dir.mkdir(parents=True, exist_ok=True)
    dp_js = dp_dir / "game.js"
    if not dp_js.is_file():
        dp_js.write_text("", encoding="utf-8")

    # 若 data-package/ 内残留首包 .bin/.br，则迁到上级 webgl/ 交由共享 CDN 上传
    webgl_dir = out_dir / "webgl"
    for f in list(dp_dir.iterdir()):
        if not f.is_file():
            continue
        if re.search(r"\.(webgl\.data\.unityweb\.bin(\.br|\.txt)?|data\.unityweb(\.br|\.txt)?|data\.br|bin\.br|bin)$", f.name):
            webgl_dir.mkdir(parents=True, exist_ok=True)
            dst = webgl_dir / f.name
            if dst.exists():
                dst.unlink()
            shutil.move(str(f), str(dst))
            print(f"  moved data package {f.name} -> webgl/ for shared CDN")

    # 若 TTSDK 把首包放到了 mg_dir 根目录，也迁至 webgl/ 防打进代码包
    for f in list(mg_dir.iterdir()):
        if not f.is_file():
            continue
        if re.search(r"\.webgl\.data\.unityweb\.bin(\.br|\.txt)?$", f.name):
            webgl_dir.mkdir(parents=True, exist_ok=True)
            dst = webgl_dir / f.name
            if dst.exists():
                dst.unlink()
            shutil.move(str(f), str(dst))
            print(f"  moved root data package {f.name} -> webgl/ for shared CDN")


def patch_unity_namespace(mg_dir: Path) -> None:
    ns_path = mg_dir / "unity-namespace.js"
    if not ns_path.is_file():
        return
    txt = ns_path.read_text(encoding="utf-8")
    # 清除内网调试 IP (player-connection-ip=...)
    txt = re.sub(r"bootConfig\s*:\s*['\"][^'\"]*['\"]", "bootConfig: ''", txt)
    txt = re.sub(r"player-connection-ip=[^\s'\"\\,;]+", "", txt)
    # 与共享 CDN 根路径对齐：dataFileSubPrefix 为空
    txt = re.sub(r"dataFileSubPrefix\s*:\s*['\"][^'\"]*['\"]", "dataFileSubPrefix: ''", txt)
    ns_path.write_text(txt, encoding="utf-8")
    print("  patched unity-namespace.js (cleared bootConfig & aligned dataFileSubPrefix)")


def patch_game_js(mg_dir: Path) -> None:
    gjs_path = mg_dir / "game.js"
    txt = gjs_path.read_text(encoding="utf-8")

    # 锁定共享 DATA_CDN（保留尾斜杠 /）
    txt = re.sub(
        r"DATA_CDN\s*:\s*['\"][^'\"]*['\"]",
        f'DATA_CDN: "{SHARED_DATA_CDN}"',
        txt,
        count=1,
    )
    # UnityPlugin 4.46.0 硬契约：CDN 模式下仍须保持 loadDataPackageFromSubpackage: true，由空 data-package 回退 DATA_CDN
    txt = re.sub(
        r"loadDataPackageFromSubpackage\s*:\s*(?:false|true)",
        "loadDataPackageFromSubpackage: true",
        txt,
        count=1,
    )
    # TTSDK 的缺省图片指向 images/background.png；只生成封面文件并不会生效。
    txt = txt.replace("'images/background.png'", "'backgroundportrait.png'")
    txt = re.sub(r"(iconConfig\s*:\s*\{\s*visible\s*:\s*)true", r"\g<1>false", txt)
    txt = txt.replace("color: '#ffffff'", "color: '#442C67'").replace("编译中", "正在整理衣橱")
    # 钉住 GameGlobal.DATA_CDN
    pin_line = "GameGlobal.DATA_CDN = managerConfig.DATA_CDN;"
    if pin_line not in txt and "GameGlobal.managerConfig = managerConfig;" in txt:
        txt = txt.replace(
            "GameGlobal.managerConfig = managerConfig;",
            "GameGlobal.managerConfig = managerConfig;\n" + pin_line,
            1,
        )
    # 顶部注入启动耗时诊断白框拦截器
    if MODAL_GUARD_MARKER not in txt:
        txt = MODAL_GUARD_SNIPPET + "\n" + txt

    gjs_path.write_text(txt, encoding="utf-8")
    print("  patched game.js (DATA_CDN, loadDataPackageFromSubpackage=true, perf modal guard)")


def sync_loading_cover(repo_dir: Path, mg_dir: Path) -> None:
    src = repo_dir / "Assets" / "DressSort" / "Art" / "Loading" / "loading.jpg"
    if not src.is_file():
        raise FileNotFoundError(src)
    dst = mg_dir / "backgroundportrait.png"
    try:
        r = subprocess.run(
            ["sips", "-Z", "1280", "-s", "format", "png", str(src), "--out", str(dst)],
            capture_output=True,
            text=True,
        )
        if r.returncode == 0 and dst.is_file():
            print(f"  synced loading cover -> {dst.name}")
            return
    except Exception:
        pass
    try:
        from PIL import Image
        Image.open(src).convert("RGB").save(dst, "PNG")
        print(f"  synced loading cover (PIL) -> {dst.name}")
    except Exception as e:
        raise RuntimeError("抖音加载封面同步失败") from e


def main() -> int:
    ap = argparse.ArgumentParser()
    ap.add_argument("--out-dir", required=True)
    ap.add_argument("--repo", default=str(Path(__file__).resolve().parents[1]))
    args = ap.parse_args()

    out_dir = Path(args.out_dir).resolve()
    repo_dir = Path(args.repo).resolve()
    mg_dir = find_minigame_dir(out_dir)
    print(f"[patch-unity-dy-export] target={mg_dir}")

    patch_project_config(mg_dir)
    patch_game_json(mg_dir)
    ensure_data_package_cdn_contract(out_dir, mg_dir)
    patch_unity_namespace(mg_dir)
    patch_game_js(mg_dir)
    sync_loading_cover(repo_dir, mg_dir)
    share = repo_dir / "Assets/DressSort/Art/Share/share_01.jpg"
    (mg_dir / "images").mkdir(exist_ok=True)
    subprocess.run(["sips", "-z", "489", "612", str(share),
                    "--out", str(mg_dir / "images/share_01.jpg")], check=True)
    print("[patch-unity-dy-export] done")
    return 0


if __name__ == "__main__":
    sys.exit(main())
