#!/usr/bin/env bash
# 一键批量调用远端 Google Colab L4 (Hunyuan3D-2) 生成《一裙又一裙》Wave-1 黄金 10 件套高精带贴图 3D GLB：
#   1. hero_apricot_base : 2.6头身黏土人级 A-Pose 杏橙短发主角（本机 Blender 自动颈部拆分为素体 + 杏橙短发头，比例 100% 锁死！）
#   2. head_milktea_long : 奶茶长发黏土人独立头模（与主角同脸型/表情，无缝球关节换发）
#   3-4. wing_aqua / wing_rose : 2 对雕塑级水晶仙女蝴蝶翼
#   5-10. 6 款核心连衣裙（teal_sailor / pink_gingham / black_ribbon / lemon_print / orange_slice / ivory_lace）
#         每件裙 GLB 一模三用：2.5D 棋盘烘图 + 3D 飞行翻面迷你裙 + 自动权重迁移可穿戴 3D 纸娃娃裙！
#
# 使用前只需：
#   1. 将 Tools/ai3d/colab_hunyuan3d.ipynb 上传到 Google Colab，选择 L4 GPU（22GB，严禁 T4 跑无贴图降级），依次跑 Step 1 -> Step 2 -> Step 3
#   2. 复制 Step 3 末尾打印的 HY3D_ENDPOINT 与 HY3D_TOKEN，在本机执行：
#        HY3D_ENDPOINT="https://xxxx.trycloudflare.com" HY3D_TOKEN="xxxx" bash Tools/ai3d/run_wave1_colab.sh
#   （若本机直连 trycloudflare.com 较慢，可附加：HTTPS_PROXY=http://127.0.0.1:7897）
#
# 耗时预估：L4 22GB 上 10 件总计约 20~24 分钟（支持断点续跑，已存在的 *_raw.glb 自动跳过）。

set -euo pipefail

REPO_ROOT="$(cd "$(dirname "$0")/../.." && pwd)"
CLI="$REPO_ROOT/Tools/ai3d/hunyuan3d_cli.py"
IN_DIR="$REPO_ROOT/Tools/ai3d/inputs_wave1"
OUT_DIR="$REPO_ROOT/Tools/ai3d/out_hy3d"
mkdir -p "$OUT_DIR"

PY="${PYTHON_BIN:-/usr/bin/python3}"

if [[ -n "${HY3D_ENDPOINT:-}" && -n "${HY3D_TOKEN:-}" ]]; then
  echo "🔗 绑定远端 Hunyuan3D 服务: $HY3D_ENDPOINT"
  "$PY" "$CLI" --save-endpoint "$HY3D_ENDPOINT" --token "$HY3D_TOKEN"
fi

echo "🩺 检查 Colab Hunyuan3D 服务健康度与贴图管线（必须 texture_ready=true）..."
HEALTH_JSON="$("$PY" "$CLI" --health)"
echo "$HEALTH_JSON"
if ! echo "$HEALTH_JSON" | grep -q '"texture_ready": true'; then
  echo "❌ 远端 Colab 服务未就绪贴图管线（texture_ready != true）！请检查 Colab Step 1 是否已卸载 kernels 并完成 custom_rasterizer 编译。"
  exit 1
fi

# 校验 GPU 规格：混元 3D 贴图烘焙阶段需要 >= 18GB 显存与高内存（免费 T4 14.6GB 会 OOM 退化为纯白模并崩掉 VM）
if echo "$HEALTH_JSON" | grep -qi "Tesla T4" && [[ "${ALLOW_T4_UNTEX:-0}" != "1" ]]; then
  echo "❌ 当前 Colab 运行在免费 Tesla T4 (14.6GB VRAM / 12.7GB RAM)：实测跑 Hunyuan3DPaintPipeline 贴图阶段会触发 OOM 退化为无贴图白模并导致整机崩溃 (HTTP 530)！"
  echo "👉 请在 Google Colab 顶部菜单：代码执行程序 (Runtime) -> 更改运行时类型 -> 选择 L4 GPU（22.5GB 显存 / 53GB 内存，mori-rosa 全套实测 100% 稳定带贴图）后重新跑 Step 1->3。"
  exit 1
fi

# 格式：名称:输入透明图:octree分辨率:推理步数:最大面数
ITEMS=(
  "hero_apricot_base:hero_apricot_base.png:304:30:24000"
  "head_milktea_long:head_milktea_long.png:288:28:22000"
  "wing_aqua:wing_aqua.png:256:28:18000"
  "wing_rose:wing_rose.png:256:28:18000"
  "dress_teal_sailor:dress_teal_sailor.png:288:28:22000"
  "dress_pink_gingham:dress_pink_gingham.png:288:28:22000"
  "dress_black_ribbon:dress_black_ribbon.png:288:28:20000"
  "dress_lemon_print:dress_lemon_print.png:288:28:20000"
  "dress_orange_slice:dress_orange_slice.png:288:28:20000"
  "dress_ivory_lace:dress_ivory_lace.png:288:28:20000"
)

TOTAL=${#ITEMS[@]}
IDX=0
for entry in "${ITEMS[@]}"; do
  IDX=$((IDX + 1))
  IFS=':' read -r NAME IMG OCT STEPS FACES <<< "$entry"
  SRC="$IN_DIR/$IMG"
  DST="$OUT_DIR/${NAME}_raw.glb"

  if [[ ! -f "$SRC" ]]; then
    echo "❌ 缺少输入透明概念图: $SRC"
    exit 1
  fi
  if [[ -f "$DST" && -s "$DST" && "${FORCE_REGEN:-0}" != "1" ]]; then
    echo "⏭️  [$IDX/$TOTAL] 已存在有效 GLB，跳过（重跑请设 FORCE_REGEN=1）: $DST"
    continue
  fi

  echo ""
  echo "🚀 [$IDX/$TOTAL] [Hunyuan3D-2] 开始生成 $NAME (octree=$OCT, steps=$STEPS, max_faces=$FACES)..."
  "$PY" "$CLI" \
    --image "$SRC" \
    --output "$DST" \
    --octree "$OCT" \
    --steps "$STEPS" \
    --max-faces "$FACES" \
    --require-texture
  echo "✅ [$IDX/$TOTAL] 完成: $DST ($(du -h "$DST" | awk '{print $1}'))"
done

echo ""
echo "🎉 全部 $TOTAL 件 Wave-1 混元 3D 高精带贴图 GLB 已拉回本地 ($OUT_DIR)！你现在可以立即关闭 Colab GPU 释放额度。"
echo "👉 下一步本机执行 Blender 5.2.1 一键自动拆头绑骨 + 服装权重迁移 + 2.5D 烘焙 + 4 视角质检："
echo "   /Applications/Blender.app/Contents/MacOS/Blender --background --python Tools/ai3d/process_hy3d_assets.py -- --all"
