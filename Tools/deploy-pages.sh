#!/usr/bin/env bash
# 把 WebGL 建置資料夾（內含 index.html 與 Build/）推到 origin 的 gh-pages 分支，供 GitHub Pages 使用。
# 用法：Tools/deploy-pages.sh [建置資料夾，預設 Builds/MobileWeb]
# gh-pages 每次都以單一 commit 強制覆蓋，不累積歷史；不會碰 main 或工作區。
set -euo pipefail
src="$(cd "${1:-Builds/MobileWeb}" && pwd)"
[ -f "$src/index.html" ] && [ -d "$src/Build" ] || { echo "找不到 index.html 或 Build/：$src" >&2; exit 1; }
remote="$(git remote get-url origin)"
tmp="$(mktemp -d)"; trap 'rm -rf "$tmp"' EXIT
cp -R "$src"/. "$tmp"/
touch "$tmp/.nojekyll"
cd "$tmp"
git init -q -b gh-pages
git add -A
git -c user.name="$(git -C "$OLDPWD" config user.name)" -c user.email="$(git -C "$OLDPWD" config user.email)" \
    commit -q -m "Deploy WebGL build"
git push --force "$remote" gh-pages
echo "已推送。到 GitHub repo → Settings → Pages，Source 選 Deploy from a branch → gh-pages / (root)。"
