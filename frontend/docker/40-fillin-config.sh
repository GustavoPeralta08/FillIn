#!/bin/sh
# Writes config.js (read by index.html before the app starts) from FILLIN_API_BASE_URL, so one image runs on any domain.
set -eu
url="${FILLIN_API_BASE_URL:-}"
case "$url" in
  ""|http://*|https://*) ;;
  *) echo "FILLIN_API_BASE_URL must be empty or start with http:// or https:// (got '$url')" >&2; exit 1 ;;
esac
# Only URL characters: nothing that could break out of the JavaScript string.
if printf '%s' "$url" | grep -q "[^A-Za-z0-9:/._~%-]"; then
  echo "FILLIN_API_BASE_URL has characters that are not allowed: '$url'" >&2
  exit 1
fi
printf "window.__FILLIN_CONFIG__ = { apiBaseUrl: '%s' };\n" "$url" > /usr/share/nginx/html/config.js
echo "config.js: apiBaseUrl='${url}'"
