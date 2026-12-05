#!/usr/bin/env bash
# Record new answers with Piper, publish Dictée Valley web and deploy it to the root of dictee.dyob.ca:
# LXC 212 "dictee" on pve9 (studio). A copy also exists as LXC 104 on pve1 (home):
#   JUMP=root@100.110.16.99 HOST=root@192.168.1.100 CT=104 ./deploy.sh
# Also installs the shared-lists service (server/listes.py) behind /api/.
# The original JS app (~/code/dictee) lives on at /classique/ and is left untouched.
set -euo pipefail
cd "$(dirname "$0")"
export PATH="$HOME/.dotnet:$PATH" DOTNET_CLI_TELEMETRY_OPTOUT=1 LC_ALL=C
JUMP=${JUMP-}   # optional ssh ProxyJump host
HOST=${HOST:-root@192.168.180.109}
CT=${CT:-212}
VIA=(); if [ -n "$JUMP" ]; then VIA=(-o ProxyJump="$JUMP"); fi
OUT=$(mktemp -d)
trap 'rm -rf "$OUT"' EXIT

../../tools/make-speech.sh
dotnet publish -c Release -o "$OUT/pub" --nologo -v quiet
# Cloudflare caches .js/.css for a day: stamp their URLs so each deploy is picked up at once.
STAMP=$(date +%Y%m%d%H%M%S)
sed -i "s#js/dictee.js\"#js/dictee.js?v=$STAMP\"#; s#css/app.css\"#css/app.css?v=$STAMP\"#" "$OUT/pub/wwwroot/index.html"
rm -f "$OUT/pub/wwwroot/index.html.gz" "$OUT/pub/wwwroot/index.html.br"
tar -czf "$OUT/web.tgz" -C "$OUT/pub/wwwroot" .
cp nginx-dictee.conf server/listes.py server/dictee-listes.service "$OUT/"
scp -q "${VIA[@]}" "$OUT/web.tgz" "$OUT/nginx-dictee.conf" "$OUT/listes.py" "$OUT/dictee-listes.service" "$HOST":/tmp/
ssh "${VIA[@]}" "$HOST" "export LC_ALL=C; pct push $CT /tmp/web.tgz /tmp/web.tgz && pct push $CT /tmp/nginx-dictee.conf /etc/nginx/sites-available/default && pct exec $CT -- mkdir -p /opt/dictee-listes && pct push $CT /tmp/listes.py /opt/dictee-listes/listes.py && pct push $CT /tmp/dictee-listes.service /etc/systemd/system/dictee-listes.service && rm -f /tmp/web.tgz /tmp/nginx-dictee.conf /tmp/listes.py /tmp/dictee-listes.service && pct exec $CT -- bash -c '
  set -e
  rm -rf /var/www/dictee.new && mkdir -p /var/www/dictee.new
  tar -xzf /tmp/web.tgz -C /var/www/dictee.new && rm -f /tmp/web.tgz
  if [ -d /var/www/dictee/classique ]; then cp -a /var/www/dictee/classique /var/www/dictee.new/; fi
  chown -R www-data:www-data /var/www/dictee.new
  rm -rf /var/www/dictee.old && if [ -d /var/www/dictee ]; then mv /var/www/dictee /var/www/dictee.old; fi && mv /var/www/dictee.new /var/www/dictee
  systemctl daemon-reload && systemctl enable -q dictee-listes && systemctl restart dictee-listes
  nginx -t && systemctl reload nginx && sleep 1
  for p in / /parents /classique/ /_framework/blazor.boot.json /api/health; do curl -s -o /dev/null -w \"\$p %{http_code}\n\" http://127.0.0.1\$p; done'"
