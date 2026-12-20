#!/usr/bin/env bash
# 把 WebGL 建置資料夾（內含 index.html 與 Build/）發布到公開的 CCU-Delivery-Hell repo（main 分支，GitHub Pages 從 root 提供）。
# 用法：Tools/deploy-pages.sh [建置資料夾，預設 Builds/MobileWeb]
# 只替換 index.html、Build/ 與 .nojekyll，保留該 repo 的 README 等其他檔案；一般 push，不強制覆蓋。
# 只推建置輸出，不要把原始碼、docs 或 Library 推到那個 repo。
set -euo pipefail
DEPLOY_REMOTE="${DEPLOY_REMOTE:-https://github.com/EthanH88555/CCU-Delivery-Hell.git}"
src="$(cd "${1:-Builds/MobileWeb}" && pwd)"
[ -f "$src/index.html" ] && [ -d "$src/Build" ] || { echo "找不到 index.html 或 Build/：$src" >&2; exit 1; }
rev="$(git rev-parse --short HEAD)"
name="$(git config user.name)"; email="$(git config user.email)"
tmp="$(mktemp -d)"; trap 'rm -rf "$tmp"' EXIT
git clone -q --depth 1 "$DEPLOY_REMOTE" "$tmp"
rm -rf "$tmp/Build" "$tmp/index.html"
cp -R "$src"/index.html "$src"/Build "$tmp"/
touch "$tmp/.nojekyll"
cd "$tmp"
git add -A
git -c user.name="$name" -c user.email="$email" commit -q -m "Deploy WebGL build (FinalProject main $rev)"
git push -q origin HEAD
echo "已推送到 ${DEPLOY_REMOTE}。GitHub Pages 設定：Settings → Pages → Deploy from a branch → main / (root)。"
