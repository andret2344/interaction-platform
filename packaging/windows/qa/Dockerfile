# A disposable WSL 1 root for the hosted Windows check. No local configuration or test credentials.
FROM redis:7-alpine AS cache
FROM interaction-platform-service:dev
COPY --from=cache /usr/local/bin/redis-server /usr/local/bin/redis-server
COPY --chmod=0555 start-service.sh /app/start-service.sh
COPY wsl.conf /etc/wsl.conf
RUN redis-server --version && php -r 'require "vendor/autoload.php"; exit(defined("PASSWORD_ARGON2ID") ? 0 : 1);'
