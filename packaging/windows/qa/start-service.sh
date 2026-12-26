#!/bin/sh
# Members of this stack share only loopback with the disposable Windows runner.
set -eu
umask 077
export PATH=/usr/local/bin:/usr/bin:/bin
cd /app/backend
[ "$(id -un)" = www-data ]
IFS= read -r MYSQL_PASSWORD
[ "${#MYSQL_PASSWORD}" = 64 ]
case "$MYSQL_PASSWORD" in *[!0-9a-f]*) exit 14 ;; esac

redis-server --bind 127.0.0.1 --port 36388 --protected-mode yes --dir /tmp \
    --save '' --appendonly no > /dev/null 2>&1 &
export APP_ENV=test APP_ORIGIN=http://127.0.0.1:5173
export MYSQL_HOST=127.0.0.1 MYSQL_PORT=33316 MYSQL_DATABASE=interactions
export MYSQL_USER=interaction_qa MYSQL_PASSWORD REDIS_URL=redis://127.0.0.1:36388/0
export SOCKET_LISTEN=127.0.0.1:8790 RUNTIME_DIRECTORY=/app/backend/var

# Only a stage and status are reported to the test job. No payloads or connection strings.
php -d display_errors=0 bin/migrate.php >/dev/null 2>&1 || exit 15
php -d display_errors=0 bin/realtime.php start >/dev/null 2>&1 &
gateway=$!
export PHP_CLI_SERVER_WORKERS=4
php -d display_errors=0 -S 127.0.0.1:8789 public/index.php >/dev/null 2>&1 &
http=$!
while kill -0 "$http" && kill -0 "$gateway"; do sleep 1; done
exit 16
