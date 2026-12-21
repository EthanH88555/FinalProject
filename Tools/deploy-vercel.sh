#!/usr/bin/env bash
# 把 WebGL 建置資料夾（內含 index.html 與 Build/）部署到 Vercel，當成純靜態網站。
# 用法：Tools/deploy-vercel.sh [建置資料夾，預設 Builds/MobileWeb] [--preview]
#   預設部署到正式網址（--prod）；加 --preview 只產生預覽網址。
# 第一次使用先 `npx vercel login`。專案名稱固定為 VERCEL_PROJECT（預設 ccu-delivery-hell），
#   --yes 會自動建立／連結同名專案，所以每次都部署到同一個 Vercel 專案。
# vercel.json 由 WebGL 樣板 Assets/WebGLTemplates/Delivery 帶進建置，替 .unityweb 補上
#   Content-Encoding: gzip，讓瀏覽器直接解壓，不必靠 Unity 的 Decompression Fallback。
#   舊建置沒有這個檔時，從樣板補上。
set -euo pipefail
repo="$(cd "$(dirname "$0")/.." && pwd)"
prod=--prod; dir=""
for arg in "$@"; do
  case "$arg" in
    --preview) prod="" ;;
    *) dir="$arg" ;;
  esac
done
src="$(cd "${dir:-Builds/MobileWeb}" && pwd)"
[ -f "$src/index.html" ] && [ -d "$src/Build" ] || { echo "找不到 index.html 或 Build/：$src" >&2; exit 1; }
project="${VERCEL_PROJECT:-ccu-delivery-hell}"
tmp="$(mktemp -d)"; trap 'rm -rf "$tmp"' EXIT
out="$tmp/$project"; mkdir "$out"
cp -R "$src"/index.html "$src"/Build "$out"/
[ -d "$src/StreamingAssets" ] && cp -R "$src/StreamingAssets" "$out"/
if [ -f "$src/vercel.json" ]; then cp "$src/vercel.json" "$out"/
else cp "$repo/Assets/WebGLTemplates/Delivery/vercel.json" "$out"/; fi
cd "$out"
npx --yes vercel deploy $prod --yes
