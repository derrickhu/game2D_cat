#!/usr/bin/env bash
# Batch generate all 7 Phase 0 hero 3D props on live Colab L4 (Hunyuan3D-2 + Paint).
# Resumable: skips any prop whose Tools/ai3d/out_hy3d/p0_<name>_raw.glb already exists.
# Does NOT release/unassign Colab when done!

set -euo pipefail

REPO_ROOT="$(cd "$(dirname "$0")/../../.." && pwd)"
CLI="$REPO_ROOT/Tools/ai3d/hunyuan3d_cli.py"
IN_DIR="$REPO_ROOT/Tools/ai3d/p0_concepts/cutout"
OUT_DIR="$REPO_ROOT/Tools/ai3d/out_hy3d"
mkdir -p "$OUT_DIR"

PY="${PYTHON_BIN:-/usr/bin/python3}"

echo "🩺 Checking live Colab L4 health..."
HEALTH_JSON="$("$PY" "$CLI" --health)"
echo "$HEALTH_JSON"
if ! echo "$HEALTH_JSON" | grep -q '"texture_ready": true'; then
  echo "❌ Colab texture_ready is NOT true! Aborting."
  exit 1
fi

# Format: name:octree:steps:max_faces:seed
ITEMS=(
  "prop_mystery_box:256:28:18000:42"
  "prop_victory_box:288:28:20000:42"
  "prop_gold_lock:256:28:18000:42"
  "prop_wing_key:256:28:18000:42"
  "prop_retro_alarm:256:28:18000:42"
  "prop_lucky_cat:288:30:22000:42"
  "prop_heart_mirror:288:28:20000:42"
)

TOTAL=${#ITEMS[@]}
IDX=0
for entry in "${ITEMS[@]}"; do
  IDX=$((IDX + 1))
  IFS=':' read -r NAME OCT STEPS FACES SEED <<< "$entry"
  SRC="$IN_DIR/${NAME}.png"
  DST="$OUT_DIR/p0_${NAME}_raw.glb"

  if [[ ! -f "$SRC" ]]; then
    echo "❌ Missing cutout input: $SRC"
    exit 1
  fi
  if [[ -f "$DST" && -s "$DST" && "${FORCE_REGEN:-0}" != "1" ]]; then
    echo "⏭️  [$IDX/$TOTAL] Exists, skipping: $DST"
    continue
  fi

  echo ""
  echo "🚀 [$IDX/$TOTAL] Submitting $NAME (octree=$OCT, steps=$STEPS, max_faces=$FACES)..."
  "$PY" "$CLI" \
    --image "$SRC" \
    --output "$DST" \
    --octree "$OCT" \
    --steps "$STEPS" \
    --max-faces "$FACES" \
    --seed "$SEED" \
    --require-texture
  echo "✅ [$IDX/$TOTAL] Downloaded: $DST ($(du -h "$DST" | awk '{print $1}'))"
done

echo ""
echo "🎉 All $TOTAL P0 prop GLBs downloaded to $OUT_DIR! (Colab L4 kept warm for P1/P2)"
